# Format

This document defines the endpoints, key derivation, wire formats, and extraction contracts implemented by `FgoRipper.Core`.

## Regions and endpoints

`RegionEndpoints.For(FgoRegion)` provides the hosts and capabilities for a region:

| Region | Gamedata host | Storage base | Version discovery |
| --- | --- | --- | --- |
| `jp` | `https://game.fate-go.jp` | `https://cdn.data.fate-go.jp/AssetStorages/` | Yes |
| `na` | `https://game.fate-go.us` | `https://cdn.data.fate-go.jp/AssetStorages/` | No |
| `cn` | Unsupported; `RegionEndpoints.For` throws `FgoException` | — | — |

`jp` is verified end to end, including live extraction tests. `na` requires `--app-ver` because its failure detail does not name the current version; its storage base points at the JP CDN and the NA CDN layout has not been verified. `cn` is rejected before any request because its endpoints are not publicly resolvable.

URL templates (`{folder}` is the release folder from gamedata and already ends with `/`):

| Purpose | URL |
| --- | --- |
| Gamedata probe and fetch | `{gamedata host}/gamedata/top?appVer={escaped version}` |
| Manifest | `{storage base}{folder}Android/AssetStorage.txt` |
| Bundle file | `{storage base}{folder}Android/{cdnFileName}` |

## Release resolution

### Version probe

When `FgoSessionOptions.AppVersion` is empty and the region reveals its version, the client requests the gamedata endpoint with `appVer=0.0`. It scans each `response[].fail.detail` string for the first `[0-9]+\.[0-9]+\.[0-9]+` match and uses that version. If the response has no `response` array or no match, it throws `FgoFormatException`.

### Gamedata envelope

The client requests the gamedata endpoint for the selected version and reads `response[0]`. `resCode` must be `"00"`; otherwise it throws `FgoServerException` with `fail.detail` when present. The `success` object supplies:

| Field | Use |
| --- | --- |
| `assetbundle` | Required encrypted map with `folderName`, `animalName`, and `zooName`. |
| `assetbundleKey` | Optional encrypted array of `{ id, decryptKey }` maps. |
| `dataVer` | Optional integer mapped to `GamedataSnapshot.DataVersion`. |
| `dateVer` | Optional Unix timestamp in seconds mapped to `GamedataSnapshot.UpdatedAt`. |

`assetbundle` and `assetbundleKey` are decoded by `ApiFieldCipher` with `KnownKeyMaterial.AssetBundle`. `KnownKeyMaterial.Master` is the key material for the `master` field, which this tool does not decode.

`ApiFieldCipher.Decrypt` expects base64 of `[32-byte IV][ciphertext]`. It decrypts with Rijndael-256 CBC using the ASCII key material, then decompresses the plaintext if it starts with the gzip (`1F 8B`) or bzip2 (`42 5A`) magic. Payloads without a compression magic are returned unchanged. `assetbundle` must decode to a MessagePack map; `assetbundleKey` must decode to a MessagePack array of maps. Empty `id` or `decryptKey` values are skipped. A missing `assetbundleKey` field produces an empty key map.

### MessagePack reader

`Serialization/MsgPack.cs` reads the shapes used by gamedata: nil, booleans, integers, 32/64-bit floats, strings, binary values, arrays, and maps with string keys. It throws `FgoFormatException` on unsupported format codes, truncated input, or non-string map keys.

## Key derivation

The gamedata map supplies two ASCII material strings, read on each connection rather than embedded as region constants. Current responses return 64-character strings for both. `KeyMaterial.Derive` splits them into four 32-byte arrays:

- `zooName` is the base material: `BaseKey`/`BaseIv` decrypt bundles that do not have a key type.
- `animalName` is the stage material: `StageKey`/`StageIv` decrypt the `AssetStorage.txt` manifest.

Splitting depends on the region:

| Region | Base material (`zooName`) | Stage material (`animalName`) |
| --- | --- | --- |
| `jp`, `na` | 4-byte chunks alternating between the two arrays | Bytes alternating between the two arrays |
| `cn` | Bytes alternating between the two arrays | 4-byte chunks alternating between the two arrays |

Each array starts zeroed. A shorter material leaves unused trailing bytes zero. The `cn` split exists in `KeyMaterial` but is unreachable through `FgoSession` because `RegionEndpoints.For(FgoRegion.Cn)` throws.

## Rijndael-256

All ciphered payloads use Rijndael with a 256-bit block, a 256-bit key, CBC mode, and PKCS#7 padding. This is not AES: AES fixes the block size at 128 bits, so standard-library AES classes and hardware AES paths do not apply. The implementation wraps BouncyCastle's `RijndaelEngine(256)` and requires 32-byte keys and IVs and a non-empty ciphertext whose length is a multiple of 32 bytes.

## Manifest

`AssetStorage.txt` is fetched from the release folder, base64-decoded, decrypted with `StageKey`/`StageIv` using Rijndael-256 CBC, decompressed with the gzip/bzip2 sniffer, complemented byte-for-byte, and decoded as UTF-8 with trailing NULs trimmed.

The parser reads the text as one CSV record per line:

- Blank lines and lines beginning with `~` are skipped.
- The first line beginning with `@` is stored as `AssetStorage.Header`.
- Other lines are split on `,`. A row is kept when it has at least five fields, the third field parses as a signed 64-bit size, the fourth parses as an unsigned 32-bit CRC, and the fifth (the path) is non-empty.
- The sixth field, when present and non-empty, is stored as `AssetBundleEntry.KeyType`.

The observed row shape is `1,DATA0,<size>,<crc32>,<path>[,<keyType>]`. Rows that do not satisfy the rules above are skipped rather than treated as errors.

`AssetBundleEntry.Kind` is classified from the path prefix, case-sensitively:

- Paths starting with `Audio` are `AssetKind.Audio`.
- Paths starting with `Movie` are `AssetKind.Movie`.
- All other paths are `AssetKind.Bundle`.

`AssetStorage.Select(pathPatterns, leafIds)` returns all entries when both selectors are empty. Otherwise it returns entries matching any pattern or any leaf id. Patterns are converted to anchored, case-insensitive regular expressions: `*` becomes `.*`, `?` becomes `.`, every other character is escaped, and matching has a one-second regex timeout. Leaf ids compare the last path segment with ordinal equality.

## CDN file names

Bundle names are not stored in the manifest; both composite hashes replace `/` with `@` first. The escaping is lossy: paths that differ only by `/` versus `@` produce the same name. Manifest paths do not contain `@`.

| Kind | Input to hash | Hash | Output |
| --- | --- | --- | --- |
| `Bundle` | `path.Replace('/', '@') + ".unity3d"` (UTF-8) | SHA-1 | Each digest byte XOR `0xAA`; lowercase hex plus `.bin` |
| `Audio`, `Movie` | `path.Replace('/', '@') + "pN6ds2Bg"` (UTF-8) | MD5 | Lowercase hex, no extension |

## Bundle decryption

`FgoSession.DownloadBundleAsync` downloads the file at the bundle URL and decrypts it by the entry's key type:

| Entry | Decryption |
| --- | --- |
| `KeyType` absent or empty | Rijndael-256 CBC with `BaseKey`/`BaseIv`, then for each adjacent byte pair `(a, b)` replace it with `(b ^ 0xD2, a ^ 0xCE)`. An odd trailing byte is left unchanged. |
| `KeyType` present | Look up the key in `GamedataSnapshot.BundleKeys`; decrypt with Rijndael-256 CBC and no byte-pair transform. |

Keyed material is split by length:

- At least 64 characters: the first 32 ASCII bytes are the key, the next 32 are the IV.
- At least 32 and fewer than 64 characters: byte 0 seeds the key; bytes 1 through 31 fill IV positions 1 through 31. The rest of both arrays is zero.
- Fewer than 32 characters: `FgoFormatException`.

After decryption the result must start with `UnityFS\0`; otherwise `FgoFormatException` is thrown. A missing key type in the gamedata map also throws `FgoFormatException`.

## Gamedata cache

The cache stores `GamedataSnapshot` as JSON at `<cache dir>/gamedata-<region>-<appVersion>.json`, where `<region>` is lowercase (`jp`, `na`, `cn`).

| JSON field | Type | Notes |
| --- | --- | --- |
| `Schema` | integer | Must equal `2`; other values are treated as a cache miss. |
| `FolderName` | string | Release folder. |
| `AnimalName` | string | Stage key material. |
| `ZooName` | string | Base key material. |
| `DataVersion` | integer or omitted | Master data revision. |
| `UpdatedAt` | string or omitted | ISO timestamp. |
| `BundleKeys` | object | Map of key type to decrypt key. |

Null fields are omitted when writing. Saving writes `<file>.tmp` and then moves it over the target. Missing files, schema mismatches, and `IOException`, `JsonException`, or `UnauthorizedAccessException` during load produce a miss. `IOException` and `UnauthorizedAccessException` during save are ignored.

## Unity bundle extraction

`UnityAssetBundle` loads bundle stream 0 and its first serialized file through AssetsTools.NET. Unity 6 serialized files embed type trees, so objects are read generically: `Read` locates the type tree by `TypeIdOrIndex`/`ScriptTypeIndex`, falls back to `TypeId`, and fails with `FgoFormatException` when neither exists. `ReadRawBytes` returns the object's stored bytes for layouts that are not in a type tree.

`BundleExtractor` routes by class id:

| Class id | Type | Handling |
| --- | --- | --- |
| 1 | `GameObject` | Names, component lists, inventory entry |
| 4 | `Transform` | Hierarchy parent/child links |
| 21 | `Material` | JSON export |
| 28 | `Texture2D` | PNG export |
| 43 | `Mesh` | OBJ export |
| 114 | `MonoBehaviour` | Raw payload and script metadata |
| 115 | `MonoScript` | Script class/namespace/assembly lookup |
| 198 | `ParticleSystem` | JSON export |

### Component naming

Components such as `ParticleSystem` and `Material` carry no name field. The extractor uses either `m_Name` when present or the name of the GameObject referenced by `m_GameObject`. When neither resolves, the name is `<classname>_<pathId>`.

### MonoBehaviours

The body layout of a MonoBehaviour is compiled into the game assembly and is not in the bundle. When the payload is at least 28 bytes long, the extractor reads two path ids from the fixed serialized header: `m_GameObject` at byte offset 4 and `m_Script` at byte offset 20, each an 8-byte path id. It resolves the script through `MonoScript` records (`m_ClassName`, `m_AssemblyName`, `m_Namespace`) and, when `ExtractionOptions.MonoBehaviourPayloads` is enabled, writes the raw payload exactly as stored.

The display name is `<owner>.<script class>` when both the owning GameObject and script resolve, `<script class>` when only the script resolves, and `monobehaviour_<pathId>` otherwise. A `.txt` sidecar containing `<namespace>.<class>, <assembly>` is written when the script has a non-empty assembly name. MonoBehaviour bodies are not decoded.

### Textures

`Texture2D` objects are decoded with AssetsTools.NET: `TextureFile.ReadTextureFile` reads the object, `FillPictureData` resolves pixel data from the bundle's `.resS` stream when needed, and `DecodeTextureImage` writes PNG. Current Android bundles store ASTC 6x6 pixel data outside the object in `.resS`; unsupported formats or empty pixel data cause the asset to be skipped without aborting the bundle.

### Meshes

`MeshReader` writes OBJ from `m_VertexData` and `m_IndexBuffer`:

- `m_MeshCompression` must be 0. Compressed meshes (`m_CompressedMesh`) are not decoded.
- `m_VertexCount` must be positive and `m_DataSize` must contain the vertex bytes.
- Up to four vertex streams are laid out. Each stream's stride is the furthest byte reached by any channel with a non-zero dimension (`offset + component size * dimension`), rounded up to a multiple of four. Streams are concatenated in stream order. A layout larger than the vertex data causes the mesh to be skipped.
- Channel 0 supplies positions (dimension at least 3), channel 1 supplies normals (dimension at least 3), and channel 4 supplies UVs (dimension at least 2). Missing channels are omitted from the OBJ.
- Vertices are written as `v`, `vt`, and `vn` records. Indices come from `m_IndexBuffer`: `m_IndexFormat` equal to 1 means 32-bit little-endian entries; other values mean 16-bit little-endian entries.
- Submeshes come from `m_SubMeshes` (`firstByte`, `indexCount`, `baseVertex`). Each submesh writes `g submesh<i>` and triangles from the index buffer using one-based indices. `baseVertex` is read but not added to indices.
- Face records include UV and normal indices only when those arrays have one entry per vertex.

### JSON exports

Particle systems and materials are written as pretty-printed JSON from the object's type tree. Arrays become JSON arrays; a struct whose only child is named `Array` is flattened to that array; byte arrays become the string `<N bytes>`; scalar values convert by Unity value type. A scalar that cannot be read is emitted as `null` so one bad field does not abort the bundle. JSON property names preserve the Unity serialized field names.

### Inventory and hierarchy

`assets.json` is an array of `{ PathId, TypeId, ClassName, Name, File, Note }`. `File` is the relative output path when a file was written, otherwise `null`. `Note` is null for most assets; a skipped MonoBehaviour payload uses `payload not written`, while a written MonoBehaviour payload uses `header decoded; body layout lives in the game's assembly`.

`hierarchy.json` is an array of `{ Name, Components, Children }`. Roots are Transforms whose `m_Father` is null or absent from the bundle. Each node's name comes from its owning GameObject or `(transform <id>)`; components come from the GameObject's `m_Component` references resolved to class names, with `Transform` omitted; children follow `m_Father` links. Hierarchy recursion stops at depth 64.

File names replace invalid path characters with `_`, trim surrounding whitespace, and fall back to `unnamed`. Duplicate names within one bundle get `_<pathId>` appended instead of overwriting an earlier file.
