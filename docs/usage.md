# Usage

## Global options

These options apply to every subcommand.

| Option | Behavior |
| --- | --- |
| `-r, --region <jp\|na\|cn>` | Server region. `jp` is the default. Aliases `japan`, `en`, `usa`, and `china` are accepted case-insensitively. `cn` is rejected before any network request. |
| `--app-ver <version>` | Request this client version instead of probing the server. Required for `na`. |
| `-v, --verbose` | Print per-item progress to stderr. Unexpected failures also print their exception details. |
| `--no-cache` | Skip reading and writing the gamedata cache. Gamedata is downloaded every run. |
| `-q, --quiet` | Suppress progress output on stderr. Results still go to stdout. |

## Selection

`fetch`, `extract`, and `manifest` accept two repeatable selector options:

| Option | Behavior |
| --- | --- |
| `-f, --filter <glob>` | Match the full manifest path. `*` matches any run of characters, `?` matches one character, and matching is case-insensitive. Other characters are literal. |
| `-s, --servant <id>` | Match an entry whose last path segment equals `<id>` exactly. |

Both selectors combine as a union: an entry is selected when any filter or id matches it. With no selectors, `manifest` prints the folder overview, `fetch` requires `--all`, and `extract` exits with a usage error.

## Commands

### `gamedata`

Resolves the release and prints the region, app version, release folder, data version and update time, key-type count, manifest entry and bundle counts, and total manifest size. `--json` emits those values as an object with fields `region`, `appVersion`, `folderName`, `dataVersion`, `updatedAt`, `bundleKeyTypes`, `manifestHeader`, `entries`, `bundles`, and `totalBytes`.

### `manifest`

Lists manifest entries without downloading bundles.

Without selectors, it prints entries and bytes grouped by the first path segment. With selectors, it prints a table of `PATH`, `KIND`, `SIZE`, and `KEY`. `kind` is `bundle`, `audio`, or `movie`; `keyType` is `-` when absent.

`--json` without selectors emits `{ total, totalBytes, folders: [{ folder, entries, bytes }] }`. With selectors it emits an array of `{ path, size, kind, keyType, cdnFileName }`. When no entry matches, text output prints an error to stderr and exits 1; JSON output prints `[]` and exits 0.

### `fetch`

Downloads and decrypts bundles as `.unity3d` files.

| Option | Behavior |
| --- | --- |
| `-o, --out <dir>` | Required destination directory. |
| `--all` | Permit an empty selector. The empty selector then selects every bundle in the manifest. |
| `-c, --concurrency <n>` | Parallel downloads. Defaults to 16. Values below 1 are rejected. |
| `--force` | Overwrite existing non-empty files. Without it, existing non-empty files are skipped. |
| `--dry-run` | Print each selected entry as path, size, and CDN file name, then exit. |

Only entries whose kind is `bundle` are fetched; audio and movie entries are skipped even when selected. Each bundle is written to `<out>/<manifest path>.unity3d`, preserving the manifest directory structure. Manifest paths that resolve outside `<out>` are rejected with `FgoFormatException`. Per-bundle failures are collected, printed to stderr, and make the command exit 1.

### `extract`

Downloads selected bundles and extracts their assets under `--out`.

| Option | Behavior |
| --- | --- |
| `-o, --out <dir>` | Required destination directory. |
| `-c, --concurrency <n>` | Bundles processed in parallel. Defaults to the processor count. Values below 1 are rejected. |
| `--no-textures` | Skip `Texture2D` export. |
| `--no-meshes` | Skip `Mesh` export. |
| `--no-vfx` | Skip `ParticleSystem` export. |
| `--no-materials` | Skip `Material` export. |
| `--bundles` | Also write the decrypted bundle as `<bundle dir>/<leaf>.unity3d`. |
| `--dry-run` | Print the selected bundle paths, then exit. |

A selector is required; `extract` has no `--all` flag. Only `bundle` entries are processed. Output files are overwritten on each run; there is no skip-existing or force option. MonoBehaviour payloads and `hierarchy.json` are always written.

Each bundle writes into `<out>/<manifest path>/`:

```text
<out>/<manifest path>/
  assets.json
  hierarchy.json
  textures/<name>.png
  meshes/<name>.obj
  vfx/<name>.json
  materials/<name>.json
  monobehaviours/<owner>.<script>.bin
  monobehaviours/<owner>.<script>.txt
  <leaf>.unity3d                 # only with --bundles
```

The bundle directory is always created; subdirectories are created when they receive files. Invalid file-name characters are replaced with `_`, leading and trailing whitespace is trimmed, and an empty name becomes `unnamed`. Duplicate names in a bundle get `_<pathId>` appended. Components without an `m_Name` are named after the owning GameObject. A MonoBehaviour is named `<owner>.<script class>`, or `monobehaviour_<pathId>` when the script class cannot be resolved. The `.txt` sidecar contains `<namespace>.<class>, <assembly>` and is written when the script has an assembly name.

`assets.json` is an array of objects with fields `PathId`, `TypeId`, `ClassName`, `Name`, `File`, and `Note`. `File` is the relative output path or `null`; `Note` records MonoBehaviour handling (payload skipped or header decoded). `hierarchy.json` is an array of `{ Name, Components, Children }` trees; the `Transform` component is omitted from `Components`. Extracted VFX and material JSON preserves Unity serialized field names, with byte arrays rendered as `<N bytes>`.

## Exit codes

| Code | Meaning |
| --- | --- |
| `0` | Success. |
| `1` | Operation failure: network, IO, format, or server error; no matching entries; per-bundle failures; or command-line parse errors reported by `System.CommandLine` (missing required option, unknown argument). |
| `2` | Application usage error: unknown region, missing selector for `extract`, or invalid `--concurrency`. |
| `130` | Cancelled through the cancellation token. |

Progress and warnings go to stderr. Command results go to stdout.

## Cache

Only the unwrapped gamedata snapshot is cached; the `AssetStorage.txt` manifest is downloaded on every connection.

The cache file is `<LocalApplicationData>/fgo-ripper/cache/gamedata-<region>-<appVersion>.json` (on Linux, normally `~/.local/share/fgo-ripper/cache/`). It uses schema version 2, documented in [Format](format.md#gamedata-cache). A missing file, schema mismatch, or corrupt/unreadable cache is treated as a miss and gamedata is downloaded again. Cache write failures do not fail the run. `--no-cache` bypasses both reading and writing; `FgoSessionOptions.CacheDirectory` overrides the directory.

## Library

```csharp
using FgoRipper.Core;
using FgoRipper.Core.Extract;
using FgoRipper.Core.Unity;

using var session = await FgoSession.ConnectAsync(FgoRegion.Jp);
var entry = session.Manifest.Select(["NoblePhantasm/704000"]).Single();
var bytes = await session.DownloadBundleAsync(entry);
using var bundle = UnityAssetBundle.Open(bytes, entry.Path);
var result = BundleExtractor.Extract(bundle, "./out", new ExtractionOptions());
```

### Session

`FgoSession.ConnectAsync(FgoRegion region = FgoRegion.Jp, FgoSessionOptions? options = null, CancellationToken cancellationToken = default)` resolves endpoints, resolves or requests the client version, loads gamedata from cache or network, downloads and decrypts the manifest, and returns a session.

`FgoSessionOptions` properties:

| Property | Behavior |
| --- | --- |
| `HttpClient` | HTTP client to use. When omitted, the session creates and owns one. |
| `AppVersion` | Client version to request. When omitted, the server is probed if the region supports it. |
| `UseCache` | Reuse the gamedata cache. Defaults to `true`. |
| `CacheDirectory` | Cache directory override. |
| `Report` | Callback receiving short progress messages during connection. |

Session members: `Region`, `AppVersion`, `Gamedata`, `Manifest`, `BundleKeys`, and `DownloadBundleAsync(AssetBundleEntry, CancellationToken)`. `DownloadBundleAsync` rejects entries that are not `AssetKind.Bundle`, resolves the keyed or base cipher, verifies the `UnityFS\0` header, and returns decrypted bytes. `Dispose` disposes the HTTP client only when the session created it.

`Manifest` is an `AssetStorage` with `Header`, `Entries`, `Bundles`, `TotalSize`, `Parse(string)`, and `Select(pathPatterns, leafIds)`.

### Extraction

`UnityAssetBundle.Open(byte[] bundleBytes, string name)` wraps a decrypted bundle. Members: `AssetInfos`, `Read(AssetFileInfo)`, `ReadRawBytes(AssetFileInfo)`, `ReadTextureData(TextureFile)`, `ClassName(int typeId)`, and `Dispose()`.

`BundleExtractor.Extract(UnityAssetBundle bundle, string directory, ExtractionOptions options, Action<string>? report = null)` returns `ExtractionResult` with `Assets`, `Textures`, `Meshes`, `ParticleSystems`, `Materials`, `BytesWritten`, and `Skipped`. `ExtractionOptions` fields `Textures`, `Vfx`, `Materials`, `Meshes`, `MonoBehaviourPayloads`, and `Hierarchy` all default to `true`.

### Exceptions

`FgoException` is the base type. `FgoFormatException` marks payloads that do not match the expected format; `FgoServerException` marks server rejections or unexpected server state.
