"""Pack two Clamps enamel swatches, brushed steel and a seamless gathered sleeve."""
from pathlib import Path
import numpy as np
from PIL import Image

root = Path(__file__).resolve().parent
n = 256
rng = np.random.default_rng(1420)
# The inner 240 px are periodic. Duplicate eight texels into each gutter.
v, u = (np.indices((n,n)) - 8) / 240
tau = 2*np.pi
def wave(x):
    return np.sin(tau*x)

weft = wave(u*36) * wave(v*48 + .12*wave(4*u))
ridge = v*7 + .31*wave(u + 2*v) + .09*wave(5*u-3*v) + .14*wave(2*u+v)
fold = (.5+.5*wave(ridge))**3
grain = np.pad(rng.normal(size=(240,240)),8,mode='wrap')
shade = 6*weft + 6*grain + 7*wave(ridge-.19) - 34*fold
dy,dx = np.gradient(2.4*fold+.13*weft+.07*grain)
normal = np.stack([-dx,dy,np.ones_like(dx)],-1)
cloth = {
    'Diffuse': np.array([230,222,200]) + shade[...,None],
    'Normal': 127.5 + 127.5*normal/np.linalg.norm(normal,axis=-1,keepdims=True),
    'ORM': np.stack([252-48*fold,204+grain*11,np.zeros_like(dx)],-1)
}
for channel,pixels in cloth.items():
    master = Image.open(root.parents[1]/'clamps/art'/f'HD_{channel}.png')
    atlas = Image.new("RGB",(512,512))
    for tile,index in enumerate([5,7,8]):
        x,y = index%4*512,index//4*512
        swatch = master.crop((x,y,x+512,y+512)).resize((256,256),Image.Resampling.LANCZOS)
        atlas.paste(swatch,(tile%2*n,tile//2*n))
    atlas.paste(Image.fromarray(np.clip(pixels,0,255).astype('uint8')),(n,n))
    atlas.save(root/f'OL_{channel}.png')
