# Karaoke lighting project plan

Last updated: 29 September 2026

This is the delivery checklist for the lighting controller and Lighting Studio. Check an item only after its acceptance test passes. A phase is complete when every task and its acceptance gate are checked.

Delivery order: finish and verify the complete Lighting Controller workstream A1 through A6 before resuming Lighting Studio work.

## Status

- [x] Completed
- [ ] Pending

## Confirmed design

- [x] Digital Center starts a show with `center`, `artist`, `title`, `path`, and `coverurl`.
- [x] Digital Center explicitly sends `blackout` between tracks.
- [x] `music` and `karaoke` start track lighting.
- [x] `photobooth`, with or without more arguments, sets every configured light to steady 100% white.
- [x] In `photobooth` mode, movement, gobos, colour effects, and strobing stay off.
- [x] The photobooth scene remains active until another command replaces it or its safety timer expires.
- [x] The photobooth safety timer defaults to 60 seconds and is configurable.
- [x] A new `photobooth` command restarts the safety timer.
- [x] Digital Center sends one photo countdown start and one photo taken event for each still picture.
- [x] A three-shot `strip` session reports indexes 1 through 3, a total of 3, and countdowns of 5, 2, and 2 seconds.
- [ ] Replace the photo hook probe with `photobooth` for countdown start and `blackout` after each captured picture.
- [x] Treat Motion mode as one start and stop pair for the whole motion capture, as documented by Digital Center.
- [x] `spot` lights only the background moving head at the calibrated front position with steady full white.
- [x] The spot position and 10-minute safety timeout are configurable.
- [x] The spot movement speed is configurable and defaults to the tested brisk value of 80.
- [x] `movie`, `video`, and every other first argument produce blackout, regardless of supplied metadata.
- [x] The production controller never plays audio. Digital Center owns playback.
- [x] Allow sparse authored background strobe cues in prepared shows while prohibiting live-generated strobe.
- [x] Limit authored hardware-strobe sections to ten seconds and enforce a ten-second cooldown.
- [x] The first playback command starts a headless controller which remains resident after blackout.
- [x] Production shows no controller or QLC+ windows.
- [x] Direct FTDI output is the normal DMX transport.
- [x] Art-Net through QLC+ remains a selectable fallback.
- [x] A two-second stale-state watchdog sends blackout.
- [x] Source folders are an array in JSON and may move to another workstation.
- [x] Compatible music and karaoke copies share one mode-neutral show.
- [x] Different karaoke edits use a mode-specific override beneath the show root without replacing the music show.
- [x] Local media paths remain primary; valid Digital Center shared-track metadata is a fallback when `{path}` is empty.
- [x] Generated analysis stays in `.klshow.json`; hand edits stay in `.klcues.json`.
- [x] One Lighting Studio combines building, viewing, editing, virtual preview, and physical preview.
- [x] The first virtual stage is 2D.
- [x] Physical preview is off by default.
- [x] Digital Center playback cancels Studio preview and takes control immediately.
- [x] The controller and Studio will have separate Windows installers so either application can be installed on another workstation.

## Delivered groundwork

- [x] Verify the Digital Center hook placeholders.
- [x] Build a hook probe and capture a real karaoke invocation.
- [x] Confirm karaoke passes `Chiquitita.instrumental.mp3`.
- [x] Confirm the music FLAC, karaoke FLAC, and instrumental MP3 have matching duration.
- [x] Verify the current USB-DMX cable is an FTDI FT232R Open DMX device.
- [x] Configure direct output with the cable's FTDI serial number.
- [x] Verify the FTDI D2XX driver is installed.
- [x] Establish the current Art-Net to QLC+ to USB-DMX path.
- [x] Verify moving-head, left PAR, and right PAR DMX addresses.
- [x] Read the moving-head manual and record clean colour, gobo, auto, and sound ranges.
- [x] Build prepared audio analysis, cue overlays, live WASAPI accents, and several test shows.
- [x] Add momentary blackout for "Stop right there" in Paradise by the Dashboard Light.
- [x] Keep the unverified centre RGBW fixture dark until the real fixture arrives.

## Workstream A: Lighting Controller

This workstream covers the production application invoked by Digital Center. It can be delivered and tracked without waiting for the visualizer/editor.

### Controller A1: core configuration and separation

- [x] Replace the current small settings record with a versioned configuration schema.
- [x] Add the source-root array with a `mode` and `path` for each entry.
- [x] Add the show root.
- [x] Add output mode values `ftdi` and `artNet`.
- [x] Add FTDI serial, watchdog interval, photobooth safety timeout, Art-Net host, and Art-Net universe settings.
- [x] Validate configuration at startup without opening a message box in headless mode.
- [x] Extract show generation, playback, fixture mapping, and output contracts from the WinForms application.
- [x] Keep all fixture values generated by one shared core used by production and Studio.
- [x] Add configuration and core regression tests.

Acceptance gate:

- [x] A test configuration can switch transports and source roots without recompilation.
- [x] Invalid headless configuration writes a useful log entry and leaves the lights black.
- [x] Existing prepared-show and blackout tests still pass.

### Controller A2: direct FTDI DMX output

- [x] Define a common DMX transport interface.
- [x] Move the existing Art-Net sender behind that interface.
- [x] Implement native FTDI D2XX discovery by serial number, not COM port.
- [x] Open and configure the FT232R for Open DMX output.
- [x] Generate DMX break, mark-after-break, start code, and channel data with valid timing.
- [x] Run DMX transmission on a dedicated worker thread.
- [x] Publish the newest 512-channel frame at a stable rate between 30 and 40 frames per second.
- [x] Keep analysis, artwork, logging, and Studio traffic off the DMX timing thread.
- [x] Add the two-second stale-state blackout watchdog.
- [x] Send several blackout frames during normal shutdown.
- [x] Detect when QLC+ or another program already owns the cable and log the conflict.
- [x] Add transport diagnostics for cable discovery, frame rate, write failures, and watchdog trips.

Acceptance gate:

- [x] Direct FTDI controls one PAR without QLC+ running.
- [ ] Direct FTDI controls the complete connected rig without flicker during CPU and disk load.
- [ ] Disconnecting or stalling the show engine produces blackout within two seconds.
- [x] Selecting `artNet` restores the existing QLC+ route without code changes.

### Controller A3: headless production controller

- [x] Make `music`, `karaoke`, `photobooth`, `spot`, and `blackout` run without creating a visible window.
- [x] Preserve single-instance command forwarding for later Digital Center invocations.
- [x] Start the resident controller on the first playback command.
- [x] Keep the process resident after Digital Center sends blackout.
- [x] Provide a `shutdown` command which blackouts the rig, releases the DMX transport, and exits.
- [x] Shut down the resident controller after 20 configurable minutes spent continuously in blackout.
- [x] Make a new playback command replace any active show cleanly.
- [x] Reject missing artist, title, or source for `music` and `karaoke` with immediate blackout.
- [x] Accept `photobooth` without artist, title, or source arguments and ignore any arguments after the mode.
- [x] In `photobooth` mode, set RGB and RGBW fixtures to neutral white at full intensity and set the moving head to open white at full intensity.
- [x] In `photobooth` mode, stop movement and disable gobos, colour-wheel effects, and strobing.
- [x] Hold the photobooth scene until another command replaces it or the configured safety timeout expires.
- [x] Default the photobooth safety timeout to 60 seconds.
- [x] Restart the safety timeout whenever a new `photobooth` command arrives.
- [x] Send blackout when the photobooth safety timeout expires.
- [x] Accept `spot` without metadata, keep all other fixtures off, and disable moving-head effects.
- [x] Restart the spot safety timer on another `spot` command and blackout when it expires.
- [x] Send immediate blackout for `movie`, `video`, and every other first argument.
- [x] Accept a valid Digital Center shared music or karaoke track when `{path}` is empty, without exposing its access token.
- [x] Keep production audio passive and retain WASAPI loopback for live accents.
- [x] Use the moving head's hardware strobe for authored disco sections while keeping automatic and sound modes disabled.
- [x] Refine disco cues into a front-facing two-light hit with dimmed side washes and steady karaoke illumination between hits.
- [x] Freeze a prepared show when live output remains silent while its saved analysis expects sound.
- [x] Hold the prepared scene and moving-head clock during an inferred pause, then resume when audio returns.
- [x] Let intentional quiet passages continue when the saved analysis also reports silence.
- [x] Accept explicit Digital Center Start, Pause, Resume, and Stop hooks with millisecond position and duration.
- [x] Treat Previous and Next as new Start events and realign a paused seek on Resume.
- [ ] Realign a seek performed during active playback if Digital Center adds an event for it.
- [x] Replace production message boxes with rolling file logs.
- [x] Record current track, selected show, output transport, cable status, watchdog state, and command history.
- [x] Provide an explicit diagnostic status command or status file.
- [x] Configure Digital Center's playback-start and playback-stop commands.
- [x] Remove the temporary hook probe from Digital Center after verification.

Acceptance gate:

- [x] Starting and stopping ten tracks produces no windows and a blackout between every track.
- [x] Rapid track changes never leave the old show active.
- [x] `photobooth` produces the same steady full-white scene both with no extra arguments and with extra arguments.
- [x] `blackout`, `music`, or `karaoke` replaces the active `photobooth` scene immediately.
- [x] With the default configuration, an uninterrupted photobooth scene blackouts after 60 seconds.
- [x] Changing the configured photobooth timeout changes the blackout time without recompilation.
- [x] A three-shot Digital Center session sends three photo starts and three matching photo stops.
- [ ] Verify on the physical rig that the final photo stop blackouts the lights and the quick middle handovers do not flicker.
- [x] A second controller process never competes for the FTDI cable.
- [x] No production code opens or plays the supplied audio file.
- [x] A forwarded `shutdown` command blackouts the rig and terminates the resident process cleanly.
- [x] A new active command cancels the blackout idle-shutdown timer, and a repeated blackout restarts it.
- [x] Pausing and resuming Chiquitita holds and resumes the prepared show on the physical rig.
- [x] Start, Previous, Next, Resume, and paused seek realign a prepared show from Digital Center's position.
- [ ] Active seek realigns without a pause after Digital Center exposes an event for it.

### Controller A4: portable show library

- [x] Resolve a source file against the configured root array using the longest matching root.
- [x] Preserve its relative parent folder beneath the configured show root.
- [x] Create a safe filename from `artist - title`.
- [x] Normalize Unicode dashes, curly quotes, and prime marks to portable ASCII punctuation.
- [x] Make lookup case-insensitive on Windows.
- [x] Map original FLAC, karaoke FLAC, and `.instrumental.mp3` to the same show path.
- [x] Keep stored shows independent of `music` or `karaoke` mode.
- [x] Move mode-specific brightness and fixture roles into runtime playback.
- [x] Store source fingerprints and duration as validation information, not as the filename.
- [x] Allow several known source fingerprints for one show.
- [x] Use generated and live lighting without a prepared show when no source root matches.
- [x] Log unmatched roots and mismatched durations without interrupting playback.
- [x] Migrate the existing hash-named shows and cue files to friendly paths.
- [x] Detect migration collisions and move the conflicting source to a dated recycle folder.
- [x] Add path, duplicate-copy, move, collision, and unmatched-source tests.
- [x] Build prepared shows for the music library.
- [x] Prefer the `Karaoke` override folder for karaoke recordings that fail shared-show duration validation.
- [x] Normalize punctuation across the complete music, karaoke, show, cue, and karaoke-sidecar trees.
- [x] Merge normalized folders, preserve unique files, and move collisions to the configured recycle folder.
- [x] Resolve incompatible duplicate show targets by keeping the higher-quality or complete recording.
- [x] Verify every current source mapping has a prepared show and validate all show and cue JSON files.
- [ ] Build Jon Stevens shows when that artist folder is added to a configured source root.

Example result:

```text
C:\KaraokeLightingExample\Music\ABBA\ABBA - ABBA - Chiquitita.flac
C:\KaraokeLightingExample\Karaoke\ABBA\ABBA - ABBA - Chiquitita.instrumental.mp3
    -> C:\KaraokeLightingExample\Shows\ABBA\ABBA - Chiquitita.klshow.json
    -> C:\KaraokeLightingExample\Shows\ABBA\ABBA - Chiquitita.klcues.json

If the karaoke edit is incompatible:
    -> C:\KaraokeLightingExample\Shows\Karaoke\ABBA\ABBA - Chiquitita.klshow.json
```

Acceptance gate:

- [x] Music and karaoke Chiquitita load the same prepared show.
- [x] Moving the media and show roots requires only a JSON configuration change.
- [x] Rebuilding `.klshow.json` does not overwrite `.klcues.json`.
- [x] A wrong-duration recording does not silently use an incompatible show.
- [x] Karaoke prefers its override while music continues using the shared show.

### Controller A5: fixture completion and show refinement

- [x] Implement the HYUDJ profile from its supplied in-box manual.
- [x] Test the real HYUDJ RGBW fixture at `d018`.
- [x] Confirm its 8-channel address, dimmer, RGBW, strobe, program, and speed layout.
- [x] Replace the temporary PAR at `d018` with the verified centre fixture profile.
- [x] Use the centre fixture as a singer spot for karaoke and a mood wash for music.
- [ ] Test the programmed moving-head pan range `88-168` and tilt range `188-212` in the room.
- [ ] Tighten the moving-head envelope if either edge leaves the intended wall area.
- [ ] Identify useful gobo shapes and give them descriptive names.
- [ ] Decide the role and address of any fourth fixture.
- [x] Generate a ten-track ABBA pilot batch of portable music shows.
- [x] Generate a ten-track Queen pilot batch of portable music shows.
- [ ] Review the ABBA and Queen pilot batches on the physical rig and add durable palette or section overrides in `.klcues.json` where needed.
- [ ] Review the prepared ABBA, Dire Straits, Genesis, Queen, Meat Loaf, Teskey Brothers, and Chris Stapleton shows.

Acceptance gate:

- [x] Every installed fixture has a verified profile and blackout test.
- [x] Karaoke keeps a useful singer light while music uses the centre fixture as part of the show.
- [ ] No programmed moving-head path reaches faces, cameras, reflective surfaces, or unsafe areas.

### Controller A6: production delivery

- [x] Publish the headless controller as a self-contained Windows x64 application.
- [x] Build a controller installer which includes the .NET runtime, shared core, default configuration, and required support files.
- [x] Keep user configuration and show-library paths intact during an in-place upgrade.
- [x] Add a clean uninstall which does not delete the user's show library or hand-authored cues.
- [x] Include a versioned example configuration.
- [x] Include FTDI driver and cable-detection instructions.
- [x] Include Digital Center start and stop hook commands.
- [x] Include Art-Net and QLC+ fallback instructions.
- [x] Include a first-time user setup guide with the installer.
- [x] Include a day-to-day user manual with command, status, safety, and troubleshooting sections.
- [ ] Copy the friendly show tree to the new workstation.
- [ ] Update only source roots, show root, and output configuration after the move.
- [ ] Test first launch, first track, track changes, blackout, restart, and Windows shutdown.
- [ ] Back up configuration, `.klshow.json`, and `.klcues.json` files.

Acceptance gate:

- [ ] The new workstation runs an evening of music and karaoke without QLC+, visible helper windows, lost blackouts, or show-path edits.
- [ ] The controller installs and runs on a clean Windows x64 workstation without a separate .NET installation.
- [ ] Switching configuration to Art-Net restores the documented QLC+ fallback.

## Workstream B: Lighting Studio visualizer/editor

This workstream covers the optional desktop authoring application. It does not run during normal Digital Center playback and is not required to deliver the headless controller. Work on this stream is paused until Controller A1 through A6 are complete.

### Studio B1: shared formats and playback model

- [x] Document the `.klshow.json` generated-analysis schema.
- [x] Document the `.klcues.json` hand-edited cue schema.
- [x] Version both formats and define backward-compatibility rules.
- [x] Define a read-only fixture-state model for virtual preview.
- [x] Reuse the controller's show-path resolver and fixture-value generator through a shared library.
- [x] Add fixture-state consistency tests shared by controller and Studio.

Acceptance gate:

- [x] The controller and Studio load the same show and calculate identical fixture values at tested timestamps.
- [x] Studio can run without starting the controller, QLC+, or a DMX device.

### Studio B2: viewer and virtual stage

- [x] Create the `KaraokeLightingStudio` desktop application.
- [ ] Move the existing show-builder workflow into Studio.
- [ ] Browse and search tracks from all configured source roots.
- [ ] Show whether each track has analysis, manual cues, both files, or no prepared show.
- [ ] Generate or regenerate `.klshow.json` from a selected source.
- [ ] Open the shared show when the selected source is original or instrumental.
- [ ] Play authoring audio inside Studio with play, pause, seek, and volume controls.
- [ ] Draw the waveform and normalized energy curve.
- [x] Draw beat, downbeat, section, event, and blackout markers.
- [ ] Support zooming and precise timeline scrubbing.
- [x] Build a synchronized 2D stage view for left PAR, right PAR, centre spot, and moving head.
- [ ] Display colour, intensity, pan, tilt, gobo, shutter, and active movement profile.
- [x] Simulate blackout and wheel-settling intervals accurately.
- [x] Keep virtual preview available when no lighting hardware is connected.

Acceptance gate:

- [ ] Audio, timeline cursor, fixture values, and virtual stage remain synchronized while playing and seeking.
- [ ] Chiquitita can be opened from either source tree and resolves to one show.
- [x] Virtual preview requires neither QLC+ nor the FTDI cable.

### Studio B3: cue editor

- [ ] Create, select, resize, move, duplicate, and delete cue sections.
- [ ] Edit section name, colours, intensity, side-swap interval, and live-accent scale.
- [ ] Edit moving-head profile, colour slot, gobo, speed, pan range, and tilt range.
- [ ] Add timed events such as hits, fades, gong accents, and momentary blackouts.
- [ ] Add snapping to beats, downbeats, and nearby section boundaries.
- [ ] Add undo and redo.
- [ ] Validate overlaps, gaps, unsafe values, and events outside track duration.
- [ ] Save manual work only to `.klcues.json`.
- [ ] Preserve comments or editor metadata needed to explain hand-authored moments.
- [ ] Warn before discarding unsaved changes.
- [ ] Add deterministic save, reload, and backward-compatibility tests.

Acceptance gate:

- [ ] Recreate and save the Paradise "Stop right there" blackout using Studio alone.
- [ ] Regenerate the underlying analysis and confirm the hand-edited blackout remains intact.
- [ ] Saved cues produce the same virtual result after closing and reopening Studio.

### Studio B4: optional physical preview

- [ ] Keep physical preview disabled whenever Studio opens.
- [ ] Require an explicit `Enable physical lights` action.
- [ ] Send Studio preview frames through the resident controller so Studio never opens the FTDI device.
- [ ] Show which process currently owns lighting control.
- [ ] Add an always-visible Studio blackout control while physical preview is enabled.
- [ ] Stop physical output when Studio pauses, closes, loses its preview lease, or stops sending frames.
- [ ] Give Digital Center playback higher priority than Studio preview.
- [ ] Cancel Studio preview immediately when any Digital Center playback command arrives.
- [ ] Return to blackout after Digital Center's stop command rather than resuming the old preview.
- [ ] Apply the same two-second watchdog to preview traffic.

Acceptance gate:

- [ ] Physical preview matches the virtual stage and timeline position.
- [ ] Starting a Digital Center track during preview cancels Studio control without competing DMX writers.
- [ ] Closing Studio during preview produces blackout within two seconds.

### Studio B5: Studio delivery

- [ ] Publish Lighting Studio as a self-contained Windows x64 application separate from the headless controller.
- [ ] Build a Studio installer which includes the .NET runtime, shared core, and required support files.
- [ ] Add Start menu and optional desktop shortcuts.
- [ ] Register `.klshow.json` files with Studio when the user selects that installer option.
- [ ] Keep Studio settings intact during an in-place upgrade.
- [ ] Add a clean uninstall which does not remove shows or hand-authored cues.
- [ ] Include its own configuration and logging.
- [ ] Package virtual preview without FTDI or QLC+ dependencies.
- [ ] Document how to enable and stop optional physical preview.
- [ ] Back up `.klcues.json` before format upgrades or bulk edits.

Acceptance gate:

- [ ] Studio installs, opens, edits, and virtually previews a show without altering controller installation or production settings.
- [ ] Studio installs and runs on a clean Windows x64 workstation without a separate .NET installation.
- [ ] Uninstalling or not installing Studio has no effect on Digital Center lighting playback.

## Shared integration boundary

- [x] Controller delivery does not depend on completing Studio.
- [x] Studio virtual preview does not require the controller to be running.
- [ ] Freeze the first version of the shared show, cue, fixture-profile, and fixture-state contracts.
- [ ] Define a small local preview-control protocol before Studio physical preview work begins.
- [ ] Keep that protocol optional so it cannot block normal Digital Center playback.
- [ ] Add cross-application compatibility tests whenever a shared contract changes.

Acceptance gate:

- [ ] Either application can be released independently when shared-contract tests pass.
- [ ] A version mismatch is reported clearly and never results in uncontrolled lighting output.

## Deferred scope

- [ ] Navigable or room-calibrated 3D visualization.
- [ ] Automatic failover from direct FTDI to Art-Net.
- [ ] ESP32 Art-Net-to-DMX bridge.
- [ ] RDM fixture discovery and remote addressing.

These remain outside the first delivery unless testing exposes a need for them.

## Open decisions

### Lighting Controller

- [x] Use a local JSON status file so monitoring adds no network listener or production window.
- [ ] Choose the final source and show roots on the new workstation.

### Lighting Studio

- [ ] Decide how Studio chooses the preferred analysis source when original and instrumental copies both exist.
