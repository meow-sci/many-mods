"""Packs PNGs tighter without changing a pixel (checked): better row filters and zlib strategies than textures.write_png
tries, about 2 % smaller, minutes per set. Run after the last bake, with a Python that has numpy (Blender brings one):
python art/repack.py "art/textures/OutOfOptions_Rover_*.png"
"""
import sys,zlib,struct,glob,os
import numpy as np
from concurrent.futures import ProcessPoolExecutor
def chunks(b):
    i=8
    while i<len(b):
        n,=struct.unpack('>I',b[i:i+4]); yield b[i+4:i+8],b[i+8:i+8+n]; i+=12+n
def pack(t,d): return struct.pack('>I',len(d))+t+d+struct.pack('>I',zlib.crc32(t+d))
def unfilter(raw,w,h,bpp):
    s=w*bpp; a=np.frombuffer(raw,np.uint8).reshape(h,s+1); out=np.zeros((h,s),np.uint8); prev=np.zeros(s,np.uint8)
    for y in range(h):
        f=a[y,0]; r=a[y,1:]
        if f==0: cur=r.copy()
        elif f==2: cur=r+prev
        elif f==1: cur=np.cumsum(r.reshape(w,bpp),axis=0,dtype=np.uint8).reshape(s)
        else:
            cur=bytearray(s); rb=r.tobytes(); pb=prev.tobytes()
            for x in range(s):
                l=cur[x-bpp] if x>=bpp else 0; u=pb[x]
                if f==3: p=(l+u)//2
                else:
                    c=pb[x-bpp] if x>=bpp else 0; q=l+u-c; pa,pu,pc=abs(q-l),abs(q-u),abs(q-c)
                    p=l if pa<=pu and pa<=pc else u if pu<=pc else c
                cur[x]=(rb[x]+p)&255
            cur=np.frombuffer(bytes(cur),np.uint8).copy()
        out[y]=cur; prev=cur
    return out
def filters(p,bpp):
    h,s=p.shape; q=p.astype(np.int16); L=np.zeros_like(q); L[:,bpp:]=q[:,:-bpp]; U=np.zeros_like(q); U[1:]=q[:-1]; C=np.zeros_like(q); C[1:,bpp:]=q[:-1,:-bpp]
    e=L+U-C; a,b,c=abs(e-L),abs(e-U),abs(e-C); P=np.where((a<=b)&(a<=c),L,np.where(b<=c,U,C))
    return [(q-x).astype(np.uint8) for x in (np.zeros_like(q),L,U,(L+U)//2,P)]
def one(f):
    b=open(f,'rb').read(); cs=list(chunks(b)); ih=cs[0][1]; w,h,bd,ct,_,_,il=struct.unpack('>IIBBBBB',ih)
    if bd!=8 or il: return f,len(b),len(b),'skipped'
    bpp={0:1,2:3,4:2,6:4}[ct]; raw=zlib.decompress(b''.join(d for t,d in cs if t==b'IDAT'))
    px=unfilter(raw,w,h,bpp); F=filters(px,bpp); best=None
    def build(sel):
        o=np.empty((h,px.shape[1]+1),np.uint8); o[:,0]=sel
        for k in range(5): m=sel==k; o[m,1:]=F[k][m]
        return o.tobytes()
    sad=np.stack([np.abs(x.astype(np.int8).astype(np.int16)).sum(1) for x in F]).argmin(0)
    def ent(x):
        r=np.empty(h)
        for y in range(h): n=np.bincount(x[y],minlength=256); n=n[n>0]; r[y]=-(n*np.log2(n/n.sum())).sum()
        return r
    en=np.stack([ent(x) for x in F]).argmin(0)
    for sel in (sad,en,np.full(h,3),np.full(h,4)):
        r=build(sel)
        for st in (zlib.Z_DEFAULT_STRATEGY,zlib.Z_FILTERED):
            c=zlib.compressobj(9,zlib.DEFLATED,15,9,st); z=c.compress(r)+c.flush()
            if best is None or len(z)<len(best[0]): best=(z,r)
    assert (unfilter(zlib.decompress(best[0]),w,h,bpp)==px).all()
    new=b[:8]+b''.join(pack(t,d) for t,d in cs if t not in(b'IDAT',b'IEND'))+pack(b'IDAT',best[0])+pack(b'IEND',b'')
    if len(new)<len(b): open(f,'wb').write(new)
    return f,len(b),min(len(b),len(new)),''
if __name__=='__main__':
    fs=sorted(glob.glob(sys.argv[1])); fs=fs[:int(sys.argv[2])] if len(sys.argv)>2 else fs
    with ProcessPoolExecutor(4) as ex: rs=list(ex.map(one,fs))
    a=sum(r[1] for r in rs); b=sum(r[2] for r in rs); print(len(rs),'files',a,'->',b,f'{100*(a-b)/a:.2f} %')
