"""Tileable PBR strips for KSA's procedural spline mesh. Run before encode.py."""
from pathlib import Path

import numpy as np
from PIL import Image


def build():
    rng = np.random.default_rng(1445)
    # Two 240 x 112 islands with eight wrapped gutter texels on every side.
    h, w = 112, 240
    y, x = np.indices((h, w))
    maps = {k: [] for k in ("Diffuse", "Normal", "ORM")}

    def noise(sx, sy):
        # Low pass in periodic space so slopes and scars close at both seams.
        filt = np.exp(-((np.fft.fftfreq(h)[:, None]*sy)**2 + (np.fft.rfftfreq(w)*sx)**2))
        z = np.fft.irfft2(np.fft.rfft2(rng.standard_normal((h,w))) * filt)
        return (z-z.mean())/z.std()

    def pack(rgb, height, ao, rough, metal):
        dx = (np.roll(height, -1, 1)-np.roll(height, 1, 1))*.5
        dy = (np.roll(height, -1, 0)-np.roll(height, 1, 0))*.5
        nz = 127/np.sqrt(1+dx*dx+dy*dy)
        maps["Diffuse"].append(rgb)
        maps["Normal"].append(np.stack((128-dx*nz,128+dy*nz,128+nz), -1))
        maps["ORM"].append(np.stack((ao,rough,metal), -1))

    grain = noise(1,1)
    brush = noise(36,1)
    tarnish = noise(22,18)
    wear = noise(5,4)*.48 + noise(15,9)*.4 + grain*.12
    # Rounded gunmetal bellows with polished lips and recessed black seals.
    d = np.abs((y+.5) % 28 - 14)
    crown = np.clip((11-d)/5, 0, 1)
    lip = np.exp(-((d-6.5)/1.6)**2)
    shade = 28+48*crown+44*lip+7*brush+4*grain+5*tarnish+14*wear
    steel = shade[...,None]*np.array([.93,.975,1.04])
    pack(steel, 3.4*crown+.6*lip+.06*brush+.06*wear,
         112+139*crown, 155-51*crown-26*lip+9*grain+10*tarnish, 64+164*crown)

    # Worn longitudinal ridges keep the fingers legible as they curl.
    d = np.abs((x+.5) % 60-30)
    rim = np.exp(-((d-24)/2.5)**2)
    scoring = np.maximum(noise(1,24)-2.05,0)
    chips = .78*wear + .55*rim + scoring + .2*grain
    bare = chips > .89
    paint = np.array([183,38,23]) * (1-.09*tarnish+.04*grain-.18*(chips>.67))[...,None]
    exposed = np.array([184,173,155]) * (.93+.12*wear+.08*grain)[...,None]
    groove = np.clip((d-26)/3,0,1)
    pack(np.where(bare[...,None],exposed,paint)*(1-.35*groove[...,None]),
         .42*rim-.55*bare-.28*scoring-.95*groove+.05*grain,
         250-84*groove, np.where(bare,101,144)+11*wear+7*grain, np.where(bare,231,12))

    for key, strips in maps.items():
        pixels = np.concatenate([np.pad(a, ((8,8),(8,8),(0,0)), mode="wrap") for a in strips])
        Image.fromarray(np.clip(pixels,0,255).astype("uint8")).save(
            Path(__file__).with_name(f"CNN_Arm_{key}.png"))


if __name__ == "__main__":
    build()
