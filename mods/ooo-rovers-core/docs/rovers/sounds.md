---
type: Design
title: Rover sounds
description: Motor, wheel hit, chassis crunch and scrape sounds - what they follow, how they are placed in 3D, their files and their cost.
tags: [rovers, sound, audio, fmod, performance]
status: stable
---

# What is heard

| Sound | Follows | Placed at |
|---|---|---|
| Motors | wheel spin against the motor's rated speed (note), motor torque against its stall torque (loudness) | the middle of the driven wheels on each side, two sources a rover |
| Wheel hit | a jump of a wheel's load over what it carried in the last 0.1 s | the contact point of the hardest hit wheel |
| Chassis crunch, light or heavy | velocity the game's own contact step gives the craft, summed over about 50 ms | the corner the push turned the craft around |
| Scrape | speed along the ground while the chassis presses on it | the same estimate, smoothed |

Everything comes from the solved physics step, so any motor or wheel part of any pack has a voice from its own data. There is
no part id in the code. A part may name its own sounds ([below](#a-parts-own-sounds)). Hits between crafts and with buildings count too: they all pass through the game's contact step.

# The motor's voice

`SoundMix` holds all of it as pure functions, checked headless.

* The motor targets `310 Hz x (160 / stall torque)^0.13 x |spin| / rated no-load speed`. Bigger motors run lower. An overdriven motor
  (downhill, player tuning) targets up to 1.7 times its rated note, with playback capped at 576 Hz.
* The recordings stay at 120 and 480 Hz for compatibility with custom parts. Both share a magnetic hum with
  softer upper harmonics. The low loop adds gear contact. The high loop adds a rotor pulse at half the motor
  frequency (155 Hz on the Moon Buggy at rated speed).
* An equal-power crossfade runs from 100 to 200 Hz. Both loops play the same note throughout the overlap.
  The low loop keeps a 36 Hz floor so a motor stalled under torque still hums.
* Loudness rises with load and speed relative to the reference motor. A parked rover under no torque is silent.

# Hits, as measured

Raw values of `rover.sound` with the Moon Buggy (KSA 2026.12.7.6067), behind the thresholds in `SoundMix`:

| Case | Wheel hit, m/s² | Chassis hit, m/s | Heard |
|---|---|---|---|
| Parked | 0.9 | 0 | nothing |
| Full throttle on open ground, Earth | 2.3 | 0 | motors only |
| Full brake, Earth | 11 | 0 | one soft thud |
| Drop 0.3 m, Earth | 44 | 0 | one thud, half loud |
| Drop 1.5 m, Earth | 86 | 0.4 | full thud, light crunch |
| Set down at 20 m/s from 3 m, Earth | 135 | 2.4 | thud, light and heavy crunch, scrape at 7.8 m/s |
| Drop 3 m, Luna | 14 to 19 | 0 to 0.35 | thud, bounces, sometimes a light crunch |

A wheel hit is quiet up to 5.9 m/s² on Earth (2.6 on Luna) and full at 15 times that. A chassis hit counts from 0.12 m/s and is a heavy crunch
from about 1.6 m/s.

# Air

The game drives a low-pass filter with the air pressure at the listener: 160 Hz in a vacuum, which would silence rovers on the
Moon. Rovers give the filter their own value: thin air muffles less than it does by default, and without any air an *airless*
share (setting, default 0.25, about 1.2 kHz) stands for what comes through the frame and the suit. At 0 the Moon sounds as the
game would have it.

# A part's own sounds

`OutOfOptionsMotor`, `OutOfOptionsWheel` and `OutOfOptionsChassis` take optional sound elements ([making parts](making-parts.md#sounds)). They are the
game's own `DataReference<SoundReference>`, so the game resolves them after every mod is read, in any load order, and reports a
wrong name itself. `PartSounds` reads them once, when the mixer is first ready: one entry for each part template that names a sound,
with the defaults filled in. The worker notes the part id of the hardest hit wheel; motors carry theirs in `MotorSpec`. After
that a sound is one dictionary look-up. The number of channels does not depend on how many sounds the parts bring.

* `HitGate` keeps the wheel's part with the peak, as the sound comes up to three frames after the blow.
* A running channel plays one sound only. When a voice goes to a rover with other sounds, its loops are closed and opened again.
* The limits of pitch are on the note heard, not on the shift, so a loop recorded at another note covers the same range.

# From the step to the mixer

1. `RoverInstance.HearWheels` and `HearChassis` run in the physics worker after each solved step. They add to a `SoundTap`
   struct: a few additions a wheel, no allocation, no game call.
2. `RoverSound.Collect` runs in the `ApplyVehicleSolvers` postfix, while the workers are idle, and copies the tap and the motor
   values of the last step.
3. `RoverSound.BeforeUpdateAudio`, a prefix on `GameAudio.UpdateAudio`, places and tunes the channels. The camera has settled by
   then; placing them in step 2 would be off by a frame of orbital motion. The game sends volume, pitch and filter to FMOD right after.

`HitGate` turns levels into single sounds: it waits for the peak (three frames at most) and lets only a clearly harder blow
through until the last one has died away, so a long contact does not repeat.

Channels have Doppler off, as the camera's own motion would bend their pitch. The game's fall-off is made for rockets, so the
mod fades motors out at 100 m and hits at 160 m.

# Limits

* The four nearest rovers that make a sound have running channels, five each at most. Eight hits play at once, shared by all;
  a louder hit takes the quietest slot.
* A hit counts even when it breaks the craft: it is kept apart from the rig that is rebuilt after it. If the last wheel breaks off, the
  craft is no rover any more and its last hit is not heard.
* High in a jump (over about 5 m) nothing is solved: the motors hold their note, unloaded, until the ground is near.
* Loops pause when quiet and end after 2 s. A parked rover has no channel.
* No sound above 10x time compression (the game's own limit), in the editor or while paused.
* The game adds a filter to each channel and never gives it back. The mod releases the filters of its own channels
  (`filtersReleased`, `filtersKept` in `rover.sound`).
* The first fault switches rover sounds off until the next start, is logged and shown on the Sound page. Driving is not affected.

# Settings

The Sound page of the rover window: on or off, motor volume, impact volume, airless share. They are the player's, kept in
`ooo-rovers-core/sound.json` in the game's documents folder. The game's own effects volume applies on top.

What 100 % means is set by the three loudness constants at the top of `RoverSound`. They were lowered on 2026-12-22, after driving with the
sounds, to 30 % (motors) and 20 % (hits and scrapes) of the first levels.

# Files

`tools/make-sounds.py` synthesizes every file from nothing (numpy, ffmpeg); there are no recordings and no third-party rights.
Run it to write the files, with `--check` to verify them, with `--demo <file.wav>` to mix a drive to listen to (in air, then airless). The files are mono
44.1 kHz Vorbis: 12 files, 14 s, 192 KB on disk, 1.2 MB in memory, as the game decodes sounds when it loads.

The loops carry 2048 samples of wrapped audio on both sides and name their loop points in PCM samples, so the codec has no edge at
the seam. `RoverSounds.xml` holds one sound for each kind; hits shuffle three files each.

# Cost

Measured 2026-12-22 on KSA 2026.12.7.6067 (RTX 5090 PC) with `rover-sounds-perf`: five Moon Buggies driving in earshot, four of them with
running motors on both sides (eight channels).

| Row in the game's profiler | Main thread, ms a frame | Managed bytes a frame |
|---|---|---|
| `OutOfOptions.SoundSamples` (copying the taps) | 0.001 to 0.003 | 0 |
| `OutOfOptions.Sound` (choosing, placing and tuning the channels) | 0.010 to 0.027 | 0 |

Three runs; together at most 0.03 ms, under 0.2 % of a 60 fps frame. The worker part is a few additions a wheel; the headless check runs 2000 steps of six wheels in
about 1 ms and proves it allocates nothing. The frame-time half of the scenario (on, off, off, on) held 60 frames a second each time, mean 16.66 to 16.68 ms and
95th percentile 17.9 to 18.1 ms, with sounds on or off. The display paced those frames, so the rows above are the finer measure.
