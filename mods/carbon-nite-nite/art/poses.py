"""Bake four review sculpts into artifacts. Units are metres in the glass plane."""
from pathlib import Path
import sys

import numpy as np
from PIL import Image
from suit_boot import press_boot
from foil_paw import press_paw
from foil_face import press_eye, press_mouth

out = Path(__file__).resolve().parents[3]/'artifacts'/'cryoposes'
out.mkdir(parents=True, exist_ok=True)

# Head (centre, roll, yaw), torso (centre, lean), left and right paw contacts
# (wrist, angle, pressure, size), feet (contact, angle, pressure).
poses = {
    'Reach': (
        (.072,.219,-.245,-.31), (.043,-.173,.10),
        [(-.276,.337,.22,.203,1.04), (.264,-.221,-.87,.147,.91)],
        [(-.218,-.406,-.68,.164),(.139,-.571,.21,.105)]),
    'Brace': (
        (-.033,.292,.089,-.13), (-.048,-.134,-.25),
        [(-.272,.059,.42,.199,1.05), (.271,.183,-.36,.184,1.03)],
        [(-.185,-.554,-.15,.117),(.176,-.331,.83,.176)]),
    'Catnap': (
        (.029,.159,-.54,.10), (-.05,-.139,.58),
        [(-.225,.014,.61,.21,1.07),(-.023,-.102,.81,.196,1.0)],
        [(-.043,-.399,.32,.128),(.135,-.299,1.04,.135)]),
    'Flip': (
        (-.062,.196,.296,.34), (.028,-.18,.26),
        [(-.269,-.132,1.19,.157,.90),(.272,.16,-.31,.192,1.03)],
        [(-.147,-.527,-.53,.116),(.245,-.455,.61,.176)])
}

name = sys.argv[1]
skull, torso, arms, feet = poses[name]
rng = np.random.default_rng(117 + list(poses).index(name))
root = out/name
root.mkdir(exist_ok=True)

def field(a,b,size):
    return np.asarray(Image.fromarray(rng.normal(size=(b,a)).astype('f')).resize(size, Image.Resampling.BICUBIC))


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


def segment(a,b,radius):
    dx,dz = b[0]-a[0], b[1]-a[1]
    t = np.clip(((x-a[0])*dx+(z-a[1])*dz)/(dx*dx+dz*dz),0,1)
    return np.hypot(x-a[0]-dx*t,z-a[1]-dz*t)/radius


spine = frame(*torso)
body = oval(spine,.015*np.sin(14*spine[1]),0,.183,.296)
shape = (.122+.10*spine[0])*dome(body)
detail = .01*ridge(body,.08)
shade = .21*ridge(body,.10)
for side,(fx,fz,roll,pressure) in zip((-1,1),feet):
    leg = segment((torso[0]+side*.064,torso[1]-.116),(fx,fz),.079)
    foot = frame(fx,fz,roll)
    boot,trim,shadow = press_boot(foot,side,pressure)
    shape = np.maximum.reduce([shape,pressure*.71*dome(leg),boot])
    detail += trim
    shade += shadow

hx,hz = frame(*skull[:3])
head = np.hypot(hx/.283,hz/.235)
cap = dome(head)
shape = np.maximum(shape,.173*cap)
yaw = skull[3]
face = (hx*np.cos(yaw)+.283*cap*np.sin(yaw), hz)
ears = ((-1,.327,.28,.115),(1,.303,.41,.09))
if name == 'Catnap':
    ears = ((-1,.267,.76,.093),(1,.29,.49,.099))
for side,tip,lean,depth in ears:
    height = (hz-.14)/(tip-.14)
    ear = np.maximum(abs(side*hx-.177-lean*(hz-.14))/.132+height,-height*2)
    shape = np.maximum(shape,depth*dome(ear))
    detail += .013*ridge(ear,.17)
    shade += .27*ridge(ear,.24)

    dx = side*face[0]-.117
    if name=='Catnap' or (name=='Reach' and side==-1):
        lid = oval(face,side*.112,.035+5.5*dx*dx-.06*dx,.079,.015)
        detail += .009*bell(oval(face,side*.112,.045,.081,.048))-.011*bell(lid)
        shade += .70*bell(lid)
    else:
        eye = oval(face,side*.119,.044+.009*side,.078,.078)
        brow = oval(face,side*.119,.144+.008*side-.35*dx,.065,.012)
        press_eye(eye,brow,detail,shade)
    muzzle = oval(face,side*.044,-.058,.048,.034)
    detail += .021*bell(muzzle)
    for j in range(3):
        line = -.064-.024*j+(.27-.24*j)*(side*face[0]-.17)
        whisker = oval(face,side*.169,line,.049,.005)
        detail -= .005*bell(whisker)
        shade += .42*bell(whisker)
nose = oval(face,-.009,-.013,.042,.024)
detail += .033*bell(nose)
shade += .83*bell(nose)
if name=='Catnap':
    mouth = oval(face,0,-.078+4*(abs(face[0])-.045)**2,.094,.013)
    detail -= .011*bell(mouth)
    shade += .51*bell(mouth)
else:
    width,height = {'Reach':(.092,.052),'Brace':(.051,.072),'Flip':(.076,.088)}[name]
    mouth = oval(face,.003+.16*(hz+.134),-.126+.87*face[0]**2,width,height)
    press_mouth(mouth,detail,shade)

for side,(wx,wz,roll,push,scale) in zip((-1,1),arms):
    shoulder = (torso[0]+side*.109,torso[1]+.104)
    elbow = ((shoulder[0]+wx)*.5+.047*side,(shoulder[1]+wz)*.5-.065)
    if name == 'Catnap':
        # Fold both arms up over the chest and let the paws overlap the chin.
        shoulder = (-.154,-.081) if side < 0 else (.107,-.092)
        elbow = (-.27,-.191) if side < 0 else (.173,-.208)
        radius, height = .085, .83*push
    else:
        radius, height = .073, .66*push
    sleeve = np.minimum(segment(shoulder,elbow,.081),segment(elbow,(wx,wz),radius))
    shape = np.maximum(shape,height*dome(sleeve))
    if name == 'Catnap':
        shade += .28*ridge(sleeve,.14)
        detail += .009*ridge(sleeve,.14)

    px,pz = frame(wx,wz,roll)
    press_paw(px,pz,scale,push,shape,detail,shade)

# Tension lines follow the individual pressure points, including the hip.
wrinkle = field(21,36,(w,h))*.002+field(70,112,(w,h))*.00063
centers = [(*skull[:2],15,.39),(*torso[:2],11,.31)]
centers += [(a,b,10,.30) for a,b,*_ in arms+feet]
for cx,cz,count,reach in centers:
    theta = np.arctan2(z-cz,x-cx)
    r = np.hypot(z-cz,x-cx)
    # Keep pressure surfaces smooth. Creases gather on the way to a seam,
    # losing their sharp edges before they converge on the contact point.
    phase = theta*count+np.cos(5*theta+cx*11)+.67*np.sin(9*theta-cz*17)
    curvature = r*(6*np.sin(theta*3+cz*13)+2)+wrinkle*73
    folds = np.sin(phase+curvature)
    strength = .66+.23*np.sin(theta*7+9*r)+.21*np.cos(theta*13-18*r)
    gap = .238 if count==15 else .072
    taper = np.clip((r-gap)/.074,0,1)*bell(r/reach)
    wrinkle += .010*strength*taper*bell(folds/(.23+.18*strength))

del phase, curvature, folds, strength, taper, theta, r

# Blur through downsampling, avoiding sharp discontinuities at silhouette seams.
def blur(m,k):
    return np.asarray(Image.fromarray(m.astype('f',copy=False)).resize((w//k,h//k),Image.Resampling.BILINEAR).resize((w,h),Image.Resampling.BICUBIC))
surface = blur(shape,12)+blur(detail,4)+wrinkle*np.clip(1.10-shape*6,.12,1)
del shape, detail, wrinkle
coarse = Image.fromarray(surface).resize((35,57),Image.Resampling.BILINEAR)
np.savetxt(root/'relief.txt',np.asarray(coarse),fmt='%.5f')
residual = surface-np.asarray(coarse.resize((w,h),Image.Resampling.BICUBIC))
occlusion = np.clip(13*(blur(surface,32)-surface)+shade,0,.91)
noise = field(280,430,(w,h))
color = np.array([173,188,201])*(1-occlusion+.04*noise+.034*field(35,61,(w,h)))[...,None]
dy,dx = np.gradient(residual*649)
nz = 127/np.sqrt(1+dx*dx+dy*dy)
def save_channel(key, pixels):
    Image.fromarray(np.clip(pixels,0,255).astype('uint8')).save(root/f'{name}_{key}.png',compress_level=2)

# Stream one full-size channel at a time rather than retaining four arrays.
save_channel("Diffuse", color)
del color
save_channel("Normal", np.stack((128-dx*nz,128+dy*nz,128+nz),-1))
del dx, dy, nz
save_channel("ORM", np.stack((255-185*occlusion,101+12*noise+27*occlusion,178-57*occlusion),-1))
save_channel("Emissive", np.broadcast_to((46*(1-occlusion))[...,None],(h,w,3)))
print(name, 'relief', round(float(np.max(np.asarray(coarse))),3), 'm')
