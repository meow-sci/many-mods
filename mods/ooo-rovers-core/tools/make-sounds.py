#!/usr/bin/env python3
"""Synthesize the rover sounds (original, procedural, fixed seeds): numpy writes PCM, ffmpeg encodes Ogg Vorbis.

  make-sounds.py                  regenerate assets/Audio/*.ogg
  make-sounds.py --check          decode the committed files and check them against assets/RoverSounds.xml
  make-sounds.py --demo out.wav   render what the game would play: 20 s in air, then the same passage airless
  make-sounds.py --wav DIR        also keep the uncompressed renders (with any mode that generates)

Loops are periodic by construction: every partial has a whole number of cycles, noise is built in the frequency
domain and filters are circular. Each file holds PAD wrapped samples before and after the loop body.
"""
import argparse
import subprocess
import sys
import xml.etree.ElementTree as ET
import zlib
from pathlib import Path

import numpy as np

SR = 44100
PAD = 2048
TAU = 2 * np.pi
CORE = Path(__file__).resolve().parent.parent
AUDIO = CORE / "assets" / "Audio"
XML = CORE / "assets" / "RoverSounds.xml"
AIRLESS_HZ = 1200
PEAK_DB = -1.0
MAX_SECONDS, MAX_BYTES = 16.0, 250_000
MOTOR_LOW_HZ, MOTOR_HIGH_HZ, FULL_SPEED_HZ = 120, 480, 310


# ---------------------------------------------------------------- building blocks

def seeded(name):
    return np.random.default_rng(zlib.crc32(name.encode()))


def db(x):
    return 20 * np.log10(max(float(x), 1e-12))


def undb(x):
    return 10 ** (x / 20)


def band(f, lo, hi, order=2, tilt=0.0):
    """Smooth band-pass magnitude; tilt in dB per octave relative to lo."""
    f = np.maximum(f, 1e-3)
    curve = 1 / np.sqrt((1 + (lo / f) ** (2 * order)) * (1 + (f / hi) ** (2 * order)))
    return curve * (f / lo) ** (tilt / 6.02)


def shape(x, magnitude, circular=False):
    """Zero-phase filter; circular for loops, zero-padded for one-shots."""
    n = len(x) if circular else 2 * len(x)
    return np.fft.irfft(np.fft.rfft(x, n) * magnitude(np.fft.rfftfreq(n, 1 / SR)), n)[:len(x)]


def noise(rng, n, lo, hi, order=2, tilt=0.0):
    """Unit-RMS band noise, periodic over n samples."""
    f = np.fft.rfftfreq(n, 1 / SR)
    spectrum = (rng.normal(size=len(f)) + 1j * rng.normal(size=len(f))) * band(f, lo, hi, order, tilt)
    spectrum[0] = 0
    x = np.fft.irfft(spectrum, n)
    return x / np.sqrt(np.mean(x ** 2))


def drift(rng, n, lo, hi):
    """Slow unit-RMS random curve, periodic over n samples."""
    return noise(rng, n, lo, hi, order=4)


def ring(drive, freqs, t60, gains, circular=False):
    """Modal synthesis: sum of damped sine resonators, each driven by one row of `drive` (or by all of a 1-D drive)."""
    drive = np.atleast_2d(drive)
    n = drive.shape[1]
    size = n if circular else 2 * n
    t = np.arange(n) / SR
    out = np.zeros(size // 2 + 1, complex)
    spectra = np.fft.rfft(drive, size, axis=1)
    for i, (f, decay, gain) in enumerate(zip(freqs, t60, gains)):
        h = np.exp(-6.91 * t / decay) * np.sin(TAU * f * t)
        h /= np.sqrt(np.sum(h ** 2))
        out += gain * spectra[i % len(spectra)] * np.fft.rfft(h, size)
    return np.fft.irfft(out, size)[:n]


def tube_modes(base, count=6):
    """Free-free beam (frame tube) bending modes: strongly inharmonic."""
    ratios = np.array([1.0, 2.757, 5.404, 8.933, 13.345, 18.64, 24.8])
    return base * ratios[:count]


def plate_modes(base, aspect, limit):
    """Simply supported rectangular panel modes up to `limit` Hz."""
    f = sorted(base * (m * m + (k * aspect) ** 2) / (1 + aspect ** 2) for m in range(1, 9) for k in range(1, 9))
    return np.array([x for x in f if x < limit])


def add_burst(x, rng, at, amp, ms, lo, hi):
    """Add a short noise burst (fast attack, exponential decay) at time `at`: one impact or fracture."""
    start = int(at * SR)
    n = min(int(SR * ms * 6e-3), len(x) - start)
    if n < 16:
        return
    t = np.arange(n) / SR
    size = max(n, 1024)
    grit = noise(rng, size, lo, hi, order=1)[:n]
    x[start:start + n] += amp * grit * (1 - np.exp(-t / 0.0002)) * np.exp(-t / (ms * 1e-3))


def thump(n, at, f0, f1, sweep, decay, amp, attack=0.003):
    """Pitch-dropping low body: f0 falls to f1 with time constant `sweep`."""
    t = np.arange(n) / SR - at
    on = t > 0
    t = np.maximum(t, 0)
    phase = TAU * (f1 * t + (f0 - f1) * sweep * (1 - np.exp(-t / sweep)))
    x = np.sin(phase) * (1 - np.exp(-t / attack)) * np.exp(-t / decay)
    x = np.tanh(1.8 * x) / np.tanh(1.8)  # a compressed tyre is not linear: adds odd harmonics small speakers can play
    return amp * x * on


def gravel(rng, n, start, end, count, amp, lo=350, hi=5000, thin=1.6):
    """Stones settling: small damped pings, big ones lower and louder, thinning out toward `end`."""
    x = np.zeros(n)
    for u in rng.random(count):
        at = int((start + (end - start) * u ** thin) * SR)
        f = lo * (hi / lo) ** rng.random()
        length = min(int(SR * 0.03), n - at)
        if length < 32:
            continue
        t = np.arange(length) / SR
        tau = 0.0012 + 1.6 / f
        level = amp * (lo / f) ** 0.35 * min(rng.lognormal(0, 0.6), 2) * (1 - 0.75 * u)
        ping = np.sin(TAU * f * t + rng.random() * TAU) + 0.6 * np.sin(TAU * f * 1.73 * t)
        x[at:at + length] += level * ping * np.exp(-t / tau) * (1 - np.exp(-t / 0.0002))
    return x


# ---------------------------------------------------------------- levels

def k_weight(f):
    """Magnitude of the BS.1770 loudness weighting, close enough for matching levels."""
    f = np.maximum(f, 1e-3)
    high_pass = f ** 2 / (f ** 2 + 38.0 ** 2)
    shelf = np.sqrt((1 + (f / 1500) ** 4 * undb(4.0) ** 2) / (1 + (f / 1500) ** 4))
    return high_pass * shelf


def loudness(x, loop):
    """LUFS-like level: the whole loop, or the loudest 100 ms of a one-shot."""
    power = shape(x, k_weight, circular=loop) ** 2
    if not loop:
        window = SR // 10
        total = np.concatenate([[0], np.cumsum(power)])
        power = (total[window:] - total[:-window]) / window
        return -0.691 + 10 * np.log10(power.max())
    return -0.691 + 10 * np.log10(power.mean())


def level(x, target, loop):
    """Bring x to a loudness target; peaks go through a soft knee that stays below the ceiling."""
    ceiling, knee = undb(PEAK_DB - 1.5), undb(PEAK_DB - 8.0)  # 1.5 dB for the usual codec overshoot
    gain = undb(target - loudness(x, loop))
    for _ in range(12):
        y = x * gain
        over = np.maximum(np.abs(y) - knee, 0)
        y = np.where(over > 0, np.sign(y) * (knee + (ceiling - knee) * np.tanh(over / (ceiling - knee))), y)
        gain *= undb(0.8 * (target - loudness(y, loop)))
    return y


def mix(*parts):
    """Sum of (signal, dB) pairs, each first brought to the same loudness: gains then say what the ear gets."""
    return sum(x * undb(gain - loudness(x, False)) for x, gain in parts)


def finish(x, fade):
    """One-shot edges: 4 ms of silence first (room for codec pre-echo), a cosine fade, true zero at the end."""
    lead, tail = int(0.004 * SR), 256
    n = int(fade * SR)
    x = x.copy()
    x[len(x) - tail - n - lead:len(x) - tail - lead] *= 0.5 + 0.5 * np.cos(np.linspace(0, np.pi, n))
    x[len(x) - tail - lead:] = 0
    return np.concatenate([np.zeros(lead), x[:len(x) - lead]])


# ---------------------------------------------------------------- loops

def shaft_ripple(rng, phase, depths):
    """Load ripple of a gear with eight teeth per shaft turn: sidebands at 1/8 of the mesh frequency."""
    return 1 + sum(d * np.cos((k + 1) * phase / 8 + rng.random() * TAU) for k, d in enumerate(depths))


def motor_field(rng, hz, harmonics, flutter):
    """Magnetic hum shared by both speeds. Keep shaft modulation periodic over the two-second loop."""
    n = 2 * SR
    phase = TAU * hz * np.arange(n) / SR + flutter * drift(rng, n, 0.5, 5)
    hum = np.zeros(n)
    for k, amp in enumerate(harmonics, 1):
        wander = 1 + 0.12 * drift(rng, n, 0.5, 5)
        ripple = shaft_ripple(rng, phase, (0.14, 0.09, 0.05))
        hum += amp * wander * ripple * np.cos(k * phase + rng.random() * TAU)
    return phase, hum


def motor_low():
    """Low-speed hub motor with a soft gear pulse under the magnetic hum."""
    rng, n = seeded("motor-low"), 2 * SR
    phase, hum = motor_field(rng, MOTOR_LOW_HZ, (1, 0.46, 0.25, 0.14, 0.07, 0.04), 0.10)
    # Tooth contact: a narrow pulse per tooth, unequal teeth, rung through the housing.
    teeth = np.exp(4.0 * (np.cos(phase) - 1)) * shaft_ripple(rng, phase, (0.35, 0.22, 0.15, 0.1))
    teeth *= 1 + 0.18 * drift(rng, n, 1, 9)
    grind = noise(rng, n, 260, 2200, order=1, tilt=-3) * teeth
    housing = np.array([335.0, 545.0, 870.0, 1420.0, 2150.0])
    mesh = ring(teeth - teeth.mean(), housing, 5 / housing, [1, 0.8, 0.6, 0.35, 0.18], circular=True)
    mesh /= np.sqrt(np.mean(mesh ** 2))
    grind = shape(grind, lambda f: band(f, 150, 2600), circular=True)
    grind /= np.sqrt(np.mean(grind ** 2))
    return shape(hum + 0.20 * mesh + 0.13 * grind, lambda f: band(f, 60, 2400, order=3), circular=True)


def motor_high():
    """At speed the rotor contributes a half-frequency pulse beneath the electric tone."""
    rng, n = seeded("motor-high"), 2 * SR
    phase, hum = motor_field(rng, MOTOR_HIGH_HZ, (1, 0.29, 0.13, 0.06, 0.03), 0.18)
    rotor = np.cos(phase / 2) * shaft_ripple(rng, phase, (0.15, 0.09))
    air = noise(rng, n, 800, 3100, order=2, tilt=-2) * (1 + 0.35 * np.cos(phase))
    rumble = noise(rng, n, 140, 580) * shaft_ripple(rng, phase, (0.35, 0.2))
    return shape(hum + 0.56 * rotor + 0.07 * air + 0.16 * rumble,
                 lambda f: band(f, 100, 3000, order=3), circular=True)


def scrape():
    """Frame dragged over rock: irregular stick-slip bursts and steady grit, both through frame and panel modes."""
    rng, n = seeded("scrape"), 5 * SR // 2
    long = 3 * n  # events are placed on a wrapped buffer, so none is cut at the seam
    drive = np.zeros((4, n))
    rate = 48 * np.exp(0.32 * drift(rng, n, 0.8, 5))
    force = np.clip(1 + 0.26 * drift(rng, n, 0.8, 8), 0.45, 1.6)
    at = 0.0
    while at < n / SR:
        i = int(at * SR)
        slip = np.zeros(long)
        add_burst(slip, rng, at + n / SR, min(rng.lognormal(0, 0.55), 2.2) * force[i], rng.uniform(1.0, 5.0),
                  200, rng.uniform(1800, 6500))
        wrapped = slip.reshape(3, n).sum(0)
        drive += np.outer(rng.dirichlet([0.7] * 4), wrapped)
        at += rng.gamma(2.2, 1 / 2.2) / rate[i]
    slips = drive.sum(0)
    grit = noise(rng, n, 450, 5200, order=1, tilt=-2.5) * force * np.exp(0.35 * drift(rng, n, 15, 90))
    drive += 0.10 * grit * np.array([[1.0], [0.7], [0.9], [0.5]])
    freqs = np.concatenate([tube_modes(172, 5), tube_modes(263, 5), plate_modes(118, 1.37, 3600)[:26]])
    freqs = freqs * rng.uniform(0.97, 1.03, len(freqs))
    t60 = 0.16 * (freqs / 300) ** -0.55 * rng.uniform(0.7, 1.4, len(freqs))
    metal = ring(drive, freqs, t60, (freqs / 300) ** -0.25 * rng.uniform(0.5, 1.2, len(freqs)), circular=True)
    unit = lambda x: x / np.sqrt(np.mean(x ** 2))
    rumble = noise(rng, n, 70, 260, order=2) * force
    x = unit(metal) + 0.45 * unit(slips) + 0.30 * unit(grit) + 0.25 * rumble
    return shape(x, lambda f: band(f, 70, 7500, order=2), circular=True)


# ---------------------------------------------------------------- one-shots

def low_body(rng, n, at, f0, f1, sweep, decay, amp):
    """The weight behind a hit. Half falling tone, half rough low noise with the same envelope: ground and frame do not
    ring like a drum."""
    t = np.maximum(np.arange(n) / SR - at, 0)
    envelope = (1 - np.exp(-t / 0.002)) * np.exp(-t / (0.8 * decay))
    rough = noise(rng, n, 0.8 * f1, 1.5 * f0, order=2) * envelope
    return thump(n, at, f0, f1, sweep, decay, amp) + 0.55 * amp * rough


THUDS = [
    # one deep hit on soft ground, clunk as the suspension takes up
    dict(seconds=0.48, hits=[(0.0, 112, 50, 0.030, 0.060, 1.0)], soil=(-3, 42, 1500), clunk=[(0.045, 1.0)],
         clunk_db=-8, modes=(236, 402, 655, 1130, 1810)),
    # harder tyre on packed ground: tight and bright, clunk almost at once, then a small rebound
    dict(seconds=0.50, hits=[(0.0, 138, 68, 0.020, 0.042, 1.0), (0.165, 104, 62, 0.018, 0.034, 0.45)], soil=(-5, 20, 2800),
         clunk=[(0.012, 1.0), (0.172, 0.4)], clunk_db=-5, modes=(318, 497, 842, 1390, 2240)),
    # two wheels run together on loose soil
    dict(seconds=0.58, hits=[(0.0, 98, 46, 0.035, 0.050, 0.8), (0.074, 106, 50, 0.030, 0.066, 1.0)], soil=(-1, 75, 1100),
         clunk=[(0.095, 1.0), (0.160, 0.6)], clunk_db=-10, modes=(198, 361, 590, 960, 1555)),
]


def thud(index):
    """Tyre and suspension taking a hit: pitch-dropping thump, soil burst, small suspension clunk."""
    p, rng = THUDS[index], seeded(f"thud-{index + 1}")
    n = int(p["seconds"] * SR)
    body, carcass, soil, hit = np.zeros((4, n))
    soil_db, ms, bright = p["soil"]
    for at, f0, f1, sweep, decay, amp in p["hits"]:
        body += low_body(rng, n, at, f0, f1, sweep, decay, amp)
        carcass += low_body(rng, n, at, 2.6 * f0, 2.9 * f1, 0.015, 0.022, amp)
        add_burst(soil, rng, at + 0.002, amp, ms, 160, bright)
    soil *= np.clip(1 + 0.8 * noise(rng, n, 30, 250), 0.05, 3)  # crumbling, not hiss
    for at, amp in p["clunk"]:
        add_burst(hit, rng, at, amp, 0.8, 150, 3500)
    freqs = np.array(p["modes"], float)
    clunk = ring(hit, freqs, 26 / freqs + 0.02, [1, 0.8, 0.65, 0.4, 0.2])
    stones = gravel(rng, n, 0.015, 0.8 * p["seconds"], 60, 1.0, 300, 3000)
    return finish(mix((body, 0), (carcass, -6), (soil, soil_db), (clunk, p["clunk_db"]), (stones, soil_db - 8)), 0.16)


def crumple(rng, n, events, members, t60, bright):
    """Fractures hitting a structure. Each event is a flurry of tiny breaks with heavy-tailed strengths, and strikes the
    members (mode groups) in its own proportion. Returns what the metal rings and what the breaking itself sounds like."""
    drive, raw = np.zeros((len(members), n)), np.zeros(n)
    for at, amp, spread in events:
        flurry = np.zeros(n)
        add_burst(flurry, rng, at, 1.0, rng.uniform(0.6, 1.6), 200, bright)
        for late in rng.exponential(spread, 3 + int(400 * spread)):
            add_burst(flurry, rng, at + late, min(0.12 + 0.12 * rng.pareto(1.6), 0.9) * np.exp(-late / (3 * spread)),
                      rng.uniform(0.3, 2.2), rng.uniform(200, 900), bright * rng.uniform(0.4, 1.4))
        raw += amp * flurry
        drive += np.outer(rng.dirichlet([0.5] * len(members)), amp * flurry)
    metal = np.zeros(n)
    for row, freqs in zip(drive, members):
        freqs = freqs * rng.uniform(0.985, 1.015, len(freqs))
        decay = t60 * (freqs / 300) ** -0.5 * rng.uniform(0.6, 1.5, len(freqs))
        metal += ring(row, freqs, decay, (freqs / 300) ** -0.15 * rng.uniform(0.4, 1.2, len(freqs)))
    return metal, raw


# events: (time, strength, spread of the flurry in seconds)
LIGHT = [
    # knock on a frame tube, quick patter of fractures
    dict(seconds=0.55, body=(165, 118), raw_db=-3, stones=(60, -9), t60=0.18, bright=4200,
         events=[(0.0, 1.0, 0.008), (0.021, 0.5, 0.01), (0.052, 0.7, 0.02), (0.118, 0.45, 0.02), (0.19, 0.25, 0.02)],
         members=[tube_modes(287, 5), tube_modes(412, 4), plate_modes(205, 1.6, 3500)[:12]]),
    # slower grind: weak contact, the main give comes 60 ms later and crumbles on, duller panel
    dict(seconds=0.66, body=(142, 96), raw_db=0, stones=(90, -7), t60=0.13, bright=2800,
         events=[(0.0, 0.45, 0.01), (0.034, 0.3, 0.02), (0.063, 1.0, 0.035), (0.137, 0.45, 0.03), (0.181, 0.6, 0.03), (0.262, 0.32, 0.03)],
         members=[tube_modes(221, 5), plate_modes(148, 1.25, 2800)[:16], plate_modes(263, 1.9, 3600)[:9]]),
    # sharp double knock with a short ring of a stiff bracket
    dict(seconds=0.60, body=(196, 137), raw_db=-6, stones=(45, -10), t60=0.30, bright=5200,
         events=[(0.0, 0.8, 0.005), (0.094, 1.0, 0.012), (0.131, 0.3, 0.015), (0.225, 0.25, 0.015)],
         members=[tube_modes(366, 5), tube_modes(518, 4), plate_modes(331, 1.45, 4200)[:10]]),
]


def crunch_light(index):
    """Chassis knock on rock: contact click, irregular micro-fractures, short damped tubes and panels, gravel tail."""
    p, rng = LIGHT[index], seeded(f"crunch-light-{index + 1}")
    n = int(p["seconds"] * SR)
    metal, raw = crumple(rng, n, p["events"], p["members"], p["t60"], p["bright"])
    body = np.zeros(n)
    for at, amp, _ in p["events"]:
        if amp > 0.5:
            body += low_body(rng, n, at, *p["body"], 0.015, 0.024, amp)
    count, stones_db = p["stones"]
    stones = gravel(rng, n, 0.03, 0.88 * p["seconds"], count, 1.0)
    return finish(mix((metal, 0), (raw, p["raw_db"]), (body, -5), (stones, stones_db)), 0.18)


HEAVY = [
    # slam: everything at once, then the frame rings
    dict(seconds=1.20, slams=[(0.0, 1.0)], body=(98, 44, 0.085), span=0.50, density=62, power=1.5, raw_db=-2,
         members=[tube_modes(94, 6), tube_modes(151, 6), plate_modes(83, 1.31, 3200)[:30], plate_modes(177, 1.75, 4200)[:18]],
         t60=0.90, bright=4200, groan=(0.10, 0.62, 128, 92, -11), stones=(110, -9)),
    # long crumple: moderate first hit, a second fold, bent-metal groan carries the end
    dict(seconds=1.38, slams=[(0.0, 0.7), (0.235, 1.0)], body=(84, 47, 0.070), span=0.72, density=50, power=1.1, raw_db=0,
         members=[tube_modes(78, 6), tube_modes(119, 6), plate_modes(66, 1.18, 2600)[:34], plate_modes(141, 1.52, 3600)[:20]],
         t60=0.42, bright=3000, groan=(0.30, 1.02, 86, 137, -4), stones=(130, -10)),
    # bounce: hard bright hit, gap, second landing, loose debris
    dict(seconds=1.30, slams=[(0.0, 1.0), (0.41, 0.62), (0.56, 0.30)], body=(122, 55, 0.060), span=0.28, density=75, power=1.4, raw_db=-3,
         members=[tube_modes(133, 6), tube_modes(204, 5), plate_modes(109, 1.62, 4200)[:26], plate_modes(236, 1.27, 5000)[:18]],
         t60=0.50, bright=5400, groan=(0.05, 0.36, 171, 148, -13), stones=(190, -6)),
]


def groan(rng, n, start, end, f0, f1, modes):
    """Bending metal: jittered stick-slip pulses whose rate glides, rung through the frame's own modes."""
    pulses = np.zeros(n)
    at = start
    while at < end:
        u = (at - start) / (end - start)
        strength = np.sin(np.pi * u ** 0.5) ** 1.3 * min(rng.lognormal(0, 0.4), 2)
        add_burst(pulses, rng, at, strength, 0.7, 150, 2200)
        at += rng.normal(1, 0.08) / (f0 + (f1 - f0) * u + 9 * np.sin(23 * u))
    freqs = modes * rng.uniform(0.98, 1.02, len(modes))
    return ring(pulses, freqs, 0.24 * (freqs / 300) ** -0.4, (freqs / 300) ** -0.2)


def crunch_heavy(index):
    """Metal frame crash: low body, dense crumpling that thins out, groan or ring, debris tail."""
    p, rng = HEAVY[index], seeded(f"crunch-heavy-{index + 1}")
    n = int(p["seconds"] * SR)
    events, body = [], np.zeros(n)
    f0, f1, decay = p["body"]
    for at, amp in p["slams"]:
        body += low_body(rng, n, at, f0, f1, 0.035, decay, amp)
        events.append((at, 1.6 * amp, 0.012))
        when = at + 0.008
        while when < at + p["span"] * amp:
            u = (when - at) / (p["span"] * amp)
            events.append((when, amp * min(0.35 + 0.35 * rng.pareto(1.8), 1.5) * (1 - u) ** p["power"], rng.uniform(0.003, 0.02)))
            when += rng.exponential(1 / (p["density"] * (1 - 0.8 * u)))
    metal, raw = crumple(rng, n, events, p["members"], p["t60"], p["bright"])
    start, end, g0, g1, groan_db = p["groan"]
    bend = groan(rng, n, start, end, g0, g1, np.concatenate(p["members"][:2]))
    count, stones_db = p["stones"]
    stones = gravel(rng, n, p["slams"][min(1, len(p["slams"]) - 1)][0] + 0.06, 0.94 * p["seconds"], count, 1.0, 300, 5000, thin=1.2)
    return finish(mix((metal, 0), (raw, p["raw_db"]), (body, -2), (bend, groan_db), (stones, stones_db)), 0.30)


# name: (function, loop body samples or 0, loudness target, Vorbis quality)
SOUNDS = {
    "motor-low": (motor_low, 2 * SR, -17.0, 5),
    "motor-high": (motor_high, 2 * SR, -17.0, 5),
    "scrape": (scrape, 5 * SR // 2, -17.0, 5),
    **{f"thud-{i + 1}": (lambda i=i: thud(i), 0, -13.5, 4) for i in range(3)},
    **{f"crunch-light-{i + 1}": (lambda i=i: crunch_light(i), 0, -13.5, 4) for i in range(3)},
    **{f"crunch-heavy-{i + 1}": (lambda i=i: crunch_heavy(i), 0, -9.5, 4) for i in range(3)},
}
ONE_SHOT_SAMPLES = {
    **{f"thud-{i + 1}": int(p["seconds"] * SR) for i, p in enumerate(THUDS)},
    **{f"crunch-light-{i + 1}": int(p["seconds"] * SR) for i, p in enumerate(LIGHT)},
    **{f"crunch-heavy-{i + 1}": int(p["seconds"] * SR) for i, p in enumerate(HEAVY)},
}


# ---------------------------------------------------------------- files

def ffmpeg(*args, data=None):
    return subprocess.run(["ffmpeg", "-v", "error", "-y", *map(str, args)], input=data, stdout=subprocess.PIPE, check=True).stdout


def write(path, x, *codec, channels=1):
    raw = np.round(np.clip(x, -1, 1) * 32767).astype("<i2").tobytes()
    ffmpeg("-f", "s16le", "-ar", SR, "-ac", channels, "-i", "-", "-map_metadata", "-1",
           "-fflags", "+bitexact", "-flags:a", "+bitexact", *codec, path, data=raw)


def decode(name):
    """16-bit PCM, as the game holds it."""
    return np.frombuffer(ffmpeg("-i", AUDIO / f"{name}.ogg", "-f", "s16le", "-"), "<i2") / 32768


def generate(wav_dir):
    AUDIO.mkdir(parents=True, exist_ok=True)
    for name, (make, body, target, quality) in SOUNDS.items():
        x = level(make(), target, loop=bool(body))
        if body:
            assert len(x) == body
            x = np.concatenate([x[-PAD:], x, x[:PAD]])
        for _ in range(4):
            write(AUDIO / f"{name}.ogg", x, "-c:a", "libvorbis", "-q:a", quality,
                  "-page_duration", 200_000)  # short pages: with a single page, decoders miss the end trim
            over = db(np.abs(decode(name)).max()) - (PEAK_DB - 0.1)
            if over <= 0:
                break
            x = x * undb(-over - 0.05)  # the codec overshot by more than the headroom
        if wav_dir:
            wav_dir.mkdir(parents=True, exist_ok=True)
            write(wav_dir / f"{name}.wav", x)
        print(f"wrote {name}.ogg")


# ---------------------------------------------------------------- check

def read_xml():
    """Sound files by name, with their loop points."""
    files, loops = {}, {}
    root = ET.parse(XML).getroot()
    for node in root.findall("SoundFile"):
        name = Path(node.get("Path")).stem
        assert node.get("Path") == f"Audio/{name}.ogg", node.get("Path")
        files[node.get("Id")] = name
        if (loop := node.find("Loop")) is not None:
            assert loop.get("RandomStartTime") == "true", name
            assert all(loop.find(tag).get("Unit") == "Pcm" for tag in ("Start", "End")), name
            loops[name] = tuple(int(loop.find(tag).get("Value")) for tag in ("Start", "End"))
    used = [ref.get("Ref") for ref in root.findall("Sound/SoundFiles/SoundFile")]
    assert sorted(used) == sorted(files), "every SoundFile is used by exactly one Sound"
    return set(files.values()), loops


def strongest(x):
    """Frequency of the strongest partial, to about 0.01 Hz."""
    n = 16 * len(x)
    spectrum = np.abs(np.fft.rfft(x * np.hanning(len(x)), n))
    return np.argmax(spectrum) * SR / n


def check():
    names, loops = read_xml()
    assert names == set(SOUNDS) == {p.stem for p in AUDIO.glob("*")}, "XML, generator and Audio folder list the same files"
    total, size, group = 0, 0, {}
    print(f"{'file':16}{'s':>6}{'KB':>7}{'peak':>7}{'rms':>7}{'loud':>7}{'<1.2k':>7}  notes")
    for name, (_, body, target, _) in SOUNDS.items():
        x, notes = decode(name), ""
        file_bytes = (AUDIO / f"{name}.ogg").stat().st_size
        total, size = total + len(x), size + file_bytes
        assert len(x) == (body + 2 * PAD if body else ONE_SHOT_SAMPLES[name]), f"{name}: {len(x)} samples"
        assert db(np.abs(x).max()) <= PEAK_DB, f"{name}: peak {db(np.abs(x).max()):.2f} dBFS"
        part = x
        if body:
            start, end = loops[name]
            assert (start, end) == (PAD, PAD + body - 1), f"{name}: loop {start}..{end}"
            part = x[start:end + 1]
            seam, ordinary = abs(x[start] - x[end]), np.percentile(np.abs(np.diff(part)), 99)
            assert seam <= ordinary, f"{name}: seam step {seam:.4f} above {ordinary:.4f}"
            # The audio after the loop end must be what the loop start plays, so the waveform carries on in shape too.
            error = np.sqrt(np.mean((x[end + 1:end + 1 + PAD // 2] - x[start:start + PAD // 2]) ** 2) / np.mean(part ** 2))
            assert error < 0.15, f"{name}: wrap error {error:.3f}"
            notes = f"loop {start}..{end}, seam step {seam:.4f} (p99 {ordinary:.4f}), wrap error {db(error):.0f} dB"
        else:
            assert name not in loops
            assert np.abs(x[:32]).max() < 0.02 and np.abs(x[-64:]).max() < 0.001, f"{name}: edges"
            onset = np.argmax(np.abs(x) > 0.05) / SR
            assert onset < 0.010, f"{name}: onset {onset:.4f} s"
        if name.startswith("motor"):
            want = MOTOR_LOW_HZ if name == "motor-low" else MOTOR_HIGH_HZ
            found = strongest(part)
            assert abs(found - want) < 0.1, f"{name}: fundamental {found:.2f} Hz"
            # Keep the body of the motor stronger than the upper whine, even after encoding.
            power = np.abs(np.fft.rfft(part)) ** 2
            freq = np.fft.rfftfreq(len(part), 1 / SR)
            body_share = power[freq < 1.5 * want].sum() / power.sum()
            assert body_share > (0.65 if name == "motor-low" else 0.85), f"{name}: only {body_share:.1%} in the motor body"
            notes += f", strongest {found:.2f} Hz, body {body_share:.1%}"
        loud = loudness(part, bool(body))
        dull = loudness(shape(part, lambda f: band(f, 1e-3, AIRLESS_HZ)), bool(body))
        assert abs(loud - target) < 0.8, f"{name}: loudness {loud:.1f}"
        assert dull > loud - 8, f"{name}: nothing left without air"
        group.setdefault(name.rstrip("-123"), []).append(loud)
        rms = db(np.sqrt(np.mean(part ** 2)))
        print(f"{name:16}{len(x) / SR:6.2f}{file_bytes / 1000:7.1f}{db(np.abs(x).max()):7.1f}{rms:7.1f}{loud:7.1f}{dull - loud:7.1f}  {notes}")
    assert min(group["crunch-heavy"]) > max(group["crunch-light"]) + 3
    assert total / SR <= MAX_SECONDS and size <= MAX_BYTES, f"{total / SR:.2f} s, {size} bytes"
    print(f"PASS: {len(SOUNDS)} files, {total / SR:.2f} s, {size / 1000:.1f} KB Ogg, {total * 2 / 1000:.0f} KB PCM in memory")


# ---------------------------------------------------------------- demo

def demo(path):
    """Resample the decoded assets the way the game does: pitch per emitter, crossfade by motor frequency."""
    loops = read_xml()[1]
    clips = {name: decode(name) for name in SOUNDS}
    n = 20 * SR
    t = np.arange(n) / SR
    speed = np.interp(t, [0, 0.6, 7.5, 9.5, 11.0, 12.4, 12.9, 15.5, 18.8, 20], [0, 0, 1, 1, 0.8, 0.85, 0.35, 0.3, 0, 0])
    load = np.interp(t, [0, 0.5, 0.9, 7.0, 8, 11, 12.4, 13, 15.5, 18.8, 19.2], [0, 0, 1, 0.9, 0.5, 0.35, 0.8, 0.9, 0.5, 0.25, 0])

    def loop(name, pitch, offset):
        start, end = loops[name]
        body = end + 1 - start
        at = start + (offset + np.cumsum(pitch)) % body
        i = at.astype(int)
        return clips[name][i] + (at - i) * (clips[name][i + 1] - clips[name][i])

    def smooth(x):
        u = np.clip(x, 0, 1)
        return u * u * (3 - 2 * u)

    out = np.zeros((n, 2))
    for side, detune in enumerate((0.9925, 1.0075)):
        f0 = FULL_SPEED_HZ * speed * detune
        blend = smooth((f0 - 100) / 100) * np.pi / 2
        fast = np.minimum(f0 / FULL_SPEED_HZ, 1)
        turning = smooth((fast - 0.01) / 0.063)
        gain = turning * (0.3 + 0.7 * np.sqrt(load)) * (0.45 + 0.55 * fast) + (1 - turning) * 0.22 * load
        low = loop("motor-low", np.clip(f0, 36, 204) / MOTOR_LOW_HZ, 9000 + 31000 * side)
        high = loop("motor-high", np.clip(f0, 84, 576) / MOTOR_HIGH_HZ, 5000 + 47000 * side)
        out[:, side] = gain * (np.cos(blend) * low + np.sin(blend) * high)
    out = out @ np.array([[0.85, 0.35], [0.35, 0.85]])
    drag = 0.8 * np.interp(t, [12.6, 12.75, 14.9, 15.3], [0, 1, 0.8, 0])
    out += (drag * loop("scrape", 0.85 + 0.4 * speed, 0))[:, None]

    def shot(name, at, gain, pitch, pan):
        i = np.arange(0, len(clips[name]) - 1, pitch)
        x = gain * np.interp(i, np.arange(len(clips[name])), clips[name])
        start = int(at * SR)
        out[start:start + len(x)] += np.outer(x, [1 - pan, pan])

    for k, (at, gain, pitch, pan) in enumerate([(2.2, 0.7, 1.0, 0.4), (2.55, 0.6, 1.05, 0.6), (4.6, 1.0, 0.95, 0.5), (6.1, 0.8, 1.03, 0.3),
                                                (6.4, 0.7, 0.97, 0.7), (10.3, 1.0, 1.0, 0.5), (16.6, 0.7, 1.04, 0.4)]):
        shot(f"thud-{k % 3 + 1}", at, 1.1 * gain, pitch, pan)
    for name, at in (("crunch-light-1", 5.3), ("crunch-light-2", 8.6), ("crunch-light-3", 11.4), ("crunch-heavy-1", 12.4),
                     ("crunch-heavy-2", 14.2), ("crunch-heavy-3", 17.6)):
        shot(name, at, 1.2, 1.0, 0.5)
    airless = np.stack([shape(out[:, c], lambda f: band(f, 1e-3, AIRLESS_HZ)) for c in (0, 1)], axis=1)
    both = np.concatenate([out, airless])
    write(path, 0.89 * both / np.abs(both).max(), channels=2)
    write(path.with_suffix(".mp3"), 0.89 * both / np.abs(both).max(), "-c:a", "libmp3lame", "-b:a", "160k", channels=2)
    print(f"wrote {path} and .mp3, {len(both) / SR:.0f} s (air, then airless from {n / SR:.0f} s)")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--check", action="store_true")
    parser.add_argument("--demo", type=Path)
    parser.add_argument("--wav", type=Path)
    args = parser.parse_args()
    if args.check:
        check()
    if args.demo:
        demo(args.demo)
    if not args.check and not args.demo:
        generate(args.wav)
    sys.exit(0)
