# Architecture

## Projects

| Project | Type | References |
| --- | --- | --- |
| `src/FgoRipper.Core` | Library (`net11.0`) | `AssetsTools.NET`, `AssetsTools.NET.Texture`, `BouncyCastle.Cryptography`; exposes internals to the test project |
| `src/FgoRipper.Cli` | Executable `fgo-ripper` | `System.CommandLine`, `FgoRipper.Core`; `InvariantGlobalization` enabled |
| `tests/FgoRipper.Core.Tests` | xUnit v3 executable | `xunit.v3`, `Microsoft.Testing.Extensions.CodeCoverage`, `FgoRipper.Core` |

Package versions live in `Directory.Packages.props`. Shared build properties live in `Directory.Build.props`.

## Core modules

```text
src/FgoRipper.Core/
  FgoSession.cs            connect, download, and session lifetime
  FgoSessionOptions.cs     optional HTTP client, version, cache, progress callback
  FgoRegion.cs             region enum
  FgoException.cs          FgoException, FgoFormatException, FgoServerException
  Crypto/
    Rijndael256.cs         BouncyCastle RijndaelEngine(256) CBC/PKCS#7 wrapper
    ApiFieldCipher.cs      gamedata field unwrapping
    AssetCipher.cs         manifest and bundle decryption, key-type splitting
    KeyMaterial.cs         base/stage key derivation per region
    KnownKeyMaterial.cs    fixed client key material
    CompressedPayloads.cs  gzip/bzip2 payload sniffer
  Gamedata/
    GamedataClient.cs      version probe, gamedata fetch, field unwrap
    GamedataSnapshot.cs    gamedata fields record
    GamedataCache.cs       per-region/version JSON cache (schema 2)
  Manifest/
    AssetStorage.cs        manifest parser and selector
    AssetBundleEntry.cs    manifest entry record and derived properties
    AssetKind.cs           Bundle, Audio, Movie
    BundleNaming.cs        SHA-1/MD5 CDN file-name derivation
    GlobPattern.cs         wildcard-to-regex translation with timeout
  Net/
    RegionEndpoints.cs     region hosts, capabilities, and URI builders
  Serialization/
    MsgPack.cs             minimal MessagePack reader
  Unity/
    UnityAssetBundle.cs    AssetsTools.NET wrapper and type-tree reader
    ValueFields.cs         generic type-tree accessors and JSON conversion
    MeshReader.cs          Mesh to OBJ conversion
  Extract/
    BundleExtractor.cs     per-bundle extraction and output writing
    ExtractionOptions.cs   extraction options and result records
src/FgoRipper.Cli/
  Program.cs               root command wiring
  CliHost.cs               error/exit mapping, reporter, selection, failure log
  GlobalOptions.cs         recursive global options
  Commands/                gamedata, manifest, fetch, extract
tests/FgoRipper.Core.Tests/ offline unit tests and opt-in live tests
```

`FgoSession` is the only Core type that talks to both gamedata and the manifest. `GamedataClient`, `RegionEndpoints`, `GamedataCache`, `KeyMaterial`, `CompressedPayloads`, `MsgPack`, `BundleNaming`, `GlobPattern`, `MeshReader`, and `ValueFields` are internal. The public library surface is `FgoSession`, `FgoSessionOptions`, `FgoRegion`, the exception types, `GamedataSnapshot`, `AssetStorage`, `AssetBundleEntry`, `AssetKind`, `AssetCipher`, `ApiFieldCipher`, `KnownKeyMaterial`, `UnityAssetBundle`, `BundleExtractor`, `ExtractionOptions`, `ExtractedAsset`, and `ExtractionResult`.

## Session flow

`FgoSession.ConnectAsync` performs these steps:

1. Create or adopt an `HttpClient` and resolve `RegionEndpoints` for the region. `cn` throws here.
2. If `AppVersion` is empty, reject regions with `RevealsVersion == false`; otherwise probe the JP gamedata endpoint for the current version.
3. Load `GamedataSnapshot` from the cache or fetch it from `GamedataClient`. A cache hit avoids the gamedata download; the manifest is always fetched.
4. Derive `AssetCipher` from `animalName` and `zooName`, download `AssetStorage.txt`, decrypt it, and parse `AssetStorage`.
5. Return a session holding the region, version, snapshot, cipher, manifest, endpoints, and HTTP client.

`DownloadBundleAsync` validates that the entry is a `Bundle`, computes its CDN URL from the release folder and derived file name, decrypts with the keyed or base cipher, and verifies the `UnityFS\0` magic before returning bytes.

## Extraction flow

`BundleExtractor.Extract` works on one bundle at a time:

1. Collect class names for every asset info.
2. Read all `GameObject` objects first and record their names and component path ids.
3. Read all `MonoScript` objects and record class, namespace, and assembly names.
4. Walk every asset, route by class id, write enabled categories, and append an `ExtractedAsset` inventory entry.
5. Write `assets.json`; when `ExtractionOptions.Hierarchy` is enabled, build and write `hierarchy.json`.

Per-asset read and export failures are caught and counted in `ExtractionResult.Skipped` so one malformed asset does not abort the bundle. The CLI runs bundles in parallel with `Parallel.ForEachAsync`; every bundle gets a directory derived from its manifest path, and `FailureLog` collects failures from parallel workers for one final report.

## Concurrency and lifetimes

- `FgoSession` disposes its `HttpClient` only when it created it. A failed connection disposes an owned client before rethrowing.
- `AssetCipher`, `AssetStorage`, and `GamedataSnapshot` are read-only after connection. `Manifest.Select` returns a new list, or the original entry list when no selector is supplied.
- `BundleExtractor` uses a per-call duplicate-name set guarded by a lock. CLI workers process different bundles in distinct directories.
- CLI counters use `Interlocked`; `FailureLog` uses `ConcurrentQueue`.
- Cancellation flows through `CancellationToken` to HTTP requests and `Parallel.ForEachAsync`; cancellation surfaces as `OperationCanceledException`.

## Error model

Core reports expected failures with `FgoException` subtypes: `FgoFormatException` for malformed payloads, keys, or bundle output, and `FgoServerException` for server rejections. Network and file operations propagate `HttpRequestException` and `IOException`. Invalid API arguments throw standard argument exceptions.

The CLI maps outcomes to exit codes in `CliHost.RunAsync`: `CliUsageException` to 2, `OperationCanceledException` to 130, `FgoException`, `HttpRequestException`, and `IOException` to 1, and unexpected exceptions to 1 with the exception printed to stderr only under `--verbose`. Progress and warnings go to stderr; results go to stdout. The full exit-code table is in [Usage](usage.md#exit-codes).

## Validation boundaries

- `fetch` resolves each output path and rejects any path that escapes `--out`.
- File names derived from asset names replace invalid path characters and disambiguate duplicates with the asset's path id.
- `ValueFields.TryPathId` ignores `m_PathID` 0 and references with `m_FileID != 0`; cross-bundle references are not resolved.
- Type-tree array and byte searches stop at recursion depth 4; hierarchy building stops at depth 64.
- Mesh export verifies that the computed stream layout fits inside `m_DataSize` before reading.
- Glob matching runs with a one-second regex timeout.
- `AllowUnsafeBlocks` is false for every project.
