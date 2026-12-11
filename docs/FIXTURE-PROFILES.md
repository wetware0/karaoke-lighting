# Fixture profiles and DMX addresses

## Rig address plan

| Absolute DMX channels | Start address | Fixture | Mode |
| --- | --- | --- | --- |
| 1-11 | `d001` | U`King ZQ02001 moving head | 11 channel, verified |
| 12-14 | `d012` | PAIFIEVD RGB PAR, left | 3 channel RGB |
| 15-17 | `d015` | PAIFIEVD RGB PAR, right | 3 channel RGB |
| 18-25 | `d018` | HYUDJ HYU-7x12-1 RGBW PAR | 8 channel |
| 26 onward | `d026` or higher | Future fixture | Unassigned |

Physical order in the DMX chain does not have to match address order. Use one daisy chain and put a DMX terminator on the final fixture.

## PAIFIEVD RGB PAR, 3-channel mode

| Offset | Function |
| --- | --- |
| 1 | Red |
| 2 | Green |
| 3 | Blue |

These channels were verified on both PARs at their final addresses. Channel 12 produced red on the left unit, and channel 15 produced red on the right unit.

## U`King ZQ02001, 11-channel mode

Leave its DMX start address at `A001` or `d001`. Reserve 11 channels even if the fixture is currently in 9-channel mode. This keeps the other fixtures clear without requiring an address change on the U`King.

| Offset | Absolute channel | Function | Safe initial value |
| --- | --- | --- | --- |
| 1 | 1 | Pan coarse | 128, safe base position |
| 2 | 2 | Pan fine | 0 |
| 3 | 3 | Tilt coarse | 200, safe base position |
| 4 | 4 | Tilt fine | 0 |
| 5 | 5 | Colour wheel | 0, open white |
| 6 | 6 | Gobo wheel | 0, open |
| 7 | 7 | Strobe | 0, disabled |
| 8 | 8 | Master dimmer | 0, lamp off |
| 9 | 9 | Pan/tilt speed | 45-150 during programmed movement; 255 for blackout |
| 10 | 10 | Auto/sound modes | 0, direct control and blackout |
| 11 | 11 | Reset | 0, disabled |

The unit was verified in `CH11` mode on 2 September 2026. The supplied ZQ02001 manual confirms this channel map. Channel 7 at 255 gives a steady open shutter, channel 8 controls the master dimmer, and channel 9 runs from fastest at 0 to slowest at 255. Setting channel 8 to zero produces a complete blackout. The app controls pan, tilt, colour, gobo, dimmer, and movement speed directly. It keeps channel 10 at zero. An authored disco cue uses the hardware strobe at channel 7 value `249` with channel 8 at `255`.

Verified installation positions, all using tilt 200, are:

| Name | Pan | Aim point |
| --- | --- | --- |
| `top-left` | 90 | Top of left wall |
| `top-rear-centre` | 128 | Top-centre of rear wall |
| `top-right` | 166 | Top of right wall |

The front spot position was calibrated separately at pan `40`, tilt `255`. Spot mode uses colour-wheel value `5`, open gobo, steady shutter, full dimmer, and movement-speed value `80`. It keeps all other fixtures off and applies a 10-minute safety blackout by default.

The authored `disco` effect reuses that front position. It moves with the lamp dark, then sets channel 7 to `249` and channel 8 to `255` for the cue's duration. The HYUDJ singer light blacks out while the strobe runs. Its hardware strobe channel remains zero.

These positions anchor the first programmed movement envelope. The controller limits pan to `88-168` and tilt to `188-212`. Pan closely follows the three room-tested points. Only tilt `200` has been verified physically, so watch the first 90-second preview and tighten the tilt range if either edge leaves the intended upper-wall area.

The manual defines these clean single-colour centres:

| Channel 5 value | Manual colour |
| --- | --- |
| 5 | Open white |
| 15 | Red |
| 25 | Green |
| 35 | Blue |
| 45 | Yellow |
| 55 | Orange |
| 65 | Light blue |
| 75 | Pink |

The split-colour ranges begin at 80. Value `90` is the centre of the orange and light-blue split defined by the manual, matching the room observation. Values 140-255 rotate the colour wheel automatically from slow to fast.

Channel 10 uses these program ranges in 11-channel mode:

| Value | Program |
| --- | --- |
| 0-59 | Direct control from the other channels |
| 60-84 | Auto Run mode 3 |
| 85-109 | Auto Run mode 2 |
| 110-134 | Auto Run mode 1 |
| 135-159 | Auto Run mode 0 |
| 160-184 | Sound Activated mode 3 |
| 185-209 | Sound Activated mode 2 |
| 210-233 | Sound Activated mode 1 |
| 234-255 | Sound Activated mode 0 |

Room testing found value `68` quick and values `153` and `167` much slower. The manual classifies `153` as Auto Run mode 0 and `167` as Sound Activated mode 3. These observations informed the programmed director's slow and fast profiles, but production keeps channel 10 at zero. The PC controls timing and the PARs retain their intentional audio accents.

If the display reports `CH9`, use this map instead:

| Offset and absolute channel | Function | Safe initial value |
| --- | --- | --- |
| 1 | Pan | Calibrate on arrival |
| 2 | Tilt | Calibrate on arrival |
| 3 | Colour wheel | 0, open white |
| 4 | Gobo wheel | 0, open |
| 5 | Strobe | 0, disabled |
| 6 | Master dimmer | 0, lamp off |
| 7 | Pan/tilt speed | 255, slowest |
| 8 | Auto/sound modes | 0, disabled |
| 9 | Reset | 0, disabled |

Channels 10 and 11 remain unused in `CH9`. Keeping them reserved allows the PAR addresses to stay unchanged whichever U`King mode is active.

## First-arrival test

1. Test the moving head by itself before adding the PARs to the chain.
2. Confirm its label or supplied manual says model `ZQ02001` and offers `CH9`/`CH11`.
3. Leave the address at `d001` and check whether `CHnd` reports `CH9` or `CH11`.
4. If it reports `CH11`, keep absolute channels 7, 8, 10, and 11 at zero while checking pan, tilt, colour, and gobo one at a time.
5. In `CH11`, raise the master dimmer on channel 8 only after the head is aimed at a safe wall or backdrop.
6. Record safe named positions such as `backdrop-left`, `backdrop-centre`, `backdrop-right`, and `floor-centre`.
7. In `CH11`, verify blackout by setting channel 8 to zero without issuing reset or an auto/sound command.

Recheck the channel mode after a factory reset. The controller assumes `CH11`; switching the fixture to `CH9` changes every function after tilt.

## HYUDJ HYU-7x12-1, 8-channel mode

Set the fixture to `d018`. Its supplied manual and the physical direct-colour test establish this map:

| Offset | Absolute channel | Function | Controller use |
| --- | --- | --- | --- |
| 1 | 18 | Master dimmer | 0 for blackout, 255 for music and photobooth, 180 for karaoke spot |
| 2 | 19 | Red | Music mood colour |
| 3 | 20 | Green | Music mood colour |
| 4 | 21 | Blue | Music mood colour |
| 5 | 22 | White | Karaoke spot and photobooth |
| 6 | 23 | Strobe, slow to fast | Always 0 |
| 7 | 24 | Program selector | Always 0, direct DMX |
| 8 | 25 | Program or voice speed | Always 0 |

The program selector ranges in the supplied manual are:

| Channel 24 value | Function |
| --- | --- |
| 0-50 | Open direct DMX control |
| 51-100 | Programmed colours |
| 101-150 | Colour jump |
| 151-200 | Gradual colour change |
| 201-250 | Pulse colour change |
| 251-255 | Voice control |

Production keeps channel 24 at zero. This leaves RGBW, master dimmer, and blackout under PC control and prevents the fixture's internal colour, pulse, or voice programs from taking over.

In karaoke mode, the centre fixture holds neutral white at a restrained master level of 180. In music mode, it blends the current left and right colours into a centre mood wash. Photobooth uses full white at master 255. Blackout sets all eight channels to zero.
