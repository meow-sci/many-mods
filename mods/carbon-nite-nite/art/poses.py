"""Bake four review sculpts into artifacts. Units are metres in the glass plane."""
from pathlib import Path
import sys

import numpy as np
from PIL import Image
from suit_boot import press_boot

out = Path(__file__).resolve().parents[3]/'artifacts'/'cryoposes'
out.mkdir(parents=True, exist_ok=True)

# Head (centre, roll, yaw), torso (centre, lean), left and right paw contacts
# (wrist, angle, pressure, size), feet (contact, angle, pressure), tail arc.
poses = {
    'Reach': (
        (.072,.219,-.245,-.31), (.043,-.173,.10),
        [(-.276,.337,.22,.203,1.04), (.264,-.221,-.87,.147,.91)],
        [(-.218,-.406,-.68,.164),(.139,-.571,.21,.105)],
        [(.102,-.29),(.365,-.55),(.332,-.374)]),
    'Brace': (
        (-.033,.292,.089,-.13), (-.048,-.134,-.25),
        [(-.272,.059,.42,.199,1.05), (.271,.183,-.36,.184,1.03)],
        [(-.185,-.554,-.15,.117),(.176,-.331,.83,.176)],
        [(-.102,-.28),(-.356,-.417),(-.316,-.149)]),
    'Catnap': (
        (.029,.159,-.54,.10), (-.05,-.139,.58),
        [(-.191,.008,.93,.157,.86),(-.039,-.08,1.21,.142,.82)],
        [(-.043,-.399,.32,.128),(.135,-.299,1.04,.135)],
        [(-.136,-.268),(-.015,-.666),(.273,-.42),(.28,-.12)]),
    'Flip': (
        (-.062,.196,.296,.34), (.028,-.18,.26),
        [(-.269,-.132,1.19,.157,.90),(.272,.16,-.31,.192,1.03)],
        [(-.147,-.527,-.53,.116),(.245,-.455,.61,.176)],
        [(.014,-.32),(-.024,-.53),(-.31,-.338),(-.273,-.214)])
}

name = sys.argv[1]
skull, torso, arms, feet, tail = poses[name]
rng = np.random.default_rng(117 + list(poses).index(name))
root = out/name
root.mkdir(exist_ok=True)

def field(a,b,size):
    return np.asarray(Image.fromarray(rng.normal(size=(b,a)).astype('f')).resize(size, Image.Resampling.BICUBIC))


w,h = 1024,2048
v,u = np.indices((h,w),dtype='f')
z = (.5-v/(h-1))*1.5
x = (u/(w-1)-.5)*.94


if name == 'Flip':
    x, z = -x, -z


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


# Draw the tail as a tapering smooth curve with a curled tip.
t = np.linspace(0,1,18,dtype='f')[:,None,None]
points = np.asarray(tail,dtype='f')[None,:,:]
while points.shape[1]>1:
    points = points[:,:-1]*(1-t)+points[:,1:]*t
tail_distance = np.full_like(x,10)
for i,(a,b) in enumerate(zip(points[:,0],points[1:,0])):
    np.minimum(tail_distance,segment(a,b,.054-.00075*i),out=tail_distance)
spine = frame(*torso)
body = oval(spine,.015*np.sin(14*spine[1]),0,.183,.296)
shape = np.maximum(.078*dome(tail_distance),(.122+.10*spine[0])*dome(body))
detail = .01*ridge(body,.08)+.007*ridge(tail_distance,.19)
shade = .21*ridge(body,.10)+.22*ridge(tail_distance,.2)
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
        lid = oval(face,side*.112,.035+5.5*dx*dx-.06*dx,.079,.011)
        detail += .009*bell(oval(face,side*.112,.045,.081,.048))-.014*bell(lid)
        shade += 1.55*bell(lid)
    else:
        eye = oval(face,side*.119,.044+.009*side,.077,.080+.005*side)
        pupil = oval(face,side*.119-.057*yaw,.055+.01*side,.021,.042)
        brow = oval(face,side*.119,.144+.008*side-.35*dx,.065,.012)
        detail += .032*bell(eye)-.014*ridge(eye)+.016*bell(brow)-.023*bell(pupil)
        shade += .61*ridge(eye,.19)+1.68*bell(pupil)
    muzzle = oval(face,side*.044,-.058,.048,.034)
    detail += .021*bell(muzzle)
    for j in range(3):
        line = -.064-.024*j+(.27-.24*j)*(side*face[0]-.17)
        whisker = oval(face,side*.169,line,.049,.005)
        detail -= .005*bell(whisker)
        shade += .42*bell(whisker)
nose = oval(face,-.009,-.013,.042,.024)
if name=='Catnap':
    mouth = oval(face,0,-.078+4*(abs(face[0])-.045)**2,.094,.009)
    detail += .033*bell(nose)-.014*bell(mouth)
    shade += .88*bell(nose)+1.4*bell(mouth)
else:
    width,height = {'Reach':(.092,.052),'Brace':(.051,.072),'Flip':(.076,.088)}[name]
    mouth = oval(face,.003+.16*(hz+.134),-.126+.87*face[0]**2,width,height)
    detail += .033*bell(nose)+.018*ridge(mouth,.16)-.058*bell(mouth*1.35)
    shade += .83*bell(nose)+1.4*bell(mouth**2*1.25)

for side,(wx,wz,roll,push,scale) in zip((-1,1),arms):
    shoulder = (torso[0]+side*.109,torso[1]+.104)
    elbow = ((shoulder[0]+wx)*.5+.047*side,(shoulder[1]+wz)*.5-.065)
    sleeve = np.minimum(segment(shoulder,elbow,.081),segment(elbow,(wx,wz),.073))
    px,pz = frame(wx,wz,roll)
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
    gap = .19 if count==15 else .072
    taper = np.clip((r-gap)/.074,0,1)*bell(r/reach)
    wrinkle += .010*strength*taper*bell(folds/(.23+.18*strength))

# Blur through downsampling, avoiding sharp discontinuities at silhouette seams.
def blur(m,k):
    return np.asarray(Image.fromarray(m.astype('f')).resize((w//k,h//k),Image.Resampling.BILINEAR).resize((w,h),Image.Resampling.BICUBIC))
surface = blur(shape,12)+blur(detail,4)+wrinkle*np.clip(1.10-shape*6,.12,1)
coarse = Image.fromarray(surface).resize((35,57),Image.Resampling.BILINEAR)
np.savetxt(root/'relief.txt',np.asarray(coarse),fmt='%.5f')
residual = surface-np.asarray(coarse.resize((w,h),Image.Resampling.BICUBIC))
occlusion = np.clip(13*(blur(surface,32)-surface)+shade,0,.91)
noise = field(280,430,(w,h))
color = np.array([173,188,201])*(1-occlusion+.04*noise+.034*field(35,61,(w,h)))[...,None]
dy,dx = np.gradient(residual*649)
nz = 127/np.sqrt(1+dx*dx+dy*dy)
channels = dict(Diffuse=color,Normal=np.stack((128-dx*nz,128+dy*nz,128+nz),-1),
                ORM=np.stack((255-185*occlusion,101+12*noise+27*occlusion,178-57*occlusion),-1),
                Emissive=np.repeat((46*(1-occlusion))[...,None],3,axis=2))
for key, pixels in channels.items():
    Image.fromarray(np.clip(pixels,0,255).astype('uint8')).save(root/f'{name}_{key}.png',compress_level=2)
print(name, 'relief', round(float(np.max(np.asarray(coarse))),3), 'm')
