// node tools/vehicles.mjs from mods/magic-legs. All channels are linear.
import { crc32, deflateSync } from 'node:zlib'
import { writeFileSync } from 'node:fs'

const clamp = x => Math.min(1, Math.max(0,x))
const mix = (a,b,t) => a+(b-a)*t
function smooth(x) { x=clamp(x); return x*x*(3-2*x) }
function grain(x,y,key) {
  let s = Math.imul(x,73856093)^Math.imul(y,19349663)^Math.imul(key,83492791)
  s = Math.imul(s^(s>>>16),0x7feb352d)
  s = Math.imul(s^(s>>>15),0x846ca68b)
  return ((s^(s>>>16))>>>0)/2147483648-1
}
function noise(x,y,k) {
  const i=Math.floor(x), j=Math.floor(y), u=smooth(x-i), v=smooth(y-j)
  return mix(mix(grain(i,j,k),grain(i+1,j,k),u),mix(grain(i,j+1,k),grain(i+1,j+1,k),u),v)
}

function uint(n){const b=Buffer.alloc(4); b.writeUInt32BE(n); return b}
function chunk(id,data){
  const block=Buffer.concat([Buffer.from(id), data])
  return Buffer.concat([uint(data.length),block,uint(crc32(block))])
}
function save(name,rgba,width){
  const height=rgba.length/(4*width)
  const rows=Buffer.alloc(rgba.length+height)
  for(let row=0;row<height;row++) rgba.copy(rows,row*(width*4+1)+1,row*width*4,(row+1)*width*4)
  writeFileSync(new URL('../'+name,import.meta.url),Buffer.concat([
    Buffer.from('89504e470d0a1a0a','hex'),
    chunk('IHDR',Buffer.concat([uint(width),uint(height),Buffer.from([8,6,0,0,0])])),
    chunk('IDAT',deflateSync(rows,{level:9})),chunk('IEND',Buffer.alloc(0))]))
}
// Height in texels, never baked sun or terrain colour. Row zero is downrange.
function vehicleTiles({atlas, width, top, masks, grain, noise, smooth, clamp, save}) {
  const n=256, proof=Buffer.alloc(6*n*6*n*4)
  const bump = x => Math.exp(-x*x)
  for (let k=0;k<36;k++) {
    const height=new Float32Array(n*n), alpha=new Float32Array(n*n)
    const seed=157+k*41, variant=k%6, pad=k<6, drag=k>=12, chain=k>=18
    const ox=(k%3)*n, oy=top+Math.floor(k/3)*n
    // Vary the footprint of the impacting edge and the number of scoring teeth.
    const breadth=[.64,.88,.55,.91,.74,.82][variant]
    const teeth=[3,6,10,4,8,14][variant]
    for(let j=0;j<n;j++) for(let i=0;i<n;i++){
      const x=i-127.5, y=j-127.5, idx=i+n*j
      const grit=grain(i,j,seed), sand=noise(x/2.3,y/2.3,seed+1)
      const gravel=noise(x/5,y/5,seed+2), patch=noise(x/17,y/17,seed+3)
      const lobe=noise(x/37,y/37,seed+4), scab=noise(x/9,y/9,seed+5)
      const fractured=1.6*gravel+2.9*patch+.65*sand+.4*grit
      const pressure=clamp(.94+.24*lobe+.12*patch+.1*scab)
      let d, bed, crest, fade=1, crumble=0
      if (chain) {
        // Paired variants share one cross-section. Keep the grooves in register
        // along the entire slide, but scatter new aggregate on each shoulder.
        const family=k>=30 ? 1 : variant>>1, key=751+family*5
        const half=[49,59,67][family]
        const u=x+.6*noise(x/13,y/24,seed+5)+.25*sand
        const flutes=noise(u/[5,8,10][family],0,key)
        const score=noise(u/2.4,0,key+1)
        const trough=bump((u+half*.54)/6)+.75*bump((u-half*.32)/9)
        d=Math.abs(u)-half+1.1*fractured+2.4*noise(x/14,y/46,seed+7)
        bed=-5.1-2.5*trough+3.6*flutes+1.6*score+.84*patch+.52*scab
        crest=3.7+.87*patch+1.35*flutes
        // Break the middle rake into irregular runs without curving the path.
        // Displaced clods locally fill individual cuts and tear the shoulders.
        const cake=noise(x/14,y/35,seed+14)+.56*scab+.33*gravel
        crumble=smooth((cake+.05)/.82)*(family===1 ? 1 : .43)
        const chip=noise(x/4,y/11,seed+17)
        bed=bed*(1-.78*crumble)+crumble*(1.8*chip+1.2*sand)+.81*chip
        crest*=1-.74*crumble
        fade=1-.46*crumble
        d+=crumble*(3+6*gravel)+.7*chip
        if (family===1) {
          // A hard inclusion tears a ragged pocket across some of the grooves.
          // Its trailing edge dribbles loose grains back into the furrow.
          let wash=0, bank=0
          for(let cut=0;cut<4;cut++){
            const cx=grain(cut,9,seed+35)*64, cy=grain(cut,7,seed+29)*99
            const rx=9+10*(1+grain(cut,1,seed+33)), ry=19+18*(1+grain(cut,2,seed+39))
            const along=(y-cy)/ry
            const r=Math.hypot((x-cx+along*rx*.38)/rx,along)+.22*patch+.14*gravel+.08*sand
            wash=Math.max(wash,smooth((1.1-r)/.53))
            bank=Math.max(bank,bump((r-.87)/.27)*clamp(.56+.61*along+.39*scab))
          }
          const pit=smooth((scab+.55*gravel+.28*sand-.43)/.6)
          const loss=Math.max(wash,.92*pit)
          bed=mix(bed,1.5*gravel+1.6*chip+.6*grit,loss)+bank*(3.2+1.5*sand)
          crest*=1-.89*loss
          fade*=1-.68*loss
          d+=loss*7+2.4*scab
          // A stone catches, scores the bed, then breaks loose. Align the
          // furrows across joins but vary each cut's edge, depth and run.
          const torn=noise(x/7,y/22,seed+42)
          const shear=x+1.6*torn+.85*gravel+.52*sand
          const furrow=noise(shear/5.4,0,key+3)
          const bite=smooth((.45+noise(x/8,y/54,seed+43)+.35*chip)/.94)
          const scratch=smooth((.35-furrow)/.91)*bite*(1-loss)
          const heap=smooth((.6*torn+.75*gravel+.45*scab+.23*sand-.22)/.5)
          const debris=heap*clamp(.26+bank+crumble+.7*scratch)
          bed+=debris*(5+1.5*grit)-scratch*(4.6+1.5*chip)
          // Loose ridges also catch light inside a partly refilled cut.
          fade=mix(fade,1,Math.max(.83*debris,.75*scratch))
          crumble=Math.max(crumble,bank)
        }
      } else if (pad) {
        // 522.2 mm face. The socket tip compresses the centre below the flat shoe.
        const r=Math.hypot(x,y), tilt=(x*Math.cos(k)+y*Math.sin(k))/94
        d=r-87+fractured*.77
        bed=-7.4-(.5+.38*variant)*tilt-2.6*bump(r/20)-1.5*bump((d+7)/4)
        crest=4.6+1.4*tilt
        fade=clamp(1.12+.22*tilt+.27*patch+.18*scab-.11*(variant%3))
      } else if (!drag) {
        // A blunt or corner-first strike, with broken, piled soil on the leading side.
        const t=y/85, u=x+11*t*grain(variant,1,seed)+6*lobe
        const power=[2,3.4,1.55,2.6,4,1.85][variant]
        const r=(Math.abs(u/(88*breadth))**power+Math.abs(t)**power)**(1/power)
        // Scalloped corners and sheared shoulders vary by the impacting edge.
        const split=noise(u/18,y/47,seed+11)
        d=(r-1)*80+2.2*fractured+9*lobe+14*split+11*t
        fade=clamp(1.04-.32*t+.23*scab+.32*patch)
        bed=-5.6-7*bump(r*1.3)+1.6*t+1.6*scab+1.8*patch+2.2*split+1.2*noise(u/3,y/18,seed+13)
        crest=4.1-2.1*t+1.1*scab
      } else {
        // Split the furrow into torn parallel streaks. They taper at entry (+Y)
        // and end in a scalloped bank of soil pushed ahead of the sliding part.
        const t=y/95, u=x+2.6*noise(y/37,0,seed)+.6*sand
        const edge=73*breadth*(1-.17*t)
        const tooth=noise(u*teeth/53,y/48,seed+6)
        const groove=noise(u/2.5,y/27,seed+7)
        const end=Math.abs(y)-91+12*tooth+10*patch+6*scab
        const wall=Math.abs(u)-edge+2.5*fractured
        d=Math.hypot(Math.max(0,wall+17),Math.max(0,end+17))+Math.min(0,Math.max(wall,end)+17)-17
        bed=-6.2+4*tooth+1.65*groove+1.2*t+1.25*patch+.68*scab
        crest=3.2-2.6*t+.8*tooth
        fade=(1-.75*smooth((t-.35)/.79))*clamp(1.1-.46*tooth+.17*patch)
      }
      const floor=smooth((4-d)/12)
      const lip=bump((d-4-1.6*scab)/(5.5+1.9*gravel))
      const loose=smooth((d+6)/9)*smooth((36-d)/31)
      const clumps=smooth((.72*gravel+.55*scab+.33*sand+.18*grit-.12)/.75)
      const crumbs=loose*(5.2*clumps+1.9*Math.max(0,grit-.47))
      // Chain tiles use a distance-based alpha ramp in the shader so
      // different-length pieces have identical overlap in world space.
      const edgeFade=smooth((124-Math.max(Math.abs(x),chain ? 0 : Math.abs(y)))/14)
      const bulk=floor*(bed+crumble*clumps*3.7+.61*gravel+.35*sand+.31*grit)
      const rim=lip*(crest*(.77+.63*patch+.44*scab)+.77*grit+.89*sand)
      height[idx]=edgeFade*fade*(pressure*bulk+rim+crumbs)
      alpha[idx]=edgeFade*fade*clamp(floor+lip*(.91+.36*patch)+crumbs*.74)
    }
    for(let j=0;j<n;j++) for(let i=0;i<n;i++) {
      const p=j*n+i, h=height[p], a=alpha[p]
      const dx=((height[p-1]||0)-(height[p+1]||0))/2
      const dy=((height[p-n]||0)-(height[p+n]||0))/2
      const norm=Math.hypot(dx,dy,1)
      const offset=4*((oy+j)*width+ox+i)
      atlas.set([.5+.5*dx/norm,.5+.5*dy/norm,(16+h)/24,a].map(v=>Math.round(255*clamp(v))),offset)
      // Side-light proof at a shallow angle with the same three horizon samples.
      let horizon=0
      for(const t of [3,7,13]) horizon=Math.max(horizon,(height[p+Math.round(.77*t)-n*Math.round(.54*t)]||0)-h-t*.24)
      const lit=1.03+.024*h+1.35*(.77*dx-.54*dy)/norm-.65*smooth(horizon/2.4)
      const base=139+17*grain(i,j,51)+19*noise(i/3,j/3,71)+11*noise(i/24,j/24,91)
      const grey=Math.round(Math.min(255,base*(1+a*(Math.max(.23,lit)-1))))
      proof.set([grey,grey,grey,255],4*((Math.floor(k/6)*n+j)*6*n+variant*n+i))
    }
    // Match the central 75% sampled by Wear.Press, with 8x12 rectangular bins.
    for(let y=0;y<12;y++) {
      let row=0
      for(let x=0;x<8;x++){
        let sum=0
        for(let j=0;j<16;j++) for(let i=0;i<24;i++) sum+=alpha[(32+16*y+j)*n+32+24*x+i]
        row+=Math.round(15*sum/(16*24))*16**x
      }
      masks.push('0x'+row.toString(16).padStart(8,'0'))
    }
  }
  save('docs/media/vehicle-marks.png',proof,6*n)
}
const width=3*256, atlas=Buffer.alloc(width*12*256*4), masks=[]
vehicleTiles({atlas,width,top:0,masks,grain,noise,smooth,clamp,save})
save('assets/Contacts.png',atlas,width)
let source = '// Generated by tools/vehicles.mjs\nnamespace MeowSci.SurfaceMarks;\n\ninternal static class VehicleMasks\n{\n    public static ReadOnlySpan<uint> Rows =>\n    [\n'
for(let i=0;i<masks.length;i+=6) source+='        '+masks.slice(i,i+6).join(', ')+',\n'
writeFileSync(new URL('../src/Marks/VehicleMasks.cs',import.meta.url), source+'    ];\n}\n')
