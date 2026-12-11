# Audio and colour design

## Fixture roles

The four fixture roles are:

- `left`: coloured wash and the left half of spatial effects
- `right`: coloured wash and the right half of spatial effects
- `spot`: the HYUDJ RGBW PAR, used as a singer spot for karaoke and a centre wash for music
- `accent`: the U`King moving head, aimed at the backdrop, walls, or floor for movement and gobo effects

The RGBW spot has a real white channel and should render the singer better than an RGB fixture mixing three colours to approximate white. It should change slowly during karaoke. The side PARs can carry most beat pulses and colour changes.

In music mode, the spot becomes a centre mood wash and can join colour and brightness effects. It remains fixed in place.

The app programs the moving head directly. Pan follows a continuous sine sweep and tilt follows a second phase, which makes a shallow figure eight instead of hopping between fixed positions. Three motion profiles change the pace without changing the safe envelope. Drift is for intros, verses, ballads, and fades. Flow is the normal music profile. Energy is for solos, drum features, opera, and hard-rock sections. Prepared loudness makes a small continuous speed adjustment within each profile.

Colour and gobo changes only happen at section boundaries or every 30 seconds when a prepared show has no named sections. The app uses the centre of each manual-defined wheel slot and closes the dimmer for 600 milliseconds while either wheel moves. Channel 10 stays at zero, so the fixture's own auto and sound programs cannot fight the programmed pan, tilt, colour, or gobo values.

## Hook modes

`karaoke artist title file` keeps the RGBW spot in singer-light mode. `music artist title file-or-URL` makes it the centre mood wash, so effects can move left, centre, and right. The moving head remains an accent in both modes. `movie`, `video`, and every unsupported first argument produce blackout.

The first argument is authoritative. An unknown first argument always produces blackout, even when artist, title, and source values follow it. Missing metadata for a recognized mode also produces blackout.

## Audio source

The supplied audio file is the best source for prepared shows. It is clean, repeatable, and available before playback, so analysis does not need a microphone or a physical cable from audio out to line in.

Offline analysis should calculate:

- short-window loudness and a smoothed energy curve
- bass, midrange, and treble energy
- transients, beats, and downbeats
- quiet passages and section boundaries
- optional left and right channel energy

The offline analyser decodes local files with FFmpeg and stores a 50 millisecond normalized energy curve, beat times, and downbeats. Playback uses that data for the verified left and right PARs.

During playback, Windows WASAPI loopback captures the signal sent to the default output device. A 20 millisecond detector follows overall level, low-frequency energy, and high-frequency transients. Bass onsets pulse alternating side PARs for 190 milliseconds. Sharp transients mix a brief white accent into both PARs and decay over 420 milliseconds. The detector adapts its threshold to the recent audio level, which helps it work across quiet and loud recordings.

Digital Center is the only production audio player. The lighting app must remain a passive listener and must not start, stop, seek, amplify, or otherwise output media. Development tests may use a separate player to create a loopback signal, but that player is not part of the published lighting workflow.

WASAPI loopback includes every sound routed to that output. Windows notifications or audio from another application can therefore trigger an accent during a song. Offline analysis remains the clean source for the broad show. Live audio supplies precise short events and remains useful after a small playback timing error.

## Mapping audio to light

Use audio features at different time scales:

| Audio feature | Lighting response |
| --- | --- |
| Smoothed loudness | Overall side-light brightness |
| Live bass onset or prepared downbeat | Short alternating red-orange side-light pulse |
| Sharp live transient | Brief white snare or cymbal accent |
| Section boundary | Larger colour or pattern change |
| Quiet passage | Slow fade and reduced movement |
| Chorus or high-energy section | Brighter sides and stronger spatial effects |
| Prepared section type | Drift, flow, or energy movement profile |
| Prepared loudness | Small moving-head speed change and restrained brightness change |

Short audio events should have stable meanings across songs. A kick moves one side toward hot red-orange. A snare or cymbal transient adds pale light. Prepared guitar features can switch the base palette to magenta and electric blue. These accents make the response easier to read than treating every event as another brightness change.

Do not change colour on every beat. It becomes tiring and makes slow songs look frantic. Colours should usually hold for a phrase or section while brightness and pulses follow shorter musical events.

The left and right lights can alternate on selected beats, chase across a fill, or mirror each other. Stereo channel differences can add a small directional bias, but should not control the layout completely because many mixes keep vocals and bass near the centre.

## Album-art confidence

Album artwork is an input, not a rule. Before using its colours, calculate a confidence score from saturation, colour variance, and the proportion of useful pixels. Ignore nearly white, nearly black, grey, or weakly coloured covers.

Palette selection should follow this order:

1. Use strong colours from the cover when confidence is high.
2. Mix one usable cover accent with a curated complementary colour when confidence is moderate.
3. Ignore the cover and choose a curated palette when confidence is low.

The fallback palette should be selected deterministically from the artist, title, and broad audio character. A prepared show for the same recording will therefore keep the same visual identity.

For ABBA's `Chiquitita`, the pale album art should not produce a mostly white show. A better starting treatment is a warm amber spot with deep blue side washes. Choruses can introduce magenta or brighter gold, while the side lights alternate on selected strong beats.

## Safety and restraint

Never generate strobe from live audio. Add it only to an authored cue for a track where the musical moment warrants it, such as a disco passage or a short thunder accent. A cue may last up to ten seconds and must remain separated from the next cue by the playback cooldown. Blackout must always override every generated or live effect.

Blackout for the moving head means lamp intensity zero, auto/sound mode disabled, and reset disabled. It should not repeatedly drive pan and tilt to zero. Blackout for the RGBW PAR means master intensity and all colour channels are zero. Calibrate allowed moving-head positions after installing the fixture, and keep every programmed beam path away from eyes, cameras, reflective surfaces, and places where people can stand unexpectedly.
