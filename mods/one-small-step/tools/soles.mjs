// node tools/soles.mjs (Node 24). Bake the sole relief once. All units below are texels.
// The left boot is mirrored in the shader. Row zero faces the toe.
import { crc32, deflateSync } from 'node:zlib'
import { writeFileSync } from 'node:fs'

const w = 128, h = 192, width = 6*w, height = 2*h
const atlas = Buffer.alloc(width*height*4), proof = Buffer.alloc(5*w*height*4)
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

// Walking IDs run left-to-right on the 5x2 proof. The atlas has a sixth
// column, with a separate impact sole that walking can never select.
for (let k=0;k<11;k++) {
  const depth=[1,1.38,1.22,1.12,1.15,1.05,1.25,1.24,1.03,.78,1.95][k]
  const loss=[0,.045,.052,.25,.127,.135,.085,.082,1/3,0,0][k]
  // x, y and elliptical falloff of the worn patch in each mostly intact print.
  const spot=({1:[25,-57,22,16],2:[-10,-26,22,17],4:[30,24,24,36],5:[5,51,29,19],6:[-25,-58,25,23],7:[-20,57,26,27]})[k]
  const z=new Float32Array(w*h), mask=new Float32Array(w*h)
  const damage=new Float32Array(w*h), inside=[]
  for (let i=0;i<w*h;i++) {
    const x=i%w-63.5, y=Math.floor(i/w)-95.5
    const grit=grain(x+.5,y+.5,k), sand=noise(x/2,y/2,k+24)
    const clod=noise(x/5,y/5,k+15), patch=noise(x/16,y/15,k+42)
    const wear=clod*.48+patch*.56+sand*.28+grit*.16
    // Broad rounded toe, pinched instep, smaller heel, displaced granular shoulder.
    const waist=Math.exp(-((y-26)**2)/550)
    const dx=Math.abs(x+2.5*waist+1.3*Math.sin(y/25))-(41-3*y/78-4*waist)
    const r=y<0?32:23, dy=Math.abs(y)-78
    const edge=Math.hypot(Math.max(dx+r,0),Math.max(dy+r,0))+Math.min(0,Math.max(dx+r,dy+r))-r
    // Broken shoulders of displaced dust and a sloping sidewall. No inked perimeter.
    const d=edge+.45*grit+.95*sand+1.6*clod+2.4*patch
    const sole=smooth((2.5-d+1.8*wear)/(7+patch*3))
    const rim=Math.exp(-((d-2.5)**2)/(19+10*clod))
    const cross=y-.0016*x*x+.5*clod+.3*sand+1.4
    const axis=Math.abs(cross-14*Math.round(cross/14))
    const rib=smooth((axis-1.8)/2.5)*smooth((-d-1)/4)*smooth((73-Math.abs(y))/4)
    const gritPile=rim*(.52+wear*.77)+smooth((13-d+wear*5)/15)*Math.max(0,wear-.31)
    // Seeded erosion follows ribs on some soles and nibbles the perimeter on others.
    const erosion=noise(x/10,y/7,k+77)+.4*wear
    if (spot) {
      const [cx,cy,rx,ry]=spot
      damage[i]=1-Math.hypot((x-cx)/rx,(y-cy)/ry)+erosion*.76+.33*sand
    } else if(loss) {
      damage[i]=noise(x/24,y/22,k+87)+.5*erosion+(k===3 ? .65*y/78 : -.67*x/41)
    }
    if(d<0) inside.push(i)
    const bed=sole*(-7.6+rib*3.55+.6*patch+.3*sand+.2*grit)
    const pressure=k===7 ? .58+.42*smooth(.88-y/88+wear*.85+.18) : 1
    z[i]=pressure*depth*(bed+(k===10 ? 4.8 : 3.6)*gritPile+.2*sole*wear)
    mask[i]=pressure*clamp(sole+gritPile*1.65+rim*.25)*Math.min(1,.60+depth*.45)
  }
  // Calibrate the missing fraction over the sole, including soft edges.
  if(loss) {
    const softness=spot ? 1.48 : .46
    const strength=spot ? ([4,5,7].includes(k) ? .73 : .51) : 1
    let lo=-3, hi=3
    for(let pass=0;pass<16;pass++) {
      const cut=(lo+hi)/2
      let hidden=0
      for(const i of inside) hidden+=strength*smooth(.5+(damage[i]-cut)/softness)
      if(hidden/inside.length>loss) lo=cut
      else hi=cut
    }
    let visible=0
    for(let i=0;i<w*h;i++) {
      const contact=1-strength*smooth(.5+(damage[i]-hi)/softness)
      z[i]*=contact
      mask[i]*=contact
    }
    for(const i of inside) visible+=1-strength*smooth(.5+(damage[i]-hi)/softness)
    if(Math.abs(1-visible/inside.length-loss)>.002) throw new Error('Uncalibrated sole')
    console.log('Tile',k+1,'coverage', (100*visible/inside.length).toFixed(1)+'%')
  }
  for(let i=0;i<w*h;i++){
    const index=(Math.floor(k/6)*h+Math.floor(i/w))*width+(k%6)*w+i%w
    const dx=((z[i-1]||0)-(z[i+1]||0))*.5, dy=((z[i-w]||0)-(z[i+w]||0))*.5
    const n=Math.hypot(dx,dy,1)
    const a=mask[i], b=clamp((16+z[i])/24)
    atlas.set([.5+dx/n*.5,.5+dy/n*.5,b,a].map(t=>Math.round(255*t)),index*4)
    // Side-lit reference for checking the height and normal channels.
    let shadow=0
    for (const t of [2,4,7,11]) {
      const j=i+Math.round(t*.8)-w*Math.round(t*.6)
      shadow=Math.max(shadow,smooth(((z[j]||0)-z[i]-.76*t+.1)/2.1))
    }
    const light=(dx*.8-dy*.6)/n
    const value=clamp((1.04+.023*z[i]+light*1.2-.62*shadow)/2)*2
    const regolith=126+grain(i,k,11)*20+noise((i%w)/3,i/w/3,k)*20
    const grey=Math.round(255*clamp(regolith*mix(1,Math.max(.24,value),a)/255))
    if (k<10) {
      const dest=(Math.floor(k/5)*h+Math.floor(i/w))*5*w+(k%5)*w+i%w
      proof.set([grey,grey,grey,255],dest*4)
    }
  }
}

function uint(n){const b=Buffer.alloc(4); b.writeUInt32BE(n); return b}
function chunk(id,data){
  const block=Buffer.concat([Buffer.from(id), data])
  return Buffer.concat([uint(data.length),block,uint(crc32(block))])
}
function save(name,rgba,width){
  const rows=Buffer.alloc(rgba.length+height)
  for(let row=0;row<height;row++) rgba.copy(rows,row*(width*4+1)+1,row*width*4,(row+1)*width*4)
  writeFileSync(new URL('../'+name,import.meta.url),Buffer.concat([
    Buffer.from('89504e470d0a1a0a','hex'),
    chunk('IHDR',Buffer.concat([uint(width),uint(height),Buffer.from([8,6,0,0,0])])),
    chunk('IDAT',deflateSync(rows,{level:9})),chunk('IEND',Buffer.alloc(0))]))
}
save('assets/Soles.png',atlas,width)
save('docs/media/soles.png',proof,5*w)


// Contact masks for CPU-side wear. One nibble per sample across the central tread.
// Downsample so the ridges themselves don't punch holes in the worn area.
let masks = []
for(let tile=0;tile<11;tile++) {
  for(let y=0;y<12;y++){
    let row=0
    for(let x=0;x<8;x++){
      let sum=0
      for(let j=0;j<12;j++) for(let i=0;i<12;i++){
        const px=(tile%6)*w+16+12*x+i, py=Math.floor(tile/6)*h+24+12*y+j
        sum+=atlas[4*(px+width*py)+3]
      }
      row += Math.round(sum/(144*255)*15)*16**x
    }
    masks.push("0x"+row.toString(16).padStart(8,'0'))
  }
}
let source = '// Generated by tools/soles.mjs\nnamespace MeowSci.OneSmallStepLib;\n\ninternal static class SoleMasks\n{\n    public static ReadOnlySpan<uint> Rows =>\n    [\n'
for(let i=0;i<masks.length;i+=6) source+='        '+masks.slice(i,i+6).join(', ')+',\n'
writeFileSync(new URL('../lib/SoleMasks.cs',import.meta.url), source+'    ];\n}\n')
