"""Points for complex-proving's complex.heights step: 20 proving-ground obstacles from scene.json and the 0, 1/3, 2/3 and end points of each track, with h from art/complex/proving_heights.json (run in mods/pre-game; the scenario holds exact h from proving_terrain.height run in Blender's Python)."""
import json,math,sys
d=json.load(open('art/complex/proving_heights.json'));g=d['grid'];H=g['h']
def h(x,y):
    c=(x-g['x0'])/g['step'];r=(y-g['y0'])/g['step'];c0=int(math.floor(c));r0=int(math.floor(r))
    if c0<0 or r0<0 or c0+1>=g['cols'] or r0+1>=g['rows']: return 0.0
    fc=c-c0;fr=r-r0
    return (H[r0][c0]*(1-fc)+H[r0][c0+1]*fc)*(1-fr)+(H[r0+1][c0]*(1-fc)+H[r0+1][c0+1]*fc)*fr
s=json.load(open('complex/game/Content/scene.json'))
obs=[]
for p in s['props']:
    if p['zone']!='proving' or 'Boulder' not in p['object'] and 'Post' not in p['object'] and 'Tyre' not in p['object']: continue
    pl=p['places']
    for i in range(0,len(pl)//5, max(1,len(pl)//5//3)):
        obs.append((p['object'].split('_')[-1],pl[5*i],pl[5*i+1]))
obs=obs[:20]
pts=[[n,round(x,2),round(y,2),round(h(x,y),4)] for n,x,y in obs]
for name,t in d['tracks'].items():
    for i in [0,len(t)//3,2*len(t)//3,len(t)-1]:
        x,y=t[i];pts.append([name+'-'+str(i),x,y,round(h(x,y),4)])
for f in [('whoop',-306,-300),('climb',-359,-333),('link-top',-342,-333),('summit',-306,-337.5)]:
    pts.append([f[0],f[1],f[2],round(h(f[1],f[2]),4)])
print(json.dumps(pts))
