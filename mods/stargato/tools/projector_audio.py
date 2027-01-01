"""Bake the four original Stargato one-shots. Only the WAVs ship with the mod."""
from array import array
from math import exp, pi, sin, tanh
from pathlib import Path
from random import Random
import sys
import wave

RATE = 48000
OUT = Path(__file__).resolve().parents[1] / "Assets" / "Audio"


def render(name, duration, *layers):
    # Each layer starts at a fixed offset. Use the showcase's oscillator sweeps
    # and filtered noise without any runtime synthesis or per-shot decoding.
    rng = Random(17)
    mix = [0.] * round(RATE * duration)
    for effect, offset, seconds, level in layers:
        phase = low = mid = high = 0.
        for i in range(round(seconds * RATE)):
            t = i / RATE
            u = t / seconds
            noise = rng.uniform(-1, 1)
            low += .052 * (noise - low)
            mid += .007 * (low - mid)
            high += .38 * (noise - high)
            if effect == 'zap':
                phase += 2*pi * (65 + 1420*exp(-19*t) + 51*exp(-6*t)) / RATE
                value = ((sin(phase) + .21*sin(phase*2.022))*exp(-7*t)
                         + (low-mid)*3*exp(-5*t) + .65*sin(360*t)*exp(-3.7*t))
            elif effect == 'hit':
                phase += 2*pi * (43 + 131*exp(-29*t)) / RATE
                value = (sin(phase) + 2.2*mid + high*.15) * exp(-6*t)
            elif effect == 'travel':
                phase += 2*pi * (58 + 350*(1-u)**3) / RATE
                value = ((high-low)*.32 + 3.28*low + 1.22*mid + .68*sin(phase)) * exp(-((u-.46)*5.4)**2)
            elif effect in ('up', 'down'):
                sweep = u if effect == 'up' else 1-u
                phase += 2*pi * (56 + .7*546*sweep**1.8) / RATE
                value = (.5*sin(phase+.5*sin(phase*2.05)) + sin(phase*1.004)*.32 + mid*2) * sin(pi*u)**1.5
            else:
                raise ValueError(effect)
            mix[round(offset*RATE)+i] += level * value * min(1., t*430, (1-u)*12)
    samples = array('h', (round(29000*tanh(s)) for s in mix))
    if sys.byteorder != 'little':
        samples.byteswap()
    with wave.open(str(OUT / (name + '.wav')), 'wb') as wav:
        wav.setparams((1, 2, RATE, 0, 'NONE', 'NONE'))
        wav.writeframes(samples.tobytes())


if __name__ == '__main__':
    OUT.mkdir(exist_ok=True)
    render('Equip', 1.28, ('up', 0, 1.28, .72))
    render('Stow', .69, ('down', 0, .69, .65))
    render('Open', .92, ('zap', 0, .87, .72), ('hit', .07, .85, .46), ('zap', .26, .66, .14))
    render('Transit', .58, ('travel', 0, .55, .71), ('hit', .21, .37, .36))
