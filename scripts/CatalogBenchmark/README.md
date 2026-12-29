# Read-only Core catalog benchmark

This standalone developer utility compares the actual compiled `LumaToolKit.Core.dll` from the previous release and a candidate, using separate assembly load contexts and the same catalog input. It measures the synchronous Core work behind catalog refresh, **not** the WPF window's first frame or end-to-end startup time.

## What is measured

- Inspect all registered entries, discover unregistered application directories, inspect those discovered entries.
- `baseline-full`: prior Core `Inspect(AppEntry)` including file version metadata.
- `candidate-full`: candidate Core `Inspect(AppEntry)` including file version metadata.
- `candidate-initial`: candidate Core `Inspect(AppEntry, includeFileVersion: false)` (initial UI refresh behavior; lazy visible metadata is not included).
- One warmup per mode, then a rotating execution order over the requested number of measured rounds. Reports medians per stage, allocation counts, discovered counts, and registered executable identity differences. This is warm-cache, not a cold-cache benchmark.
- Candidate's exact known stock mappings are normalized **in memory only**. Reads `apps.json` and optional `Settings.json` directly; does not call configuration services, log to the selected media, run programs, download files, scan SHA-256 of application EXEs, or change settings. The SHA-256 values in results identify only the two benchmark Core assemblies.
- The synthetic fixture has 135 app parents, 281 folders under Programs, 2,280 inert files and 55 registered apps. The fixture exists only in a unique temporary directory and is removed when the process finishes. It includes a foreign same-name `setup.exe` and a legitimate same-name Installer/Portable pair. Synthetic fake binaries are not representative of actual PE version reads.
- A real `--launcher` run writes nothing to the selected launcher or its USB tree; the JSON report goes to stdout and progress to stderr. Benchmark refuses Programs trees containing links or reparse points, because the historical resolver is not safe to run against arbitrary linked trees. Do not select a root containing inaccessible or very large data outside the intended application library.

## Run with .NET 10 SDK

Create a separate baseline directory from the v3.6.1 commit (`13f81d11347bc1a00f63826bbea45856816507cb`); a full second clone is not needed. Example for Linux/macOS, from the repository root:

```sh
mkdir -p /tmp/toolkit-bench-baseline
git archive 13f81d11347bc1a00f63826bbea45856816507cb Directory.Build.props src/LumaToolKit.Core | tar -xf - -C /tmp/toolkit-bench-baseline
dotnet build /tmp/toolkit-bench-baseline/src/LumaToolKit.Core/LumaToolKit.Core.csproj -c Release
dotnet build src/LumaToolKit.Core/LumaToolKit.Core.csproj -c Release
dotnet build scripts/CatalogBenchmark/CatalogBenchmark.csproj -c Release
dotnet scripts/CatalogBenchmark/bin/Release/net10.0/CatalogBenchmark.dll \
  --baseline /tmp/toolkit-bench-baseline/src/LumaToolKit.Core/bin/Release/net10.0/LumaToolKit.Core.dll \
  --candidate src/LumaToolKit.Core/bin/Release/net10.0/LumaToolKit.Core.dll \
  --synthetic --rounds 5 > catalog-results.json
```

The exact compiled DLL identifiers and timings are recorded in `results-3.6.1-to-3.6.2-linux.json`. They identify the cloud-built pre-final-alias Core binaries, not the published Windows WPF executable. The last scoped aliases were added after the initial physical-device pass; the stored earlier measurement is retained as historical evidence, not relabeled as the final build. The release commit/artifact must be validated separately.

## Windows (no installed SDK required)

The supplied self-contained `CatalogBenchmark.exe` bundle includes `baseline.dll` and `candidate.dll` next to it. Extract the bundle **to a temporary local folder, not the USB**. In PowerShell, from the extracted folder:

```powershell
.\CatalogBenchmark.exe --baseline .\baseline.dll --candidate .\candidate.dll --launcher 'E:\PortableLauncher' --rounds 3 > "$env:TEMP\luma-toolkit-catalog-benchmark.json"
```

For a preliminary pass use `--rounds 1`; a real-media warmup still precedes timed measurement. A slow older build can take several minutes per pass. Do not run Luma-ToolKit or another large disk task during the benchmark if a comparable measurement is required. This output is a Core timing, not evidence that the full WPF application rendered or that any external setup program ran.

To build the Windows runner yourself:

```powershell
dotnet publish scripts/CatalogBenchmark/CatalogBenchmark.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o out/CatalogBenchmark
```

Copy the two compiled Core DLLs beside it as `baseline.dll` and `candidate.dll`.
