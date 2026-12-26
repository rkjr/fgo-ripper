# fgo-ripper

Download and decrypt Fate/Grand Order asset bundles from the game's public CDN. The tool resolves the current release, derives the bundle and manifest keys from gamedata, parses the asset manifest, and either writes decrypted `.unity3d` (UnityFS) bundles or extracts textures, meshes, particle systems, materials, MonoBehaviour payloads, and GameObject hierarchies.

## Requirements

The .NET 11 SDK. `global.json` pins 11.0.101 with `rollForward: latestFeature`. No Android device, game install, or existing dump is needed.

## Quick start

```console
dotnet build FgoRipper.slnx
dotnet run --project src/FgoRipper.Cli -- extract -o ./morgan --servant 704000
```

Standalone binary:

```console
dotnet publish src/FgoRipper.Cli -c Release -o dist
./dist/fgo-ripper --help
```

## Commands

| Command | Purpose |
| --- | --- |
| `gamedata` | Resolve the release and print version, release folder, key count, and manifest totals (`--json` for JSON). |
| `manifest` | List manifest entries by folder, leaf id (`-s`), or glob (`-f`), without downloading bundles. |
| `extract` | Download selected bundles and extract assets under `--out`. |
| `fetch` | Download selected bundles as decrypted `.unity3d` files under `--out`. |

Global options, per-command options, selection rules, output layout, and exit codes are in [docs/usage.md](docs/usage.md). Region support is in [docs/format.md](docs/format.md#regions-and-endpoints): `jp` is verified end to end, `na` requires `--app-ver`, and `cn` is rejected as unsupported.

## Library

`FgoRipper.Core` exposes `FgoSession`, `UnityAssetBundle`, and `BundleExtractor`. See [Library](docs/usage.md#library) for the API and a runnable example.

## Documentation

- [Usage](docs/usage.md): CLI reference, output layout, library API, caching.
- [Format](docs/format.md): endpoints, gamedata envelope, key derivation, manifest, bundle naming and decryption, cache schema, Unity extraction.
- [Architecture](docs/architecture.md): projects, module dependencies, session flow, error model.
- [Development](docs/development.md): build, analyzers, formatting, tests, coverage, mutation testing.

## Legal

Fate/Grand Order assets are copyright Aniplex, Lasengle, and TYPE-MOON. This project is unaffiliated and not endorsed. It automates downloads the game client performs; keep request rates modest, use extracted assets for personal study and preservation, and do not redistribute them.

## License

Code is dual-licensed under [MIT](LICENSE-MIT) or [Apache-2.0](LICENSE-APACHE), at your option. Game assets are not covered.

Prior art: `hexstr/FGOAssetsModifyTool`, `Francesco149/reversing-fgo`.
