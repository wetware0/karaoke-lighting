# Controller deployment

For a complete first-time walkthrough, use `USER-SETUP-GUIDE.md`. For commands, normal operation, and troubleshooting, use `USER-MANUAL.md`. The installer places both files beside the controller and adds Start menu shortcuts.

## Install and configure

Install Karaoke Lighting Controller for the Windows user who runs Digital Center. The controller is self-contained, so the destination workstation does not need a separate .NET installation.

The installer places the executable in:

```text
%LOCALAPPDATA%\Programs\Karaoke Lighting Controller
```

It creates the initial configuration in:

```text
%LOCALAPPDATA%\KaraokeLighting\Controller\lighting-settings.json
```

An upgrade does not replace that file. Uninstalling the controller does not remove it or anything under the configured show root.

Set every `sourceRoots[].path` value, `showRoot`, and the required `output` values for the new workstation. Leave `schemaVersion` at `1`.

The default `safety.blackoutShutdownMinutes` value is `20`. A new playback or photobooth command cancels the pending idle shutdown. Another blackout command restarts the 20-minute period.

## Direct FTDI output

Direct output requires the FTDI D2XX Windows driver for the Open DMX cable. Install the current CDM/D2XX driver from FTDI, reconnect the cable, and verify that Device Manager shows an FTDI USB serial device.

Replace `YOUR_FTDI_SERIAL` with the serial number of your cable.

```json
"output": {
  "mode": "ftdi",
  "ftdiSerialNumber": "YOUR_FTDI_SERIAL",
  "artNetHost": "127.0.0.1",
  "artNetUniverse": 0
}
```

Close QLC+ before using direct output. Only one program can own the cable. Controller logs and the current `status.json` are written beside the settings file.

## Digital Center hooks

In Digital Center 6.0.28 or later, open Administration, then Automation. Choose this same program for the playback Start, Pause, Resume, and Stop events:

```text
C:\Users\<Windows-user>\AppData\Local\Programs\Karaoke Lighting Controller\KaraokeLightingController.exe
```

Set each event's Parameters field as follows:

```text
Start:  "start" "{center}" "{artist}" "{title}" "{path}" "{coverurl}" "{position}" "{duration}"
Pause:  "pause" "{position}" "{duration}"
Resume: "resume" "{center}" "{artist}" "{title}" "{path}" "{coverurl}" "{position}" "{duration}"
Stop:   "stop"
```

Use the value buttons in Digital Center to insert each placeholder. Keep the quotation marks that Digital Center adds around text values.

To stop the resident controller, blackout the rig, release the FTDI cable, and exit cleanly, run:

```text
"C:\Users\<Windows-user>\AppData\Local\Programs\Karaoke Lighting Controller\KaraokeLightingController.exe" shutdown
```

Replace `<Windows-user>` with the account that runs Digital Center. Use the full expanded path because Digital Center is not required to expand environment variables in hook commands.

The cover-art value is a fallback. The controller first reads embedded artwork from a local media file. It uses the supplied HTTP or HTTPS cover URL only when embedded artwork is unavailable.

Pause holds the current prepared scene and moving-head position. Resume realigns the show to `{position}`. A karaoke Start may report a duration of zero before the countdown. The Resume event at the end of the countdown supplies the real duration. Previous and Next arrive as new Start events. Digital Center 6.0.28 does not send an event for seeking while playback continues.

### Photo booth capture hooks

Configure the two photo booth events under Administration, then Automation. Use the controller program path shown above for both events.

```text
Command when a photo countdown starts: "photobooth"
Command when a photo has been taken:     "blackout"
```

A normal multi-photo session sends one start and one stop event for every picture. A three-shot `strip` session was verified with Digital Center 6.0.31 on 29 September 2026. Digital Center sent indexes `1`, `2`, and `3`, with `{total}` set to `3`. The countdown values were `5`, `2`, and `2` seconds.

The stop for shots one and two was followed by the next start within 2 to 6 milliseconds. This is shorter than the controller's 33 millisecond DMX frame interval, so the controller normally applies the next white scene without sending a visible blackout frame between shots. With the production mapping above, the stop after the final picture blackouts the rig. The controller's 60-second photobooth timer remains a safety fallback if Digital Center fails to send the final stop.

Digital Center documents Motion mode as one start and one stop signal for the whole motion capture, rather than one pair per picture. The three-shot verification covered still photos, not Motion mode.

For a track shared by another Digital Center machine, `{path}` is empty and `{coverurl}` contains a `/server/cover` URL. The controller recognizes that URL as a fallback source and starts live WASAPI lighting. Karaoke checks the `Karaoke` override tree first and then the shared show tree. Music checks only the shared tree. It does not log the URL's access token.

An empty artist or title produces blackout. An empty path without valid shared-track metadata also produces blackout. `movie`, `video`, and unsupported centre names produce blackout. `photobooth` ignores additional values, holds a steady full-white scene, and blackouts after the configured safety timeout. `spot` also ignores additional values. It lights only the moving head at the configured front position and blackouts after its configured timeout.

## Art-Net fallback

To restore the QLC+ path, change `output.mode` to `artNet`. Configure QLC+ Universe 1 with Art-Net input, the Open DMX cable as its output, and Passthrough enabled. Start QLC+ before Digital Center.

## Transfer checklist

1. Copy the complete friendly show tree to the new `showRoot`.
2. Back up `lighting-settings.json`, all `.klshow.json` files, and all `.klcues.json` files.
3. Update the source roots, show root, and output settings.
4. Test `blackout`, one music track, one karaoke track, a rapid track change, a three-shot photobooth session, and `spot`.
5. Confirm that no controller or QLC+ window appears during direct-output playback.
