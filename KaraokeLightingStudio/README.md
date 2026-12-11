# Karaoke Lighting Studio

Lighting Studio is separate from the production controller. This first version opens an existing `.klshow.json` file and, when present, its matching `.klcues.json` file. It provides a virtual timeline and a 2D view of the two side PARs and moving head. It never opens Art-Net, QLC+, or a DMX device.

## Run the current viewer

Build and start Studio:

```powershell
dotnet run --project .\KaraokeLightingStudio\KaraokeLightingStudio.csproj -c Release
```

You can also open a show when Studio starts:

```powershell
dotnet run --project .\KaraokeLightingStudio\KaraokeLightingStudio.csproj -c Release -- `
  ".\publish\shows\f36162258401a7ac0648c9efeea4864d04cd7f84fe14d43a2a7adde1a4228642.klshow.json"
```

Use **Open show** to choose another prepared show. Click the timeline to seek. **Play** advances the virtual performance and **Stop** returns to the start.

Audio playback, source-folder browsing, show generation, editing, physical-light preview, and the Windows installer remain pending. Physical preview will require an explicit enable action when it is added. The installer will package the .NET runtime so the destination workstation does not need a separate runtime installation.
