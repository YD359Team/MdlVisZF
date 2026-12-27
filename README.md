# MdlVisZF

An independent Warcraft III model editor in development, written in C# on .NET 10.
The current Windows prototype uses ZeppelinForms 0.22.0.

## Inspect an MDX file

For a self-contained Windows x64 preview, download the artifact from a successful
[CI run](https://github.com/YD359Team/MdlVisZF/actions/workflows/ci.yml), extract the entire ZIP
and launch `MdlVisZF.Desktop.exe`. The sample `ChunkStats.dll` is beside the executable.

To build from source, install the .NET 10 SDK on Windows and run the following commands from the repository root.

```powershell
dotnet build MdlVisZF.slnx -c Release
dotnet run --project src/MdlVisZF.Desktop -c Release
```

Choose **Open MDX** and select a binary model. The inspector shows the raw format version,
the number of top-level chunks and their payload offsets and sizes. Use Previous and Next
to move through sets of ten. Opening a file never writes to disk.

The inspector checks the MDLX signature, chunk boundaries and a single four-byte VERS.
It accepts unknown version numbers and repeated opaque chunks. A successful scan says
nothing about the validity of geometry, animation or materials. Rendering, MDL text import,
editing and saving are pending.

## Checks

```sh
dotnet run --project tests/Checks -c Release
```

The checks use synthetic containers. Game files and the Delphi sources are excluded.

[Design notes and roadmap](docs/roadmap.md) · [MIT](LICENSE)

## Try the sample C# analyzer

After building Release, open an MDX and click **Run trusted analyzer DLL…**.
Select `samples/ChunkStats/bin/Release/net10.0/ChunkStats.dll` to see tag counts and the eight
largest groups by total payload size. Only select DLLs you trust. They run synchronously
with your permissions and can freeze or terminate the application.

To write a single-assembly plugin, reference MdlVisZF.Core, implement IMdxAnalyzer in one
public concrete class with a public parameterless constructor and return a short text report.
The contract is experimental. Sidecar dependencies and background tasks are unsupported.

Run the integration checks after building the solution.

```sh
dotnet run --project tests/Checks -c Release --no-build -- samples/ChunkStats/bin/Release/net10.0/ChunkStats.dll
```
