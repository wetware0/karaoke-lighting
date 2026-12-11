# Karaoke lighting controller

This is the headless PC-side lighting controller for a four-fixture rig: two PAIFIEVD RGB PARs, one U`King ZQ02001 mini gobo moving head, and one HYUDJ HYU-7x12-1 RGBW PAR.

The two side PARs use this tested three-channel map:

| DMX channel | Function |
| --- | --- |
| 1 | Red |
| 2 | Green |
| 3 | Blue |

The planned rig uses these unique, non-overlapping addresses:

| Fixture | Role | Mode | Start address | Channels |
| --- | --- | --- | --- | --- |
| U`King ZQ02001 | Rear/centre moving accent | 11 channel, verified | `d001` | 1-11 |
| PAIFIEVD RGB PAR 1 | Left wash | 3 channel | `d012` | 12-14 |
| PAIFIEVD RGB PAR 2 | Right wash | 3 channel | `d015` | 15-17 |
| HYUDJ HYU-7x12-1 | Singer spot/centre wash | 8 channel | `d018` | 18-25 |

Connect the fixtures as one DMX chain and terminate the final fixture. If a new light uses a different channel mode, its address must start after the previous fixture's complete channel range.

The fixture maps and first-arrival test procedures are in [docs/FIXTURE-PROFILES.md](docs/FIXTURE-PROFILES.md). Verify each supplied manual and every channel before normal use, because manufacturers sometimes revise inexpensive fixtures without changing the listing.

New workstation installation is covered by [docs/USER-SETUP-GUIDE.md](docs/USER-SETUP-GUIDE.md). Normal operation, commands, status, and troubleshooting are covered by [docs/USER-MANUAL.md](docs/USER-MANUAL.md). Both files are installed with the controller and have Start menu shortcuts.

The separate virtual viewer is documented in [KaraokeLightingStudio/README.md](KaraokeLightingStudio/README.md). Delivery progress for the controller and Studio is tracked independently in [docs/PROJECT-PLAN.md](docs/PROJECT-PLAN.md).

The controller uses direct FTDI Open DMX output by cable serial number. Art-Net through QLC+ remains a selectable fallback. Direct output to the PAR at `d015` passed its visible test on 3 September 2026.

## QLC+ setup

In QLC+ Inputs/Outputs, configure Universe 1 with both of these mappings:

- Input: Art-Net on the interface that receives the controller's packets
- Output: `DMX USB`, `FT232R USB UART`, `Open TX`

Select Universe 1 and enable `Passthrough`. Without passthrough, QLC+ receives the Art-Net packets but does not forward them to the USB-DMX output.

Return every Simple Desk fader to zero. QLC+ merges input and desk values, so a raised desk fader can stop the app from lowering that colour.

The old single-PAR test used `d001`. Do not use that address for either PAIFIEVD now that the U`King occupies it.

The current app sends a complete 512-channel DMX frame. It drives the verified side PARs at `d012` and `d015`, the HYUDJ RGBW centre PAR at `d018`, and the moving head at `d001`. The app programs every fixture directly. The moving head produces smooth wide sweeps, a small figure-eight tilt, clean colour-wheel positions, and clean gobo positions. Motion slows for intros, verses, and ballads, then becomes quicker for guitar solos, drum features, and hard-rock sections. Karaoke uses a steady white centre spot. Music blends the two side colours into a centre mood wash. Photobooth uses full steady white on all four fixtures. `spot` points only the moving head toward the calibrated front position and turns on steady open white at full intensity.

The complete output path was tested against the connected rig on 2 September 2026. The moving head's three upper-wall positions and several wheel values were checked in the room. Its supplied manual then identified the exact single-colour and gobo ranges and showed that value `90` deliberately produces a split beam. Programmed motion stays inside pan `88-168` and tilt `188-212` for the next room test. Blackout sets its dimmer, auto, sound, strobe, and reset channels to zero and parks it at the top-centre of the rear wall.

## Run

Digital Center starts the controller. `karaoke`, `music`, `photobooth`, and `spot` run without a visible window. The first active command starts one resident process; later commands are forwarded to it.

```powershell
.\publish\KaraokeLightingController.exe
```

The karaoke hook command is:

```powershell
.\publish\KaraokeLightingController.exe `
  karaoke `
  "ABBA" `
  "Chiquitita" `
  "D:\Media\ABBA\ABBA - ABBA - Chiquitita.flac"
```

The Digital Center argument order is:

```text
KaraokeLightingController.exe karaoke "artist" "title" "audio file" "cover URL"
```

Quote every placeholder. The app reads embedded cover artwork from a local audio file first, then uses the optional fifth positional cover URL as a fallback. `--cover-url` remains available for manual testing.

If the hook supplies no artist or title, the app sends blackout. A missing path also sends blackout unless the fifth argument is a valid Digital Center shared-track URL. All of these forms black out the lights:

```text
KaraokeLightingController.exe
KaraokeLightingController.exe blackout
KaraokeLightingController.exe karaoke
KaraokeLightingController.exe karaoke "" "" ""
KaraokeLightingController.exe any-other-hook-type "artist" "title" "source"
```

`movie`, `video`, and every unsupported first argument mean blackout, regardless of any additional metadata. `photobooth` needs no metadata. It sets the verified fixtures to steady full white, disables movement and effects, and blackouts after the configured safety timeout, which defaults to 60 seconds. `spot` also needs no metadata. It lights only the moving head at the configured pan and tilt, uses the configured movement speed, then blackouts after its own 10-minute timeout.

Digital Center's photo countdown automation should call `photobooth`, and its photo taken automation should call `blackout`. A verified three-shot still-photo session sent one start and one stop per picture, with indexes 1 through 3 and a total of 3. The first countdown was 5 seconds and the next two were 2 seconds. The stop-to-start handovers between pictures were shorter than one 33 millisecond DMX frame. Mapping the final stop to `blackout` turns off the rig. Digital Center documents Motion mode as one event pair for the complete capture.

Only one controller process stays running. Later hook calls forward their raw arguments to that process, so a damaged client-side settings file cannot block an explicit blackout. Logs and `status.json` are written under `%LOCALAPPDATA%\KaraokeLighting\Controller`.

Run `KaraokeLightingController.exe shutdown` to stop the resident process. It applies blackout, sends the final DMX frames, releases the configured transport, and exits. If no resident process exists, the command sends a one-shot safety blackout and exits. The resident process also shuts down after 20 continuous minutes in blackout by default. `safety.blackoutShutdownMinutes` controls that delay.

## Prepare an audio-driven show

The show builder requires `ffmpeg.exe` on `PATH`. Prepare a karaoke show before the performance with:

```powershell
.\publish\KaraokeLightingShowBuilder.exe `
  karaoke `
  "ABBA" `
  "Chiquitita" `
  "C:\KaraokeLightingExample\Karaoke\ABBA\ABBA - ABBA - Chiquitita.instrumental.mp3"
```

The builder decodes the audio to a low-rate mono analysis stream. It records a normalized energy curve every 50 milliseconds, detected beat times, downbeats, the chosen two-colour palette, track duration, and source fingerprints. Strong cover colours select the nearest clean colour family. Pale or missing artwork uses a stable track-based rotation across blue, red, magenta, green, yellow, amber, cyan, and violet. It saves the result under the configured show root while preserving the source subfolder. For example, both Chiquitita copies resolve to `C:\KaraokeLightingExample\Shows\ABBA\ABBA - Chiquitita.klshow.json`.

Show filenames use ASCII hyphens and apostrophes. The resolver converts Unicode dash, curly quote, and prime variants before lookup, so older tags still find the same show. Windows does not allow a straight double quote in a filename, so curly double quotes become apostrophes.

To fill every missing show beneath the configured music root, run:

```powershell
.\scripts\build-full-library-shows.ps1 -MusicRoot 'C:\KaraokeLightingExample\Music' -ShowRoot 'C:\KaraokeLightingExample\Shows' -ThrottleLimit 12
```

The full-library batch reads tags when an older filename does not follow the normal `artist - artist - title` pattern. It skips completed shows, keeps authored cue files, records duplicate show targets under `artifacts\BuildReports`, and can resume after an interruption.

When a karaoke or music hook starts the controller, it resolves the supplied file against the configured source roots and loads the friendly prepared-show path. Compatible music and karaoke copies share the same show. Karaoke first checks the `Karaoke` folder beneath the show root for a mode-specific override, then falls back to the shared show. Runtime mode applies the lower karaoke brightness ceiling. A duration mismatch rejects an incompatible recording.

Local media paths remain the primary lookup. When Digital Center plays a track shared by another machine, `{path}` is empty and `{coverurl}` identifies the media server. The controller accepts that as a fallback, starts live WASAPI lighting immediately, and searches for one unique `artist - title.klshow.json` file. Karaoke searches the override tree first. Music searches the shared tree and ignores karaoke overrides. If no match exists, it keeps the live fallback. If several files match, it chooses none and logs the ambiguity. It never writes the shared access token to its log or status file.

The controller also listens to the default Windows playback device through WASAPI loopback. Live bass onsets produce alternating hot red-orange side pulses. Sharp transients, such as snare hits and cymbal crashes, add a short pale accent that fades over 420 milliseconds. `status.json` reports the capture state, active show, cue, transport, and frame count.

Prepared cue files may add an authored `disco` strobe section. The moving head travels to the calibrated front position while dark. At the cue time it switches to open white, full dimmer, and hardware-strobe value `249`. The singer light blacks out and both side PARs drop to five percent for the same authored duration, then all three resume the current show. Each cue may last up to ten seconds and playback enforces a ten-second cooldown. Strobe is opt-in and belongs only in tracks and musical sections where it has been deliberately authored. Live fallback cannot trigger it.

Production audio ownership is strict. Digital Center owns playback, pause, seek, volume, and audio output. The lighting controller never plays the supplied media file. It reads tags and prepared analysis from the file, then listens to the sound Digital Center sends to the default Windows output device. `ffplay` is used only as a separate manual test source during development and is not launched by the controller.

Optional `.klcues.json` files add hand-authored sections without changing generated audio analysis. The Money for Nothing show uses magenta and electric blue for its guitar entrance and two instrumental breaks. The active cue name is available in `status.json`.

The Don't Lose My Number cue file speeds up palette movement during its long drum feature and final drive. The Bohemian Rhapsody cue file has separate treatments for the opening voices, piano ballad, guitar solo, opera, hard rock section, finale, and fade. A timed gold accent blooms at 5:48.05 and decays with the final gong.

Sections can also scale the live kick and transient response. The Tennessee Whiskey show uses this to preserve warm, slow washes while allowing gentle rhythmic movement; faster theatrical sections can retain or exaggerate the normal live accents.

The Crying Shame cue file is green-led, with blue shadow colours and an amber guitar break. This gives the catalogue a deliberate contrast instead of letting every hand-authored show settle on blue and yellow.

Live capture starts only for `karaoke` and `music` commands. Manual mode and blackout do not capture audio. If Windows capture is unavailable, the prepared show continues without live accents or pause detection.

Digital Center 6.0.28 supplies explicit Start, Pause, Resume, and Stop events. Pause holds the prepared timeline and moving-head position. Resume realigns the show to the supplied millisecond position, including after the karaoke countdown, a paused seek, or an original/instrumental switch. Previous and Next send a new Start at position zero. Seeking while playback continues sends no event, so pause and resume once after an active seek to realign immediately.

The audio-silence fallback remains active. If Windows output stays silent for 900 milliseconds while the saved analysis expects audible music, the controller freezes the prepared timeline and moving-head motion. Quiet passages already present in the saved analysis continue normally.

The pause fallback was verified with the prepared Chiquitita show through Digital Center. The controller logged the inferred pause and resume, held the physical lights, and returned to blackout when playback stopped.

Only `music` selects centre-mood behavior. `movie` blackouts:

```text
KaraokeLightingController.exe music "artist" "title" "file-or-URL"
KaraokeLightingController.exe movie "artist" "title" "file-or-URL"  # blackout
```

Named arguments remain available for manual testing:

```powershell
.\publish\KaraokeLightingController.exe `
  manual `
  --title "Never Tear Us Apart" `
  --artist "INXS" `
  --file "D:\Music\INXS\Never Tear Us Apart.mp3"
```

Manual mode includes a `90 sec preview` button. It demonstrates the new moving-head director without playing audio. The preview moves through slow drift, flowing colour, a faster guitar-solo section, and a green-and-gold finale. It blacks out when the 90 seconds finish. The separate Blackout button stops it immediately.

The repository's `KaraokeLightingController/lighting-settings.example.json` supplies the starting configuration for builds and installers. The local `lighting-settings.json` contains the music and karaoke source roots, show root, output mode, FTDI serial, Art-Net endpoint, calibrated background-spot position and timeout, two-second stale-state watchdog, photobooth timeout, and blackout idle-shutdown delay. An installed controller reads it from `%LOCALAPPDATA%\KaraokeLighting\Controller`. A development build falls back to the file beside the executable. Set `KARAOKE_LIGHTING_CONFIG` to an absolute path for an isolated diagnostic run.

Fixture addresses remain fixed to the tested rig map so a command-line option cannot accidentally send RGB values to the moving head.

## Build and test

```powershell
dotnet build .\KaraokeLightingController\KaraokeLightingController.csproj
dotnet run --project .\KaraokeLightingController.Tests\KaraokeLightingController.Tests.csproj
dotnet build .\KaraokeLightingShowBuilder\KaraokeLightingShowBuilder.csproj -c Release
.\scripts\publish-controller.ps1
```

The publish script creates a self-contained Windows x64 payload in `artifacts\controller\win-x64`. The destination PC does not need .NET installed. `scripts\build-controller-installer.ps1` builds the installer after Inno Setup 7 or 6 is installed on the development PC. The installed deployment and Digital Center hook instructions are also available in [docs/CONTROLLER-DEPLOYMENT.md](docs/CONTROLLER-DEPLOYMENT.md).
