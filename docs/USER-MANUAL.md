# Karaoke Lighting Controller user manual

## What the controller does

Karaoke Lighting Controller converts Digital Center playback events, prepared song analysis, and live Windows audio into DMX lighting. It controls the DMX cable directly without QLC+ in the normal configuration.

Digital Center remains the audio player. The lighting controller never plays, pauses, seeks, or changes the volume of a media file.

## Normal daily operation

1. Connect the USB-DMX cable and power on the fixtures.
2. Confirm that QLC+ is closed when direct FTDI output is selected.
3. Start Digital Center.
4. Play music or karaoke normally.

The first `music` or `karaoke` event starts one controller process without showing a window. Later events go to that resident process. Stopping a track sends blackout but leaves the process ready for the next track.

If the controller remains in blackout with no new command for 20 minutes, it sends the final blackout frames, releases the DMX cable, and exits. A new command restarts or cancels that timer as appropriate.

At the end of the session, run:

```powershell
& "$env:LOCALAPPDATA\Programs\Karaoke Lighting Controller\KaraokeLightingController.exe" shutdown
```

Shutdown blackouts the rig, sends the final DMX frames, releases the FTDI cable, and exits. If the controller is not running, the same command sends a one-shot safety blackout and exits.

## Command reference

| Command | Result |
| --- | --- |
| `start "music" "artist" "title" "file-or-URL" "cover-URL" "position-ms" "duration-ms"` | Starts music lighting and aligns its clock to Digital Center. |
| `start "karaoke" "artist" "title" "file-or-URL" "cover-URL" "position-ms" "duration-ms"` | Starts karaoke lighting and aligns its clock to Digital Center. |
| `pause "position-ms" "duration-ms"` | Holds the current scene and moving-head position. |
| `resume "music-or-karaoke" "artist" "title" "file-or-URL" "cover-URL" "position-ms" "duration-ms"` | Resumes and realigns the current show. It can also switch between original and instrumental files. |
| `stop` | Sends blackout but keeps the resident process ready. Repeated Stop events are safe. |
| `music "artist" "title" "file-or-URL" "cover-URL"` | Legacy music command retained for compatibility. |
| `karaoke "artist" "title" "file-or-URL" "cover-URL"` | Legacy karaoke command retained for compatibility. |
| `photobooth` | Shows steady full white on verified fixtures, stops moving effects, and starts the safety timer. |
| `spot` | Points the background moving head to the calibrated front position at full steady white. All other fixtures remain off. |
| `blackout` | Turns the programmed fixture outputs off but keeps the resident process running. |
| `shutdown` | Blackouts, releases the DMX transport, and exits. |
| `manual` | Opens the visible test window only when no controller instance is already running. |
| No arguments | Sends blackout. |
| `movie`, `video`, or an unknown first argument | Sends blackout regardless of later arguments. |

Artist, title, file, and cover URL values should always be quoted. Missing artist or title causes blackout. A missing file also causes blackout unless Digital Center supplies valid shared-track metadata in the cover URL.

## Music and karaoke behavior

The mode supplied by Digital Center controls the fixture roles.

- `music` uses brighter side washes and blends them into the centre RGBW fixture as a mood wash.
- `karaoke` uses a lower brightness ceiling and holds the centre RGBW fixture as a steady white singer spot.
- The moving head is an accent in both modes. Its motion slows for verses and ballads and becomes quicker for solos, drums, opera, and hard-rock sections.

The side PARs respond to live audio. Bass onsets produce alternating red-orange pulses. Sharp transients add brief pale accents. The broad colours and sections come from the prepared show when one is available.

Selected prepared shows may contain authored `disco` strobe sections at chorus entrances or other suitable transitions. The moving head travels to its configured front position in darkness while the other lights continue normally. At the cue time, the moving head uses open white, full dimmer, and its fastest hardware-strobe setting. The singer light blacks out and both side PARs drop to five percent. When the cue ends, those three lights immediately resume the current show. Each cue file sets its own duration, from a brief burst up to ten seconds. Live fallback never creates strobe effects.

## Prepared shows and live fallback

The controller first looks for a prepared `.klshow.json` file beneath the configured `showRoot`. It preserves the media file's relative folder and uses an `artist - title` filename. Unicode dashes, curly quotes, and prime marks in incoming metadata resolve to ASCII hyphens and apostrophes in the show filename.

Example:

```text
C:\KaraokeLightingExample\Music\ABBA\ABBA - ABBA - Chiquitita.flac
    becomes
C:\KaraokeLightingExample\Shows\ABBA\ABBA - Chiquitita.klshow.json
```

An optional `.klcues.json` file beside the show adds named sections and timed accents. Rebuilding generated analysis does not overwrite the cue file.

If the karaoke instrumental is a different edit from the music recording, the controller checks for an override beneath `showRoot\Karaoke` before loading the shared show. The override keeps karaoke timing accurate without replacing the music analysis. Karaoke falls back to the shared show when no override exists. Music never loads a karaoke override.

If no compatible prepared show exists, the controller starts live fallback lighting. It chooses a repeatable colour family from the artist and title, or uses suitable cover-art colours when the artwork has enough colour information.

For a track shared from another Digital Center computer, the local file path may be empty. The controller recognizes valid shared-track metadata and starts live lighting. Karaoke searches its override tree first, then the shared tree. Music searches only the shared tree. It refuses to choose if several files in the selected tree have the same name.

## Pause, resume, restart, and seek

Digital Center 6.0.28 sends explicit Pause and Resume events with playback position and duration in milliseconds. Pause holds the current scene and moving-head position. Resume sets the prepared-show clock to the supplied position. The same Resume event handles the karaoke countdown and switching between original and instrumental files. Previous and Next send a new Start event at position zero.

Digital Center does not send an event when the user seeks while playback continues. Seeking while paused works because the following Resume contains the new position. For an active seek, pause and resume once to realign immediately.

The audio-silence detector remains as a fallback. If output stays silent for 900 milliseconds where the prepared track expects sound, it freezes the prepared timeline. Quiet passages present in the prepared recording continue normally.

## Photobooth mode

Run `photobooth` with or without extra arguments. It ignores the metadata and sends a steady white scene to the verified fixtures. The moving head stops at its safe centre position with open white and no gobo or strobe.

The default safety timeout is 60 seconds. Another `photobooth` command restarts the timer. Any `music`, `karaoke`, `blackout`, or supported replacement command takes control immediately.

The HYUDJ fixture at `d018` uses full steady white in photobooth mode. Its strobe, automatic-program, and sound-control channels remain disabled.

### Digital Center photo sessions

Set `Command when a photo countdown starts` to run the controller with `photobooth`. Set `Command when a photo has been taken` to run it with `blackout`.

Digital Center sends both commands for each still picture. In the verified three-shot `strip` layout, the events were:

| Shot | Index and total | Countdown | Result after capture |
| --- | --- | --- | --- |
| 1 | `1` of `3` | 5 seconds | The next countdown started 2 ms later. |
| 2 | `2` of `3` | 2 seconds | The next countdown started 6 ms later. |
| 3 | `3` of `3` | 2 seconds | Final stop event, mapped to blackout. |

The two middle handovers are shorter than one controller DMX frame, so they do not intentionally insert a dark frame between pictures. When the photo taken event is mapped to `blackout`, the final stop turns off all fixtures. If that stop never arrives, the 60-second photobooth safety timer blackouts the rig.

Digital Center's Motion mode sends one start and one stop for the complete motion capture. It does not send a pair for every picture. The still-photo sequence above was physically triggered and recorded with Digital Center 6.0.31 on 29 September 2026. Motion mode was not part of that test.

## Spot mode

Run `spot` with or without extra arguments. The moving head at `d001` moves to pan `40`, tilt `255`, then uses open white at full intensity. The colour wheel stays on clean white, the gobo stays open, and strobe, automatic, and sound modes remain disabled. Both side PARs and the singer light at `d018` stay off.

The default spot timeout is 10 minutes. Another `spot` command restarts it. Change `backgroundSpot.pan`, `backgroundSpot.tilt`, `backgroundSpot.movementSpeed`, or `backgroundSpot.timeoutSeconds` if the fixture mounting position changes. Movement speed runs from `0`, fastest, to `255`, slowest. The tested setting is `80`.

## Visible manual mode

Manual mode is for fixture tests. It is not required during normal Digital Center operation.

First stop the headless controller:

```powershell
$controller = "$env:LOCALAPPDATA\Programs\Karaoke Lighting Controller\KaraokeLightingController.exe"
& $controller shutdown
& $controller manual
```

The window has RGB sliders, colour presets, a fade-time control, Blackout, and a 90-second rig preview. The preview demonstrates slow movement, colour flow, a faster solo section, and a green-and-gold finale. It does not play audio.

Closing the window sends blackout frames and releases the DMX output. Starting `manual` while the headless process is already running will not open a window because the controller permits only one instance.

## Configuration reference

The controller reads:

```text
%LOCALAPPDATA%\KaraokeLighting\Controller\lighting-settings.json
```

| Setting | Purpose |
| --- | --- |
| `schemaVersion` | Configuration format. Keep this at `1`. |
| `sourceRoots` | Music and karaoke library folders used to derive friendly show paths. Several roots are allowed. |
| `showRoot` | Root folder containing prepared shows and cue files. |
| `output.mode` | `ftdi` for direct cable output or `artNet` for the QLC+ fallback. |
| `output.ftdiSerialNumber` | Serial number of the FTDI Open DMX cable. |
| `output.artNetHost` | QLC+ or Art-Net receiver address. |
| `output.artNetUniverse` | Art-Net universe, normally `0` for QLC+ Universe 1. |
| `backgroundSpot.pan` | Moving-head pan for `spot`. The calibrated value is `40`. |
| `backgroundSpot.tilt` | Moving-head tilt for `spot`. The calibrated value is `255`. |
| `backgroundSpot.movementSpeed` | Speed used while moving into the spot position. `0` is fastest and `255` is slowest. The default is `80`. |
| `backgroundSpot.timeoutSeconds` | Maximum uninterrupted spot duration. The default is 600 seconds, or 10 minutes. |
| `safety.staleStateTimeoutMilliseconds` | Time before the FTDI output worker applies blackout if the show engine stops updating frames. |
| `safety.photoboothTimeoutSeconds` | Maximum uninterrupted photobooth duration. The default is 60 seconds. |
| `safety.blackoutShutdownMinutes` | Time spent continuously in blackout before the resident controller exits. The default is 20 minutes. |

Run `shutdown` before editing the configuration. The resident process keeps the configuration it loaded at startup.

## Status and logs

The controller data folder is:

```text
%LOCALAPPDATA%\KaraokeLighting\Controller
```

`status.json` reports:

- The current command, artist, and title
- Local, remote, or shared source information
- The selected prepared-show path
- The active cue section
- FTDI or Art-Net output state
- Number of DMX frames sent
- Live-audio capture state
- Playback state, including an inferred prepared-show pause

Daily text logs use filenames such as `controller-20260903.log`. Logs record commands, show lookup results, pause and resume decisions, output failures, safety blackouts, and shutdown. Shared-track access tokens are not written to the log or status file.

## Troubleshooting

### No fixtures respond

1. Run `blackout`, then `shutdown`.
2. Confirm that the fixtures have power and the DMX chain is connected.
3. Confirm that QLC+ is closed in direct FTDI mode.
4. Check the FTDI serial number in `lighting-settings.json`.
5. Check `status.json` and the latest log for an output or cable error.
6. Confirm every fixture's start address and channel mode.

### One fixture shows the wrong colour or moves unexpectedly

The address or channel mode is probably wrong. Blackout the rig, isolate the fixture, and compare its display with the fixture table in the setup guide and its supplied manual. Do not test unknown channels while the beam points at people.

### A colour stays on when using QLC+

Return every QLC+ Simple Desk fader to zero and confirm that Universe 1 has Passthrough enabled. A raised desk fader can override a lower Art-Net value.

### Live beat accents do not respond

Check the `liveAudio` value in `status.json`. Digital Center must play through the default Windows output device because the controller listens with WASAPI loopback. Audio from unrelated Windows applications can also trigger live accents.

### A prepared show does not load

Check the `show` and `state` fields in `status.json`, then read the latest log. Common causes are:

- The media file is outside every configured source root
- The relative show folder or `artist - title.klshow.json` filename is wrong
- The recording duration does not match the saved show
- Several shared-track show files have the same artist-title filename
- The JSON file is damaged or uses an unsupported schema version

The controller uses live fallback instead of stopping playback when a show is unavailable.

### Pause does not freeze a prepared show

Confirm that `status.json` names a prepared show and that `liveAudio` reports active capture. The controller does not infer pause during a section that the saved analysis also considers quiet.

### A restart or seek is out of step

Stop the track and start it again. Digital Center currently sends no restart or playback-position event, so the controller cannot distinguish a seek from continuous playback.

### The controller will not release the USB cable

Run:

```powershell
& "$env:LOCALAPPDATA\Programs\Karaoke Lighting Controller\KaraokeLightingController.exe" shutdown
```

Wait a few seconds, then check Task Manager for `KaraokeLightingController.exe`. If the process remains after a logged shutdown, end that process and power-cycle the USB-DMX cable before reopening QLC+.

## Safety

- Blackout before changing fixture addresses, modes, cables, or mounting positions.
- Keep moving beams above eye level and away from cameras, mirrors, and reflective surfaces.
- Test the complete moving-head path in an empty room.
- Do not enable fixture auto, sound, or reset channels during normal use. Hardware strobe runs only from an authored cue on a selected track.
- Do not rely on disconnecting DMX as a blackout. Many fixtures hold their last received state.
- If software blackout fails, switch off fixture power using the venue's safe power procedure.

The direct-output worker has a two-second stale-state blackout watchdog. This protects against a stalled show engine but does not replace safe mounting, correct addressing, or accessible fixture power.

## Backup, upgrade, and removal

Back up these items before moving or rebuilding the workstation:

- `%LOCALAPPDATA%\KaraokeLighting\Controller\lighting-settings.json`
- The complete `showRoot` tree
- Every `.klshow.json` file
- Every `.klcues.json` file

An in-place installer upgrade preserves the user configuration. Uninstalling the controller leaves the configuration and show library in place. Recheck output mode, FTDI serial number, source roots, and the show root after moving to another computer.
