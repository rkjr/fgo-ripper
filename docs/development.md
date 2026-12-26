# Development

## SDK and build

`global.json` pins SDK `11.0.101` with `rollForward: latestFeature` and selects `Microsoft.Testing.Platform` as the test runner. `Directory.Build.props` sets `net11.0`, `LangVersion=latest`, nullable reference types, implicit usings, and `AllowUnsafeBlocks=false` for every project. It also enables:

- `TreatWarningsAsErrors=true`
- `EnforceCodeStyleInBuild=true`
- `EnableNETAnalyzers=true`
- `AnalysisMode=All`
- `Deterministic=true`
- `ContinuousIntegrationBuild=true` when the `CI` environment variable is `true`

```console
dotnet build FgoRipper.slnx
dotnet test FgoRipper.slnx
```

Package versions are centrally managed in `Directory.Packages.props`. Shared analyzer packages are `AsyncFixer`, `Meziantou.Analyzer`, `Microsoft.VisualStudio.Threading.Analyzers`, `Roslynator.Analyzers`, and `SonarAnalyzer.CSharp`.

## Formatting and analyzer policy

The build is the lint. Formatting is checked by the same toolchain:

```console
dotnet format whitespace FgoRipper.slnx --verify-no-changes
dotnet format style FgoRipper.slnx --verify-no-changes
dotnet format analyzers FgoRipper.slnx --verify-no-changes
```

`CS1591` is suppressed globally because XML documentation is not required on every public member. `.editorconfig` disables individual analyzer rules only when they conflict with a stated project choice; each disabled rule has a comment explaining the choice. `src/FgoRipper.Cli/.editorconfig` and `tests/FgoRipper.Core.Tests/.editorconfig` hold project-specific overrides.

## Tests

`tests/FgoRipper.Core.Tests` is an xUnit v3 executable using `Microsoft.Testing.Platform`. It references `FgoRipper.Core` and receives internals through `InternalsVisibleTo`. `TreatWarningsAsErrors` is disabled for test code.

```console
dotnet test FgoRipper.slnx
```

A default run executes 63 test cases in about a second. Three are live-server tests in `LiveServerTests.cs` that return early unless `FGO_RIPPER_LIVE=1`; the other 60 run offline.

Offline tests cover:

- cipher round trips for manifest, base-key bundle, 32-character keyed bundle, 64-character keyed bundle, and gamedata fields
- key derivation vectors and region split rules
- bundle and streamed-media CDN naming vectors
- manifest parsing, malformed-row handling, kind classification, and selection
- glob matching
- MessagePack decoding and error cases
- endpoint construction and region capability checks

Encryption in round-trip tests is implemented independently in `TestCryptography.cs` against BouncyCastle, so production decryption code is tested against a separate encryption path.

Live tests are opt-in:

```console
FGO_RIPPER_LIVE=1 dotnet test FgoRipper.slnx
```

They connect to JP, verify version discovery and manifest parsing, download a base-key bundle and a keyed bundle (`Effect/weapon/495`), and extract `NoblePhantasm/704000` and `Servants/704000` to a temporary directory.

### Coverage

```console
dotnet test FgoRipper.slnx --coverage \
  --coverage-output-format cobertura \
  --coverage-settings tests/FgoRipper.Core.Tests/coverage.settings.xml
```

`coverage.settings.xml` restricts collection to `FgoRipper.Core.dll`. The coverage extension reports measurements without a threshold gate.

### Mutation testing

```console
dotnet tool restore
dotnet stryker
```

`stryker-config.json` targets `FgoRipper.slnx` at project `src/FgoRipper.Core/FgoRipper.Core.csproj`, uses the `mtp` test runner, runs the Standard mutation level with coverage analysis off, and writes ClearText and HTML reports. Thresholds are high 80, low 60, break 0. Mutation testing is not a build gate.

## CI

No CI workflow is checked into this repository. Run the build, format checks, and test commands above locally; setting `CI=true` enables deterministic continuous-integration build settings through `Directory.Build.props`.
