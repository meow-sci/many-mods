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
# Mottled panel lacquer. Keep the registration paint and the deep embossed seams clean.
for cx in (1024,3072):
    for row,radius in enumerate((276,349,420,495,579,657,742,825,900,956)):
        for k in range(24 if radius<520 else 48):
            span=15 if radius<520 else 7.5
            t=span*k
            if cx==1024 and 48<t<132 and 360<radius<720: continue
            if cx==3072 and (radius<510 or radius==657):continue
            if random.random()<.24:
                val=random.choice([-9,-5,6,9])
                ring(cx,1024,radius+random.randrange(2,24),tuple(v+val for v in hull),random.randrange(3,17),t+.33,t+span-.4)
# Smooth the fine circular joints shared by the bridge and inner saucer.
# Coverage in image space prevents stairs on the curved close-up.
for ix in range(-282,283):
    for iy in range(-282,283):
        x,y=ix+.5,iy+.5
        radius=hypot(x,y)
        if radius>282:continue
        seam_dist=min(abs(radius-r) for r in (144,195,237))
        if radius>195:
            seam_dist=min(seam_dist,radius*abs(remainder(atan2(y,x),pi/12)))
        shade=-25*exp(-.5*(seam_dist/.56)**2)+6*exp(-.5*((seam_dist-1.28)/.6)**2)
        a.putpixel((1024+ix,1024+iy),tuple(round(v+shade) for v in hull))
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
for sz,amp in [(375,2)]:
    n=noise(sz,amp);a=C.add(a,I.merge('RGB',(n,n,n)),offset=-128)
orm=I.new('RGB',a.size,(255,139,29))
orm=I.merge("RGB",(orm.getchannel(0),C.add(noise(87,11),a.getchannel(1).point(lambda x:101+.2*x),offset=-128),orm.getchannel(2)))
em=I.new('RGB',a.size)
# Project the luminous cores into the diffuser atlas. UV disk radius = 332 px.
# The scalar KSA mask carries the hot cores. RGB emission tints the Blender diffuser.
lamps=[(0,0,1.0)]+[(.571*sin(k*tau/5),-.571*cos(k*tau/5),gain) for k,gain in enumerate([.98,.91,.94,.88,.97])]
for j in range(-350,351):
    for i in range(-350,351):
        u,v=i/332,j/332
        r=hypot(u,v)
        if r>1.045:continue
        angle=atan2(v,u)
        w=sqrt(max(0,1-r*r))
        core=mist=0
        for x,y,amp in lamps:
            ds=(u-x)**2+(v-y)**2+.70*(w-sqrt(1-x*x-y*y))**2
            core+=amp*exp(-ds/.017)
            mist+=amp*exp(-ds/.081)
        flare=.5+.5*cos(10*angle+.47*r)
        vane=flare**3*exp(-((r-.65)/.3)**2)
        red=135+36*w+35*mist+27*core+13*vane
        green=22+14*w+31*mist+133*core+10*vane
        blue=11+5*w+13*mist+117*core
        p=2840+i,2430+j
        rgb=lambda *values: tuple(min(255,max(0,round(val))) for val in values)
        a.putpixel(p,rgb(red,green,blue))
        em.putpixel(p,rgb(37+17*w+39*mist+172*core+6*vane,8+17*mist+213*core,4+8*mist+181*core))
        orm.putpixel(p,(255,131,5))
# Inboard reactor perforations. The hole pattern is baked into the metal strip.
for row in range(4):
    for k in range(82):
        x=3264+9.6*k;y=2110+10*row
        d=D.Draw(a)
        d.ellipse((x-3.4,y-2.7,x+3.4,y+4.4),fill=(213,216,211))
        d.ellipse((x-3.4,y-3.5,x+3.4,y+3.1),fill=(27,31,32))
        D.Draw(orm).ellipse((x-3.4,y-3.5,x+3.4,y+3.1),fill=(65,203,20))
# Reserve an independent, unmarked longitudinal strip for the reactor side.
for x in range(3230,4075,75):
    D.Draw(a).line([(x,2180),(x,2390)],fill=(163,172,163),width=1)
for y in (2216,2266,2316,2366):
    D.Draw(a).line([(3220,y),(4075,y)],fill=(166,172,161),width=1)
# Inspection border following the curvature of the ventral skin.
D.Draw(a).rectangle((768,3664,1219,3736),outline=(169,49,41),width=2)

# Palette fields share the atlas with the unwraps.
swatches=dict(
    paint=('BBC2BA',140,23),light=('D1D4C9',143,27),jade=('9EADA1',155,26),grey=('879590',139,40),
    slate=('626D70',129,77),dark=('343D40',135,64),black=('1B2024',145,42),nickel=('ADB0AC',102,140),
    copper=('C17B54',100,153),bronze=('744731',125,136),brass=('D29B5F',101,134),red=('AC2424',139,24),
    yellow=('96673F',110,108),glass=('444E4E',84,99),warm=('FFDEAC',78,9,'FFE7C2'),dim=('B1A98B',84,18,'936F48'),
    ruby=('981E14',52,1,'540605'),green=('086C54',49,1,'155C37'),porcelain=('E1DFCF',91,32),ice=('D2EDFF',74,6,'D9F0FF'),
    steel=('717B7F',101,135),rim=('B2BBB1',157,19),blue=('62777E',135,78),rust=('8D4A36',137,91),
    hot=('FFE8D0',110,0,'FFF2E0'),lining=('6A2118',125,57,'5B1207'))
for j,(key,(col,gloss,metal,*e)) in enumerate(swatches.items()):
    x=2500+(j%6)*255 if j<24 else 3270+(j-24)*255;y=2830+(j//6)*300 if j<24 else 2480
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
# Pigment density, warm/cool clouds and microscopic changes in sheen.
# Apply to the full painted atlas, including the identification marks and metal fields.
# Value changes scale with pigment reflectance, leaving dark markings legible.
def vary(channel,grain):
    weight=channel.point(lambda x:min(255,1.55*x+28))
    plus=C.multiply(weight,grain.point(lambda x:max(0,x-128)))
    minus=C.multiply(weight,grain.point(lambda x:max(0,128-x)))
    return C.subtract(C.add(channel,plus),minus)
def fractal(octaves):
    f=I.new('L',(S,S),128)
    for freq,amp in octaves:
        f=C.add(f,noise(freq,amp),offset=-128)
    return f
density=fractal([(24,5),(51,5),(99,5),(214,4),(490,3),(1200,2),(4096,3)])
tint=fractal([(31,2.25),(89,1.55),(191,1.1)])
warm=C.add(density,tint,offset=-128)
cool=C.subtract(density,tint,offset=128)
a=I.merge('RGB',[vary(x,y) for x,y in zip(a.split(),(warm,density,cool))])
sheen=fractal([(30,14),(92,11),(270,8),(904,5),(3900,4)])
ao,rough,metal=orm.split()
orm=I.merge('RGB',(ao,C.add(rough,sheen,offset=-128),metal))
# Moulded optical glass. Four isolated fields provide the opaque Beam
# approximation with the tint, internal Fresnel ridges and reflected light.
# These sit outside the enamel fields to keep grain off polished optics.
for kind,(ox,oy) in enumerate([(3852,2515),(4006,2515),(3852,2711),(4006,2711)]):
    for iy in range(-88,89):
        for ix in range(-71,72):
            u,v=ix/62,iy/76
            p=(ox+ix,oy+iy)
            if kind<2:
                r=hypot(u,v)
                t=atan2(v,u)
                # Light from the recessed capsule passes through annular prisms.
                peak=exp(-((r-.50)/.19)**2)
                glint=(.5+.5*sin(t*32+1.4*r))**5
                rays=(.5+.5*cos(55*r))**3
                centre=exp(-(r/.26)**2)
                band=exp(-((r-.872)/.034)**2)
                g=(.365+.24*peak+.084*glint+.085*rays+.52*centre+.35*band+.11*sin(22*r+cos(3*t)))
                g*=1-.53*min(1,max(0,(r-.885)/.12))
                if kind==0:
                    base=rgb(5+15*g+36*centre,131*g+44*centre,94*g+33*centre)
                    glow=rgb(12+12*g+14*peak+50*centre,88*g+65*centre,46*g+35*centre)
                else:
                    base=rgb(160*g+17*centre,16*g+25*centre,10*g+12*centre)
                    glow=rgb(27+21*g+19*peak+69*centre,7*g+19*centre,5*g+7*centre)
                rough=30+9*rays
            elif kind==2:
                edge=max(abs(u),abs(v))
                g=(.54+.25*(.5+.5*cos(pi*u*12))**2+.27*(1-edge)+.055*cos(v*7)+.068*cos(u*3.7+v*6))
                if edge>.89:g*=.45
                base=rgb(167*g,86*g,33*g)
                glow=rgb(50*g+32*exp(-v*v*8),29*g,6*g)
                rough=31
            else:
                r=hypot(u,v)
                g=min(1,max(0,(1.02-r)*3.9))
                base=rgb(83+55*g,84+50*g,79+46*g)
                glow=rgb(27+85*g,19+79*g,12+68*g)
                rough=78
            a.putpixel(p,base)
            orm.putpixel(p,(255,int(rough),0))
            em.putpixel(p,glow)
# Brushed stock, stippled oxide and rubbed edges. Unwrap local +U along
# rolling direction for extrusions, and around the spindle for turned parts.
normal=I.new('RGB',(S,S),(128,128,255))
size=(243,284)
def micro(w,h,amp):
    patch=I.frombytes('L',(w,h),random.randbytes(w*h))
    return patch.resize(size,I.Resampling.BICUBIC).point(lambda x:128+(x-128)*amp/128)
def plus(x,y):return C.add(x,y,offset=-128)
def scaled_noise(x,amt):return x.point(lambda v:128+amt*(v-128))
def center_edge():
    g=I.new('L',size,128)
    draw=D.Draw(g)
    for i in range(26):
        # Slightly bright work-polished lips, darker accumulated oxide just inside.
        v=128+31*exp(-((i-9)/3.1)**2)-13*exp(-((i-16)/5.7)**2)
        draw.rectangle((i,i,242-i,283-i),outline=int(v))
    return g
for index,key in enumerate(swatches):
    if key not in ('slate','dark','black','nickel','copper','bronze','brass','yellow','steel','blue','rust','grey','jade','rim','light','paint'):continue
    x0=2500+index%6*255;y0=2830+index//6*300
    region=(x0,y0,x0+243,y0+284)
    bare=key not in ('grey','jade','paint','light','rim')
    if not bare:continue
    power=.47
    # Broken lathe lines with several streak lengths and irregular spacing.
    brush=plus(plus(micro(5,284,5),micro(16,266,8)),micro(47,171,6))
    mottles=plus(plus(micro(7,9,12),micro(26,31,11)),micro(72,71,6))
    grain=micro(243,284,10)
    flaws=I.new('L',size,128)
    pen=D.Draw(flaws)
    for j in range(68):
        x=random.randrange(243);y=random.randrange(284)
        le=random.triangular(1,32,4);slope=random.gauss(0,.13)
        if j%5==0:slope=random.gauss(0,.85)
        pen.line((x,y+1,x+le,y+le*slope+1),fill=random.randint(89,119))
        pen.line((x,y,x+le,y+le*slope),fill=random.randint(140,182))
    for j in range(220):
        x=random.randrange(243);y=random.randrange(284)
        pen.point((x,y),random.randrange(68,188))
    wear=plus(center_edge(),micro(37,38,7))
    baked=plus(plus(plus(scaled_noise(brush,.38),mottles),grain),plus(wear,flaws))
    pigment=a.crop(region)
    # Dark anodized finishes carry finer, less reflective scuffs.
    change=scaled_noise(baked,power*(.52 if key in ('black','dark','bronze') else .74))
    a.paste(I.merge('RGB',[plus(ch,change) for ch in pigment.split()]),region)
    ao,roughness,metallic=orm.crop(region).split()
    oxidation=plus(plus(mottles,brush),scaled_noise(flaws,1.3))
    sheen=C.subtract(plus(roughness,scaled_noise(oxidation,1.01*power)),scaled_noise(wear,1.1*power),offset=128)
    orm.paste(I.merge('RGB',(ao,sheen.point(lambda v:max(50,min(210,v))),plus(metallic,scaled_noise(wear,.53*power)))),region)
    h=scaled_noise(plus(plus(brush,scaled_noise(grain,.62)),scaled_noise(flaws,1.1)),power)
    du=C.subtract(C.offset(h,1,0),C.offset(h,-1,0),scale=3.25,offset=128)
    dv=C.subtract(C.offset(h,0,-1),C.offset(h,0,1),scale=3.25,offset=128)
    normal.paste(I.merge('RGB',(du,dv,I.new('L',size,254))),region)

for im,name in [(normal,'Normal'),(a,'Diffuse'),(orm,'ORM'),(em,'Emissive')]:
    im.save(out/f'TW1701_{name}.png',compress_level=5)
