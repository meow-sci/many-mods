"""Generate 2K PBR masters and sample the vacuum-formed sheet in metres."""
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFont

root = Path(__file__).resolve().parent
rng = np.random.default_rng(3112)
maps = {k: Image.new('RGB', (2048, 2048)) for k in ('Diffuse','Normal','ORM','Emissive')}
n = 512
y,x = np.indices((n,n))/n
edge = np.minimum.reduce((x,1-x,y,1-y))


def field(a,b=None,size=(n,n)):
    return np.asarray(Image.fromarray(rng.normal(size=(b or a,a)).astype('f')).resize(size, Image.Resampling.BICUBIC))


def pack(pos,color,height,rough,metal,ao,emit=0):
    dy,dx = np.gradient(height)
    nz = 127/np.sqrt(1+dx*dx+dy*dy)
    data = [color, np.stack((128-dx*nz,128+dy*nz,128+nz),-1),
            np.stack(np.broadcast_arrays(ao,rough,metal),-1), np.broadcast_to(np.asarray(emit)[...,None],color.shape)]
    for atlas, pixels in zip(maps.values(),data):
        atlas.paste(Image.fromarray(np.clip(pixels,0,255).astype('uint8')),pos)


# Edge stripping, oxidised primer and clusters of tool marks follow each panel's UV island.
for tile,base in enumerate([(183,38,23),(190,193,192),(94,105,117),(31,38,44),
                            (213,218,219),(126,199,228),(46,65,74),(31,44,52)]):
    grain,brush = field(n),field(9,n)
    oxide = .55*field(6)+.3*field(19)+.22*field(67)
    grit = .44*field(32)+.35*field(84)+.2*field(166)+.17*grain
    wear = .054*(1+oxide*.74+grit)
    scars = Image.new('L',(n,n))
    pen = ImageDraw.Draw(scars)
    for _ in range(84):
        a,b = rng.uniform(0,n,2)
        angle = rng.normal(0,.44)
        for i in range(rng.integers(1,6)):
            b += rng.uniform(1,5)
            length = rng.exponential(23)
            pen.line((a,b,a+length*np.cos(angle),b+length*np.sin(angle)),int(rng.uniform(30,255)),int(rng.choice([1,1,2])))
    scuff = np.asarray(scars)/255
    bare = (edge < wear) | (scuff+.27*grit > .84) | (grit > 1.48)
    grime = np.clip(.16+.29*oxide+.075*grit+.39*np.exp(-edge*14),0,.8)
    light = 1-.54*grime+.08*oxide+.027*grain+(.025 if tile==0 else .06)*brush
    color = base*light[...,None]+(scuff*42+7*grit)[...,None]
    rough = [140,100,115,162,58,139,134,103][tile]+53*grime+8*grain-40*scuff
    metal = [12,239,215,43,248,4,42,9][tile]*(1-.31*grime)
    height = .025*grain+.035*brush+.047*grit-.38*scuff
    emit = np.zeros_like(x)
    if tile==0:
        color[edge<wear+.009] *= .54
        color[bare] = np.array([184,173,155])*light[bare,None]
        metal[bare],rough[bare] = 231,106
        height -= .46*bare
    if tile==5:
        ice = .5*field(34,8)+.4*field(85,22)+.31*field(180,41)+.28*grain
        color += (41*ice+54*y+17)[...,None]
        height += .26*ice
        emit = 58+32*ice
    if tile==6:
        # Same aspect, slate paint and corner bolts as the rover equipment placard.
        face = Image.new('RGB',(1024,368),base)
        ink = ImageDraw.Draw(face)
        cream = (249,238,208)
        ink.rectangle((0,0,1023,367),outline=cream,width=14)
        mark = Image.open(root.parents[2]/'branding/meowsci/out-of-options/infinity/png/ooo-infinity-on-dark-4096.png').convert('RGBA')
        mark.thumbnail((295,140))
        face.paste(mark,(56,95),mark)
        ink.text((385,71),'OUT OF OPTIONS',font=ImageFont.truetype('arialbd.ttf',66),fill=cream)
        ink.line((388,158,960,158),fill=cream,width=5)
        ink.text((385,172),'CARBON NITE NITE',font=ImageFont.truetype('consolab.ttf',65),fill=cream)
        for i in range(15):
            a = 90+i*56
            ink.polygon(((a,280),(a+30,280),(a+9,321),(a-21,321)),fill=(232,169,46))
        color = np.asarray(face.resize((n,n)))*(.97-.25*grime+.04*grain)[...,None]+11*scuff[...,None]
    if tile==7:
        for i,c in enumerate(((254,18,6),(7,255,91),(21,185,255),(34,114,167))):
            region = (y>=i/4)&(y<(i+1)/4)
            color[region] = c
            emit[region] = [60,62,94,0][i]
    pack((tile%2*n,tile//2*n),color,height,rough,metal,255-55*grime,emit)


# Sculpt at texture resolution. Sample a coarse surface for silhouette, keep the
# fine wrinkles, lips, pupils and pad impressions in the tangent-space residual.
w,h = 1024,2048
v,u = np.indices((h,w),dtype='f')
z = (.5-v/(h-1))*1.5
x = (u/(w-1)-.5)*.94
a = abs(x+.012*np.sin(z*6))
def bell(d):
    return np.exp(-d*d)
def oval(cx,cz,rx,rz,coord=a):
    return np.hypot((coord-cx)/rx,(z-cz)/rz)
def dome(r):
    return np.sqrt(np.clip(1-r*r,0,1))
def ridge(r,width=.12):
    return bell((r-1)/width)

head = oval(0,.234,.296,.248)
body = oval(0,-.189,.184,.293)
arm = oval(.22-.22*(z+.1),-.154,.086,.14)
leg = oval(.108,-.413,.087,.178)
boot = oval(.121,-.526,.105,.083)
paw = oval(.256+.06*x,-.055+.09*x,.099,.10)
ear = np.maximum((z-.375)/.231,abs(a-.185-.26*(z-.4))/.137+(z-.375)/.233)
ear = np.maximum(ear,(.38-z)/.112)
shape = np.maximum.reduce([.174*dome(head),.12*dome(body),.095*dome(arm),
                           .088*dome(leg),.125*dome(boot),.143*dome(paw),.104*dome(ear)])
detail = .013*ridge(ear,.17)+.011*ridge(body,.08)+.009*ridge(boot)
shade = .27*ridge(ear,.24)+.24*ridge(body,.10)+.36*ridge(boot)
eye = oval(.124,.28,.079,.079)
pupil = oval(.12,.284,.027,.043)
brow = oval(.116,.386-.32*(a-.10),.072,.014)
mouth = oval(0,.102,.068,.087)
nose = oval(0,.213,.037,.021)
muzzle = oval(.044,.178,.048,.034)
detail += .03*bell(eye)-.014*ridge(eye)+.018*bell(brow)-.023*bell(pupil)+.027*bell(nose)+.021*bell(muzzle)
detail += .018*ridge(mouth,.16)-.058*bell(mouth*1.35)
shade += .63*ridge(eye,.19)+1.65*bell(pupil)+.5*bell(nose)+1.4*bell(mouth**2*1.25)
for j in range(3):
    whisker = oval(.187,.172-.024*j+(.27-.24*j)*(a-.17),.065,.005)
    detail -= .005*bell(whisker)
    shade += .42*bell(whisker)
for j in range(-1,2):
    toe = oval(.255+j*.059+.06*x,.028-.016*abs(j)+.09*x,.032,.047)
    shape = np.maximum(shape,.122*dome(toe))
    detail += .022*bell(toe)-.009*ridge(toe)+.008*bell(oval(.12+j*.042,-.52,.018,.039))
    shade += .38*ridge(toe)
pad = oval(.257,-.066+.09*x,.06,.043)
detail += .024*bell(pad)-.01*ridge(pad)
shade += .35*ridge(pad)
wrinkle = field(21,36,(w,h))*.002+field(70,112,(w,h))*.00063
for cx,cz in ((0,.23),(.245,-.05),(.12,-.51),(0,-.2)):
    theta = np.arctan2(z-cz,a-cx)
    r = np.hypot(z-cz,a-cx)
    folds = np.sin(theta*13+6*r+np.cos(theta*7)+wrinkle*60)
    wrinkle += .008*bell(r/.36)*bell(folds/.24)

# Blur through downsampling, avoiding sharp discontinuities at silhouette seams.
def blur(m,k):
    return np.asarray(Image.fromarray(m.astype('f')).resize((w//k,h//k),Image.Resampling.BILINEAR).resize((w,h),Image.Resampling.BICUBIC))
surface = blur(shape,12)+blur(detail,4)+wrinkle*np.clip(1.12-shape*6,.19,1)
coarse = Image.fromarray(surface).resize((35,57),Image.Resampling.BILINEAR)
np.savetxt(root/'relief.txt',np.asarray(coarse),fmt='%.5f')
residual = surface-np.asarray(coarse.resize((w,h),Image.Resampling.BICUBIC))
occlusion = np.clip(13*(blur(surface,32)-surface)+shade,0,.91)
noise = field(280,430,(w,h))
color = np.array([173,188,201])*(1-occlusion+.04*noise+.034*field(35,61,(w,h)))[...,None]
pack((1024,0),color,residual*649,101+12*noise+27*occlusion,178-57*occlusion,255-185*occlusion,46*(1-occlusion))
for name,atlas in maps.items():
    atlas.save(root/f'CNN_{name}.png')
