# Prepared karaoke light shows

Prepared shows will use versioned JSON files with the extension `.klshow.json`. MIDI can be imported or exported later for editing cue timing in a DAW, but it will not be the stored master.

## Why JSON instead of MIDI

A Standard MIDI File is good at storing timed notes, controller changes, tempo, and markers. It does not define what a note or controller means to a lighting fixture. Ordinary MIDI 1.0 controller values are also limited to 0 through 127, while DMX uses 0 through 255.

Our show file needs to retain information that MIDI does not model cleanly:

- the audio-file identity and duration
- the extracted cover palette
- beat, downbeat, energy, and section analysis
- the DMX fixture profile and start address
- RGB values, fades, pulses, and effect parameters
- the generator version, so an old show can be reproduced or upgraded

MIDI remains useful as an optional editing format. A future importer can map notes to colour presets and controller lanes to brightness or RGB.

## Implemented version 1

Both `.klshow.json` and `.klcues.json` carry an integer `schemaVersion`. The current version is `1` for both files. The controller and Studio accept version 1, including files that omit optional section and event arrays. They reject missing required track or analysis data, invalid sample intervals, negative durations, and any unknown schema version. A newer application must upgrade an older format explicitly. It must never reinterpret an unknown version or overwrite the hand-authored cue file during analysis regeneration.

```json
{
  "schemaVersion": 1,
  "generatorVersion": "0.2.0",
  "performanceMode": "karaoke",
  "track": {
    "artist": "ABBA",
    "title": "Chiquitita",
    "audioFile": "ABBA - ABBA - Chiquitita.flac",
    "audioSha256": "...",
    "durationMs": 324450
  },
  "palette": [
    { "red": 255, "green": 125, "blue": 24 },
    { "red": 24, "green": 91, "blue": 213 }
  ],
  "analysis": {
    "sampleIntervalMs": 50,
    "energy": [0.0, 0.03, 0.08, 0.12],
    "beatsMs": [1850, 3400, 4950],
    "downbeatsMs": [1850]
  }
}
```

The energy array is sampled every 50 milliseconds. It stores normalized analysis values, not DMX frames. Playback converts those values into fixture brightness at the normal 33 millisecond output rate. Beat times produce brief alternating side pulses, and the palette swaps sides every 16 seconds.

Hand-authored cues live beside the generated show with the same friendly base name and the extension `.klcues.json`. Keeping them separate means the show builder can regenerate audio analysis without deleting timing decisions. A section has start and end times, a name, two colours, an intensity multiplier, a palette swap interval, and an optional `liveAccentScale`. The scale controls how strongly captured kicks and transients modify that section: `0` disables live accents, `1` is normal, and values up to `2` exaggerate them. Timed events have an exact time, colour, attack, decay, and strength. Authored `strobeBursts` may target `background` or `disco`. The active section, event, or started strobe name is written to the controller's `status.json` file.

```json
{
  "schemaVersion": 1,
  "sections": [
    {
      "startMs": 24000,
      "endMs": 64000,
      "name": "guitar entrance",
      "primary": { "red": 245, "green": 16, "blue": 150 },
      "secondary": { "red": 35, "green": 80, "blue": 255 },
      "intensity": 1.15,
      "swapIntervalMs": 3200,
      "liveAccentScale": 1.0
    }
  ],
  "events": [
    {
      "atMs": 348050,
      "name": "final gong",
      "color": { "red": 255, "green": 188, "blue": 62 },
      "attackMs": 180,
      "decayMs": 4400,
      "strength": 1.0
    }
  ],
  "strobeBursts": [
    {
      "startMs": 74200,
      "durationMs": 5000,
      "name": "chorus entrance strobe",
      "intensity": 255,
      "fixture": "disco",
      "strobeValue": 249
    }
  ]
}
```

Strobe playback has hard limits. A cue may last no more than ten seconds and playback accepts only one burst every ten seconds. It ignores unsupported fixture names. `background` strobes the moving head at its current position without changing the other lights. `disco` moves the head to the configured front position while dark. When the cue starts, it sets hardware-strobe channel 7 and dimmer channel 8 to the authored values, blacks out the singer light, and reduces both side PARs to five percent. The other lights resume their current show state when the cue ends. Automatic and sound programs remain disabled. Live fallback cannot create a strobe.

`performanceMode` remains in version 1 for backward compatibility, but playback treats a show as mode-neutral. The runtime command applies karaoke's lower side-light brightness ceiling or music's centre-mood behaviour. The moving head uses only verified upper-wall positions and colour-wheel slots. In karaoke, authored background flashes do not alter the steady singer light.

## Fixture layout

The show targets logical fixture IDs and groups rather than raw channel numbers. The four-light layout has two PAIFIEVD RGB side washes, a HYUDJ RGBW singer spot, and a U`King ZQ02001 moving accent aimed away from the performer and audience.

The moving head uses `d001` in its verified 11-channel mode. The left PAR uses `d012`, the right PAR uses `d015`, and the RGBW spot uses `d018` in 8-channel mode. Another fixture must start at `d026` or higher unless the address plan changes.

Independent addresses allow left-to-right chases, alternating colours, mirrored pulses, and coordinated centre effects. In karaoke mode, the spot remains steadier than the side lights so the singer stays visible. Fixtures set to the same address can only mirror one another.

## Preparation and playback

Preparation decodes the audio once, extracts its tagged cover, calculates a stable audio fingerprint, analyses beats and energy, generates cues, and saves the result in a show library outside the media folders. The configured source root is removed from the source path, its relative folder is preserved under the show root, and the filename is `artist - title.klshow.json`. The filename resolver converts Unicode dashes, curly quotes, and prime marks to ASCII hyphens and apostrophes. Since Windows forbids straight double quotes in filenames, curly double quotes become apostrophes. A strong cover colour selects the nearest clean colour family. If artwork is pale or missing, the artist and title select a stable family from a broad rotation, so rebuilding a track produces the same palette without making the whole catalogue look alike.

At performance time, `karaoke` and `music` resolve the supplied source through the configured source-root array and load that friendly show path without repeating the analysis. Karaoke first checks `Karaoke\<relative folder>\artist - title.klshow.json` beneath the show root. If no mode-specific override exists, it uses the shared show. Music always uses the shared show. Stored fingerprints and duration validate compatible original, lyric, and instrumental copies; they do not determine the filename. If no compatible prepared show exists, the app uses generated and live lighting without performing heavy analysis as the song starts.

The resident controller receives short Digital Center commands without opening a window. It can write DMX directly through the FTDI cable, while Art-Net through QLC+ remains an optional configured fallback.
