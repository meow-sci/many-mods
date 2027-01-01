"""Generate 2K PBR masters and sample the vacuum-formed sheet in metres."""
from pathlib import Path
import sys
import numpy as np
from steel import steel
from liner import bake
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
    def paste(key, pixels):
        maps[key].paste(Image.fromarray(np.clip(pixels,0,255).astype('uint8')),pos)
    paste("Diffuse", color)
    paste("Normal", np.stack((128-dx*nz,128+dy*nz,128+nz),-1))
    paste("ORM", np.stack(np.broadcast_arrays(ao,rough,metal),-1))
    paste("Emissive", np.broadcast_to(np.asarray(emit)[...,None],color.shape))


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
    # Keep the same random sequence for the remaining original artwork.
    if tile in (1,2,3):
        pack((tile%2*n,tile//2*n), *steel(tile))
        continue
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
        # The narrow glass strip spans the entire window. Avoid magnifying
        # brushed-metal grooves over the liner when viewed against the sun.
        pane = y >= .75
        height[pane] = .004*grain[pane]
        rough[pane] = 107 + 3*grain[pane] + 6*oxide[pane]
    pack((tile%2*n,tile//2*n),color,height,rough,metal,255-55*grime,emit)


bake(maps)

# Sculpt at texture resolution. Sample a coarse surface for silhouette, keep the
# fine wrinkles, lips, pupils and pad impressions in the tangent-space residual.
w,h = 1024,2048
v,u = np.indices((h,w),dtype='f',sparse=True)
z = (.5-v/(h-1))*1.5
x = (u/(w-1)-.5)*.94


def bell(d):
    return np.exp(-d*d)


def dome(r):
    return np.sqrt(np.clip(1-r*r,0,1))


def ridge(r,width=.12):
    return bell((r-1)/width)


def frame(cx,cz,angle):
    # Rotate each form about its own contact with the foil.
    c,s = np.cos(np.float32(angle)),np.sin(np.float32(angle))
    return c*(x-cx)+s*(z-cz), c*(z-cz)-s*(x-cx)


def oval(coords,cx,cz,rx,rz):
    a,b = coords
    return np.hypot((a-cx)/rx,(b-cz)/rz)


# The shoulders twist across the hips. One knee tucks up, the other leg
# trails behind it. The face rolls against the lean of the spine.
spine = frame(-.013,-.185,-.205)
body = oval(spine,.018*np.sin(spine[1]*14),0,.179,.288)
shape = (.122+.114*spine[0])*dome(body)
detail = .011*ridge(body,.08)
shade = .24*ridge(body,.10)
review = '--review-boots' in sys.argv
if review:
    from foil_face import press_eye, press_mouth
for side,(leg_pos,foot_pos,pressure) in zip((-1,1),(
        ((-.147,-.378,-.31),(-.185,-.466,.34),.138),
        ((.074,-.438,.105),(.088,-.564,-.17),.104))):
    leg = oval(frame(*leg_pos),0,0,.087,.174)
    foot = frame(*foot_pos)
    if review:
        from suit_boot import press_boot
        foot = frame(*foot_pos[:2],-foot_pos[2])
        boot,trim,shadow = press_boot(foot,side,pressure)
        shape = np.maximum.reduce([shape,pressure*.71*dome(leg),boot])
        detail += trim
        shade += shadow
        continue
    boot = oval(foot,0,0,.104,.083)
    shape = np.maximum.reduce([shape,pressure*.71*dome(leg),pressure*dome(boot)])
    detail += .009*ridge(boot)
    shade += .34*ridge(boot)
    for j in range(-1,2):
        detail += .008*bell(oval(foot,j*.044,.016-.009*j*j,.018,.039))

# Roll the skull, then turn the features around the curved surface. The
# far cheek and eye compress towards the silhouette as the nose moves left.
hx,hz = frame(-.031,.241,.208)
head = np.hypot(hx/.294,hz/.242)
cap = dome(head)
shape = np.maximum(shape,.173*cap)
yaw = .335
face = (hx*np.cos(yaw)+.294*cap*np.sin(yaw), hz)
for side,tip,lean,depth in ((-1,.315,.51,.081),(1,.352,.19,.116)):
    height = (hz-.14)/(tip-.14)
    ear = np.maximum(abs(side*hx-.177-lean*(hz-.14))/.132+height,-height*2)
    shape = np.maximum(shape,depth*dome(ear))
    detail += .013*ridge(ear,.17)
    shade += .27*ridge(ear,.24)

    eye = oval(face,side*.122,.044+.006*side,.079,.079 if review else .077+.006*side)
    brow = oval(face,side*.119,.144+.012*side-.32*(side*face[0]-.1),.068,.014)
    muzzle = oval(face,side*.044,-.058,.048,.034)
    if review:
        press_eye(eye,brow,detail,shade)
        detail += .021*bell(muzzle)
    else:
        pupil = oval(face,side*.122-.017,.050+.006*side,.025,.043)
        detail += .032*bell(eye)-.014*ridge(eye)+.018*bell(brow)-.023*bell(pupil)+.021*bell(muzzle)
        shade += .61*ridge(eye,.19)+1.68*bell(pupil)
    for j in range(3):
        line = -.064-.024*j+(.27-.24*j)*(side*face[0]-.17)
        whisker = oval(face,side*.169,line,.049,.005)
        detail -= .005*bell(whisker)
        shade += .42*bell(whisker)
nose = oval(face,-.009,-.013,.042,.024)
mouth = oval(face,.006-.125*(hz+.135),-.127,.063,.088)
if review:
    detail += .033*bell(nose)
    shade += .83*bell(nose)
    press_mouth(mouth,detail,shade)
else:
    detail += .033*bell(nose)+.018*ridge(mouth,.16)-.058*bell(mouth*1.35)
    shade += .83*bell(nose)+1.4*bell(mouth**2*1.25)

# Each arm has a separate elbow, wrist and splay. The high paw is the
# nearest point to the glass, while the lower paw is caught at the ribs.
for elbow,wrist,push,scale in (
        ((-.167,-.208,.45),(-.245,-.151,.42),.134,.90),
        ((.198,-.106,-.41),(.265,.056,-.22),.204,1.07)):
    sleeve = oval(frame(*elbow),0,0,.086,.174)
    px,pz = frame(*wrist)
    if review:
        from foil_paw import press_paw
        shape = np.maximum(shape,.66*push*dome(sleeve))
        press_paw(px,pz,scale,push,shape,detail,shade)
        continue
    hand = (px/scale,pz/scale)
    paw = oval(hand,0,0,.097,.092)
    shape = np.maximum.reduce([shape,.66*push*dome(sleeve),push*dome(paw)])
    for tx,tz,rx,rz in ((-.061,.069,.031,.042),(-.003,.094,.034,.05),(.056,.079,.031,.043)):
        toe = oval(hand,tx,tz,rx,rz)
        shape = np.maximum(shape,.84*push*dome(toe))
        detail += .022*bell(toe)-.009*ridge(toe)
        shade += .38*ridge(toe)
    pad = oval(hand,-.002,-.012,.059,.043)
    detail += .024*bell(pad)-.01*ridge(pad)
    shade += .35*ridge(pad)

# Tension lines follow the individual pressure points, including the hip.
wrinkle = field(21,36,(w,h))*.002+field(70,112,(w,h))*.00063
for cx,cz,count,reach in ((-.031,.241,15,.39),(-.245,-.151,9,.26),(.265,.056,12,.36),
                         (-.185,-.466,8,.26),(.088,-.564,10,.27),(-.038,-.25,11,.32)):
    theta = np.arctan2(z-cz,x-cx)
    r = np.hypot(z-cz,x-cx)
    # Keep pressure surfaces smooth. Creases gather on the way to a seam,
    # losing their sharp edges before they converge on the contact point.
    phase = theta*count+np.cos(5*theta+cx*11)+.67*np.sin(9*theta-cz*17)
    curvature = r*(6*np.sin(theta*3+cz*13)+2)+wrinkle*73
    folds = np.sin(phase+curvature)
    strength = .66+.23*np.sin(theta*7+9*r)+.21*np.cos(theta*13-18*r)
    gap = .19 if cz>.2 else .072
    taper = np.clip((r-gap)/.074,0,1)*bell(r/reach)
    wrinkle += .010*strength*taper*bell(folds/(.23+.18*strength))

del phase, curvature, folds, strength, taper, theta, r

# Blur through downsampling, avoiding sharp discontinuities at silhouette seams.
def blur(m,k):
    return np.asarray(Image.fromarray(m.astype('f',copy=False)).resize((w//k,h//k),Image.Resampling.BILINEAR).resize((w,h),Image.Resampling.BICUBIC))
surface = blur(shape,12)+blur(detail,4)+wrinkle*np.clip(1.10-shape*6,.12,1)
del shape, detail, wrinkle
coarse = Image.fromarray(surface).resize((35,57),Image.Resampling.BILINEAR)
if review:
    root = root.parents[2]/'artifacts'/'cryoposes'/'Classic'
    root.mkdir(parents=True, exist_ok=True)
np.savetxt(root/'relief.txt',np.asarray(coarse),fmt='%.5f')
residual = surface-np.asarray(coarse.resize((w,h),Image.Resampling.BICUBIC))
occlusion = np.clip(13*(blur(surface,32)-surface)+shade,0,.91)
noise = field(280,430,(w,h))
color = np.array([173,188,201])*(1-occlusion+.04*noise+.034*field(35,61,(w,h)))[...,None]
pack((1024,0),color,residual*649,101+12*noise+27*occlusion,178-57*occlusion,255-185*occlusion,46*(1-occlusion))
for name,atlas in maps.items():
    atlas.save(root/f'CNN_{name}.png')
