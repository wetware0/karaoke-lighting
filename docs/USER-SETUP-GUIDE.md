# Karaoke Lighting Controller setup guide

This guide installs the controller on a Windows 64-bit computer, connects the current DMX rig, and links it to Digital Center. Complete the steps in order on a new workstation.

## What you need

- The Karaoke Lighting Controller Windows installer
- A Windows 64-bit computer running Digital Center
- The FTDI Open DMX USB cable
- The FTDI D2XX Windows driver
- DMX cables for one daisy chain
- A DMX terminator for the final fixture
- The lighting fixtures and their supplied manuals
- A copy of the `LightShows` folder if prepared shows already exist

The controller installer includes the .NET runtime. The destination computer does not need a separate .NET installation.

## 1. Install the FTDI cable

1. Close QLC+ and any other DMX software.
2. Install the FTDI CDM/D2XX Windows driver.
3. Connect the Open DMX USB cable directly to the computer.
4. Open Windows Device Manager and confirm that Windows detects an FTDI USB serial device.
5. Keep the cable connected while configuring the controller.

Only one application can own the FTDI cable. QLC+ must remain closed when the controller uses direct FTDI output.

## 2. Set the fixture modes and addresses

Set each fixture before connecting the full chain.

| Fixture | Role | Mode | Start address | Reserved channels |
| --- | --- | --- | --- | --- |
| U`King ZQ02001 | Moving accent | `CH11` | `d001` | 1-11 |
| PAIFIEVD RGB PAR | Left wash | 3-channel RGB | `d012` | 12-14 |
| PAIFIEVD RGB PAR | Right wash | 3-channel RGB | `d015` | 15-17 |
| HYUDJ HYU-7x12-1 | Singer spot or centre wash | 8-channel, verified | `d018` | 18-25 |

The U`King, both PAIFIEVD units, and the HYUDJ channel map have been tested. Keep the HYUDJ at `d018` so it does not overlap the right PAR at channels 15-17.

Mount the moving head so its programmed pan range points only at the upper walls or backdrop. The current program uses pan values `88-168` and tilt values `188-212`. Check the complete path with the room empty before admitting guests.

## 3. Connect the DMX chain

1. Connect the USB-DMX cable to the DMX input of the first fixture.
2. Connect that fixture's DMX output to the next fixture's input.
3. Continue until every fixture is in one chain.
4. Fit a DMX terminator to the output of the final fixture.
5. Power on the fixtures.

The physical order does not have to match the address order. Do not split the signal with an audio XLR splitter.

## 4. Install the controller

1. Close Digital Center and QLC+.
2. Run `KaraokeLightingController-<version>-win-x64-setup.exe` as the Windows user who operates Digital Center.
3. Keep the default installation folder unless the workstation has a specific requirement.
4. Finish the installer.

The installer places the application here:

```text
%LOCALAPPDATA%\Programs\Karaoke Lighting Controller
```

It creates the user configuration here:

```text
%LOCALAPPDATA%\KaraokeLighting\Controller\lighting-settings.json
```

An upgrade preserves this configuration. Uninstalling the application does not delete it or the show library.

## 5. Configure media, shows, and DMX output

Open `lighting-settings.json` in Notepad. A direct-output configuration looks like this:

```json
{
  "schemaVersion": 1,
  "sourceRoots": [
    {
      "mode": "music",
      "path": "C:\\KaraokeLightingExample\\Music"
    },
    {
      "mode": "karaoke",
      "path": "C:\\KaraokeLightingExample\\Karaoke"
    }
  ],
  "showRoot": "C:\\KaraokeLightingExample\\Shows",
  "output": {
    "mode": "ftdi",
    "ftdiSerialNumber": "YOUR_FTDI_SERIAL",
    "artNetHost": "127.0.0.1",
    "artNetUniverse": 0
  },
  "backgroundSpot": {
    "pan": 40,
    "tilt": 255,
    "movementSpeed": 80,
    "timeoutSeconds": 600
  },
  "safety": {
    "staleStateTimeoutMilliseconds": 2000,
    "photoboothTimeoutSeconds": 60,
    "blackoutShutdownMinutes": 20
  }
}
```

Change these values for the new workstation:

- Add every music and karaoke library root to `sourceRoots`.
- Set `showRoot` to the folder that contains the prepared-show tree.
- Set `ftdiSerialNumber` to the serial number of the Open DMX cable.
- Set `output.mode` to `ftdi` for direct USB-DMX output. For Art-Net, enter the address that QLC+ listens on.
- Keep the tested `backgroundSpot` values unless the moving head is mounted differently. Test a changed position at low intensity in QLC+ before saving it.
- Leave `blackoutShutdownMinutes` at `20`, or set the required idle period between 1 and 1440 minutes.
- Leave `schemaVersion` at `1`.

Windows paths in JSON use doubled backslashes. Save the file as plain UTF-8 text. The controller reads it when the resident process starts, so run `shutdown` before testing a configuration change.

## 6. Test direct output

Open PowerShell and set a short name for the installed executable:

```powershell
$controller = "$env:LOCALAPPDATA\Programs\Karaoke Lighting Controller\KaraokeLightingController.exe"
```

Start a steady white test:

```powershell
& $controller photobooth
```

Both RGB PARs, the HYUDJ centre PAR, and the moving head should show steady white. The moving head should stop at its safe centre position. The HYUDJ must remain steady with no strobe, automatic program, or sound response.

Test the front spot:

```powershell
& $controller spot
```

Only the moving head should light. It should point to the calibrated front and down position with steady open white. The default timer sends blackout after 10 minutes.

Send blackout:

```powershell
& $controller blackout
```

Stop the resident controller and release the USB cable:

```powershell
& $controller shutdown
```

If any fixture behaves incorrectly, stop here. Check its start address, channel mode, and supplied channel table before proceeding.

## 7. Configure Digital Center

In Digital Center 6.0.28 or later, open Administration, then Automation. For playback Start, Pause, Resume, and Stop, choose:

```text
C:\Users\<Windows-user>\AppData\Local\Programs\Karaoke Lighting Controller\KaraokeLightingController.exe
```

Enter these parameters for the four events:

```text
Start:  "start" "{center}" "{artist}" "{title}" "{path}" "{coverurl}" "{position}" "{duration}"
Pause:  "pause" "{position}" "{duration}"
Resume: "resume" "{center}" "{artist}" "{title}" "{path}" "{coverurl}" "{position}" "{duration}"
Stop:   "stop"
```

Replace `<Windows-user>` with the Windows account that runs Digital Center. Use Digital Center's value buttons to insert the placeholders and retain its quotation marks.

Digital Center should supply `music` or `karaoke` as `{center}`. `movie`, `video`, missing metadata, and unknown values produce blackout. Digital Center is expected to send the stop command between tracks.

Configure the two photo booth events with the same controller program:

```text
Command when a photo countdown starts: "photobooth"
Command when a photo has been taken:     "blackout"
```

No placeholders are required for the production photo commands. Digital Center sends one start and one stop for each still picture. In the tested three-shot `strip` layout, `{index}` advanced through `1`, `2`, and `3`, while `{total}` remained `3`. The first countdown was 5 seconds and the next two were 2 seconds. Motion mode sends one pair for the whole motion capture.

## 8. Run the first playback test

1. Start Digital Center.
2. Play a music track.
3. Confirm that no controller window appears.
4. Confirm that both side PARs respond and the moving head stays within its safe wall area.
5. Stop the track and confirm immediate blackout.
6. Start a prepared track such as ABBA's `Chiquitita`.
7. Pause and confirm that the prepared show and moving head hold immediately.
8. Resume playback and confirm that the show continues from the reported playback position.
9. Seek while paused, resume, and confirm that the show realigns to the new position.
10. Press Previous and Next and confirm that each new track starts its own show from the beginning.
11. Run one three-shot photobooth session. Confirm that the lights turn white before the first picture, remain steady through the quick handovers, and blackout after the third picture.
12. Run the shutdown command when testing is finished.

The controller writes its current state to:

```text
%LOCALAPPDATA%\KaraokeLighting\Controller\status.json
```

Daily logs are written in the same folder with names such as `controller-20260903.log`.

## 9. Copy prepared shows to another workstation

Copy the complete folder beneath the old `showRoot` to the new `showRoot`. Keep its relative folders and filenames unchanged.

For example:

```text
Music:    C:\KaraokeLightingExample\Music\ABBA\ABBA - ABBA - Chiquitita.flac
Karaoke:  C:\KaraokeLightingExample\Karaoke\ABBA\ABBA - ABBA - Chiquitita.instrumental.mp3
Show:     C:\KaraokeLightingExample\Shows\ABBA\ABBA - Chiquitita.klshow.json
Cues:     C:\KaraokeLightingExample\Shows\ABBA\ABBA - Chiquitita.klcues.json
```

Music and karaoke copies share one show when their recordings have compatible durations. When the karaoke recording is a different edit, place its show beneath the `Karaoke` override folder:

```text
C:\KaraokeLightingExample\Shows\Karaoke\ABBA\ABBA - Chiquitita.klshow.json
```

Karaoke checks that location first and falls back to the shared show. Music ignores the override and continues using the shared show.

Use ASCII hyphens and apostrophes when naming new media and show files. The controller also normalizes Unicode punctuation received from older tags. If you rename files already indexed by Digital Center, rescan the affected music and karaoke folders so its stored paths match the disk.

## 10. Optional Art-Net and QLC+ fallback

Direct FTDI is the normal configuration. To route output through QLC+ instead:

1. Run the controller `shutdown` command so it releases the FTDI cable.
2. Change `output.mode` to `artNet` in `lighting-settings.json`.
3. Set `artNetHost` to the computer's lighting-network address.
4. Configure QLC+ Universe 1 with Art-Net input and the Open DMX cable as output.
5. Enable `Passthrough` for Universe 1.
6. Return every QLC+ Simple Desk fader to zero.
7. Start QLC+ before Digital Center.

## Setup checklist

- [ ] FTDI D2XX driver installed
- [ ] Open DMX cable detected by Windows
- [ ] QLC+ closed for direct output
- [ ] Fixture modes and addresses checked
- [ ] DMX chain terminated
- [ ] Moving-head path checked in the room
- [ ] Source roots and show root updated
- [ ] FTDI serial number updated
- [ ] Digital Center start, pause, resume, and stop commands entered
- [ ] Digital Center photo countdown and photo taken commands entered
- [ ] Music, karaoke, pause, resume, stop, blackout, and shutdown tested
- [ ] Three-shot photobooth session stays lit between shots and blackouts after the final picture
- [ ] Configuration and show library backed up
