"""Paint masters for the NCC-1701. Run with Python and Pillow. Coordinates in atlas pixels."""
from PIL import Image as I,ImageDraw as D,ImageFont,ImageChops as C,ImageFilter as F
from math import *
from pathlib import Path
import random
random.seed(1701)
out=Path(__file__).resolve().parent/'textures'
out.mkdir(exist_ok=True)
S=4096
hull=(183,190,181)
ink=(34,37,39)
red=(166,30,36)
gold=(255,187,49)
seam=(138,148,142)
a=I.new('RGB',(S,S),hull)
d=D.Draw(a)
def line(xy,c=seam,w=1): d.line(xy,c,w)
def ring(x,y,r,c=seam,w=1,start=0,end=360):
    d.arc((x-r,y-r,x+r,y+r),start,end,c,w)
def pos(x,y,r,t): return x+r*sin(radians(t)), y+r*cos(radians(t))
def text(s,w,h,color=ink):
    font=ImageFont.truetype('arialbd.ttf',h*3)
    im=I.new('RGBA',(h*4*len(s),h*5))
    D.Draw(im).text((0,0),s,font=font,fill=color)
    return im.crop(im.getbbox()).resize((w,h),I.Resampling.LANCZOS)
def place(im,x,y,ang=0):
    if ang: im=im.rotate(ang,resample=I.Resampling.BICUBIC,expand=True)
    a.paste(im,(round(x-im.width/2),round(y-im.height/2)),im)
letters={
'N':[(0,1),(0,0),(.19,0),(.8,.63),(.8,0),(1,0),(1,1),(.82,1),(.2,.36),(.2,1)],
'C':[(1,.28),(.79,.28),(.79,.21),(.7,.145),(.3,.145),(.21,.21),(.21,.79),(.3,.855),(.7,.855),(.79,.79),(.79,.72),(1,.72),(1,.84),(.77,1),(.23,1),(0,.84),(0,.16),(.23,0),(.77,0),(1,.16)],
'-':[(.16,.43),(.84,.43),(.84,.57),(.16,.57)],
'1':[(.23,.12),(.45,0),(.65,0),(.65,1),(.43,1),(.43,.19),(.23,.28)],
'7':[(0,0),(1,0),(1,.14),(.44,1),(.2,1),(.75,.145),(0,.145)],
'0':[(0,.16),(.23,0),(.77,0),(1,.16),(1,.84),(.77,1),(.23,1),(0,.84)]}
def letter(ch,w,h):
    im=I.new('RGBA',(w*3+2,h*3+2))
    g=D.Draw(im)
    g.polygon([(x*w*3,y*h*3) for x,y in letters[ch]],ink)
    if ch=='0':g.polygon([(x*w*3,y*h*3) for x,y in [(.21,.21),(.3,.145),(.7,.145),(.79,.21),(.79,.79),(.7,.855),(.3,.855),(.21,.79)]],(0,0,0,0))
    return im.resize((w,h),I.Resampling.LANCZOS)
for x in (1024,3072):
    y=1024
    for r in [144,195,237,313,381,457,538,618,699,779,864,939,982]:
        ring(x,y,r,(151,159,152))
        ring(x,y,r+1,(202,207,196))
        for j in range(24):
            alpha=random.randrange(6,24)
            ring(x,y,r-2,tuple(k+random.randint(-5,5) for k in hull),alpha,j*15+1,j*15+14)
    for j in range(48):
        t=j*7.5
        line([pos(x,y,195 if j%2==0 else 538,t),pos(x,y,987,t)],(161,170,163))
        for r in (381,618,864):
            if random.random()<.46: ring(x,y,r-6,(141,150,144),2,90-t,91-t)
    for j in range(230):
        t=random.random()*360;r=random.randrange(390,969)
        ring(x,y,r,(158,165,157),1, t,t+random.random()*2.8)
    for t in (48,-48,132,-132):
        for r in (836,842,848):
            ring(x,y,r,(116,126,124),2,90-t-1.7,90-t+1.7)
    for t in (90,-90):
        for k in [-1,1]:
            ring(x,y,947,red,4,90+t+17*k-4,90+t+17*k+4)
# Registry follows the curved baseline. Port to viewer right when seen from ahead.
for ch,t in zip('NCC-1701',[-31,-21,-11,-2,5.5,13.6,23.2,31]):
    place(letter(ch,66,119),*pos(1024,1024,626,t),t)
s='U.S.S. ENTERPRISE'
weights=[.36 if c=='.' else .52 if c==' ' else .42 if c=='I' else 1 for c in s]
acc=-sum(weights)/2
for ch,w in zip(s,weights):
    t=(acc+w/2)*4.23;acc+=w
    if ch!=' ':
        h=8 if ch=='.' else 41
        place(text(ch,int(w*30),h),*pos(1024,1024,430+(41-h)/2,t),t)
for sign in [-1,1]:
    for j,c in enumerate('NCC-1701'):
        t=sign*90+(j-3.5)*4.5
        place(letter(c,32,54),*pos(3072,1024,631,t),t)
    for r in (338,347,388,394,455):ring(3072,1024,r,(106,105,88),2)
    for t in [42,138,222,318]:
        d.polygon([pos(3072,1024,r,t+k) for r,k in [(459,-4),(790,-1.4),(790,1.4),(459,4)]],(158,168,161),outline=(99,108,101),width=2)
# Longitudinal UVs run from fore to aft with top seam.
for y0,y1 in [(2072,3302),(3350,4050)]:
    for j in range(24):
        x=24+j*100
        line([(x,y0),(x,y1)],(145,155,149) if j%4==0 else (166,174,165))
        line([(x+1,y0),(x+1,y1)],(199,203,192))
    for j in range(17):
        y=y0+(y1-y0)*j/16
        line([(24,y),(2424,y)],(158,168,160))
    for j in range(82):
        x=random.randint(36,2310); y=random.randint(y0+12,y1-24)
        d.rectangle((x,y,x+random.randint(8,65),y+random.randint(4,18)),outline=(166,175,164))
    for side in (1,-1):
        cy=y0+(y1-y0)*(.25 if side==1 else .75)
        def poly(points,c):d.polygon([(x if y0==3350 else 380+(x-221)*.807,cy+side*y*(.81 if y0==3350 else .62)) for x,y in points],c)
        if y0==3350:
            poly([(341,-19),(430,-19),(412,19),(365,19)],red)
            poly([(438,-19),(1010,-19),(1010,19),(420,19)],red)
            poly([(1422,-18),(1795,-18),(1812,18),(1422,18)],red)
            for j,c in enumerate('NCC-1701'):
                place(letter(c,30,51),1216+side*(j-3.5)*49,cy,0 if side==1 else 180)
            xx=383;h=29
        else:
            poly([(221,-42),(409,-42),(369,42),(261,42)],red)
            poly([(429,-42),(980,-42),(947,-26),(505,-26),(499,-9),(1452,-9),(1484,9),(495,9),(488,26),(936,26),(954,42),(389,42)],red)
            xx=295;h=62
            for i in range(21):
                line([(158+i*3,cy-30),(158+i*3,cy+30)],(84,89,87),2)
            for xx2,yy,name in [(2050,94,'1837'),(534,133,'1701'),(1758,-77,'302')]:
                place(text(name,24,10),xx2,cy+yy*side,0 if side==1 else 180)
        poly([(xx,-h),(xx+13,-h),(xx+h*.67,0),(xx+13,h),(xx,h),(xx+9,0)],gold)
# Restrained mottling, rubbed edges, uneven lacquer and fine pigment.
def noise(size,amplitude):
    n=I.frombytes('L',(size,size),random.randbytes(size*size))
    return n.resize((S,S),I.Resampling.BICUBIC).point(lambda v:128+(v-128)*amplitude/128)
for sz,amp in [(23,6),(73,4),(480,2),(4096,4)]:
    n=noise(sz,amp);a=C.add(a,I.merge('RGB',(n,n,n)),offset=-128)
orm=I.new('RGB',a.size,(255,139,29))
orm=I.merge("RGB",(orm.getchannel(0),C.add(noise(87,11),a.getchannel(1).point(lambda x:101+.2*x),offset=-128),orm.getchannel(2)))
em=I.new('RGB',a.size)
# Bussard collector. Paint the alternating hot vanes behind the amber outer shell.
for j in range(-350,351):
    for i in range(-350,351):
        r=hypot(i,j)/332
        if r>1.04:continue
        t=atan2(j,i)+.29*r
        blade=(.5+.5*cos(10*t+.28*sin(3*t)))**3*(.83+.17*cos(3*t))*exp(-((r-.58)/.3)**2)
        hot=(.5+.5*sin(5*t+1))**3*blade
        glow=exp(-((r-.49)/.46)**2)
        p=2840+i,2430+j
        a.putpixel(p,(int(107+48*glow+97*blade),int(44+21*glow+49*blade+111*hot),int(30+15*glow+22*blade)))
        em.putpixel(p,(int(8+23*glow+53*blade),int(6+17*glow+47*hot),int(8+18*glow)))
        orm.putpixel(p,(255,73,60))
# Palette fields share the atlas with the unwraps.
swatches=dict(
    paint=('BBC2BA',140,23),light=('D1D4C9',143,27),jade=('9EADA1',155,26),grey=('879590',139,40),
    slate=('626D70',129,77),dark=('343D40',135,64),black=('1B2024',145,42),nickel=('ADB0AC',102,140),
    copper=('C17B54',100,153),bronze=('744731',125,136),brass=('D29B5F',101,134),red=('AC2424',139,24),
    yellow=('E9AD37',109,25),glass=('444E4E',84,99),warm=('FFDEAC',78,9,'FFE7C2'),dim=('B1A98B',84,18,'936F48'),
    ruby=('F01912',80,8,'9D0804'),green=('08CB86',81,10,'078D42'),porcelain=('E1DFCF',91,32),ice=('D2EDFF',74,6,'D9F0FF'),
    steel=('717B7F',101,135),rim=('B2BBB1',157,19),blue=('62777E',135,78),rust=('8D4A36',137,91))
for j,(key,(col,gloss,metal,*e)) in enumerate(swatches.items()):
    x=2500+(j%6)*255;y=2830+(j//6)*300
    rect=(x,y,x+242,y+283)
    D.Draw(a).rectangle(rect,'#'+col)
    D.Draw(orm).rectangle(rect,(255,gloss,metal))
    if e:D.Draw(em).rectangle(rect,'#'+e[0])
import json
(out/'fields.json').write_text(json.dumps(list(swatches),indent=2))
# Calibrate the light paint for direct Sol and the Hable shoulder.
# Keep red and bronze saturation in the pennants and reflector.
scaled=a.point(lambda v: v*.69)
mask=C.subtract(a.getchannel(0),a.getchannel(1)).point(lambda x:min(204,x*3))
a=I.composite(a,scaled,mask)
for im,name in [(a,'Diffuse'),(orm,'ORM'),(em,'Emissive')]:
    im.save(out/f'TW1701_{name}.png',compress_level=5)
