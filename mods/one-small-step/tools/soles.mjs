// node tools/soles.mjs (Node 24). Bake the sole relief once. All units below are texels.
// The left boot is mirrored in the shader. Row zero faces the toe.
import { crc32, deflateSync } from 'node:zlib'
import { writeFileSync } from 'node:fs'

const w = 128, h = 192, width = 6*w, height = 5*h
const atlas = Buffer.alloc(width*height*4), proof = Buffer.alloc(5*w*2*h*4)
const scuffs=Buffer.alloc(6*w*3*h*4)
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

// Each contact has its own soft bed and broken rim, with undisturbed soil
// between them. Angles are measured about the long axis in the local surface.
function contacts(k) {
  const shapes=[]
  function press(x,y,rx,ry,angle,depth) {
    shapes.push({x,y,rx,ry,c:Math.cos(angle),s:Math.sin(angle),depth})
  }
  if (k<13) {
    // Helmet, pack or chest, elbows, and a variable set of knees or shins.
    if (k===11) {
      press(-7,-43,22,21,.25,12)
      press(2,7,17,21,-.28,9)
      press(-30,-4,6,14,-.58,5.8)
      press(32,11,7,10,.23,6.8)
      press(-13,51,8,13,.46,6.5)
      press(25,45,6,9,-.39,4.2)
    } else {
      press(11,-42,21,22,-.16,11)
      press(-4,5,16,22,.42,10)
      press(-34,-14,7,14,.26,6)
      press(-21,48,8,15,.24,7)
      press(14,53,6,8,-.55,3.9)
    }
  } else {
    // A rounded visor and two splayed paws. Convert vertical texels to
    // square units for the square faceplant projection.
    function paw(x,y,angle,weight) {
      function pad(u,v,rx,ry,tilt,strength) {
        press(x+u*Math.cos(angle)-v*Math.sin(angle),y+u*Math.sin(angle)+v*Math.cos(angle),
              rx,ry,angle+tilt,strength*weight)
      }
      pad(0,2,7.4,5.5,0,9.3)
      pad(0,-.9,4.2,4.3,0,8.8)
      for(const side of [-1,1]) {
        pad(side*3.25,-10.4,2.55,3.55,side*.12,8.6)
        pad(side*8.75,-6.8,2.4,3.1,side*.48,7.7)
      }
    }
    if (k===13) {
      press(1,-6,23,22,.13,12.8)
      paw(-35,17,-.42,.98)
      paw(36,9,.29,.85)
    } else {
      press(-2,-4,24,22,-.09,12)
      paw(-37,5,-.22,.84)
      paw(31,24,.68,1)
    }
  }
  return shapes
}

// Each row corresponds to one impact layout. Two sets of local wear
// patches complement the original lightly disturbed surface. Coordinates
// are in atlas texels, including the vertical stretch of the visor cells.
const wornAreas = [
  [[[-20,-51,17,15],[12,6,13,18],[-10,55,12,13]], [[3,-36,16,13],[-31,-4,11,16],[21,44,11,14]]],
  [[[21,-54,16,16],[-12,10,14,19],[-19,58,11,14]], [[-1,-38,16,15],[-31,-15,11,16],[10,49,12,14]]],
  [[[-16,-18,16,26],[10,11,11,14],[37,20,9,13]], [[15,-30,15,23],[-4,0,13,17],[-38,26,9,13]]],
  [[[13,-2,17,24],[-12,-29,13,17],[-39,9,10,12]], [[-19,1,16,22],[2,-17,12,19],[32,39,10,14]]],
  [[[-32,-30,20,31],[8,15,18,28],[32,-29,12,18]], [[14,-46,24,25],[-19,21,16,29],[9,47,12,23]]],
  [[[30,-4,20,36],[-8,-39,17,24],[-19,44,15,24]], [[-27,-26,19,37],[3,11,21,24],[23,-51,15,17]]]
]
function erode(z,mask,k,patches) {
  let original=0, removed=0
  for (let i=0;i<w*h;i++) {
    if (!mask[i]) continue
    const x=i%w-63.5, y=Math.floor(i/w)-95.5
    let field=-1
    for(const [cx,cy,rx,ry] of patches)
      field=Math.max(field,1-Math.hypot((x-cx)/rx,(y-cy)/ry))
    const breakup=.42*noise(x/6,y/7,k+90)+.21*noise(x/2,y/3,k+91)+.08*grain(i,k,92)
    const wear=.79*smooth((field+breakup+.14)/.98)
    original+=mask[i]
    removed+=mask[i]*wear
    z[i]*=1-wear
    mask[i]*=1-wear
  }
  if (!(removed/original>.035 && removed/original<.28)) throw new Error('Check wear on tile '+(k+1)+' '+removed/original)
  console.log('Impact', k+1, 'wear', (100*removed/original).toFixed(1)+'%')
}

// Walking IDs run left-to-right on the 5x2 proof. The atlas has a sixth
// column, with a separate impact sole that walking can never select.
const tiles=11+3*wornAreas.length
for (let k=0;k<tiles;k++) {
  const layout=k<11 ? k : 11+(k-11)%6
  const parts=layout>=11 && layout<15 ? contacts(layout) : null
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
    if(k>=11) {
      // A shallow crushed bed, loose rims and small fans of material. The positive
      // forward end is at the top. Keep the side lighting in the game shader.
      const clumps=noise(x/9,y/11,k+72), scatter=.65*clod+.46*patch+.24*sand
      if (parts) {
        const py=layout>=13 ? y*2/3 : y
        let floor=0, lip=0, coverage=0
        for(const p of parts) {
          const dx=x-p.x, dy=py-p.y
          const a=(p.c*dx+p.s*dy)/p.rx, b=(p.c*dy-p.s*dx)/p.ry
          const r=Math.min(p.rx,p.ry)
          const scale=Math.min(1,r/17)
          const edge=(Math.sqrt(a*a+b*b)-1)*r + (2.8*scatter+1.4*clumps+.6*grit)*scale
          if (edge>9*scale) continue
          const bed=smooth((.3*r-edge)/(.64*r))
          const rim=Math.exp(-((edge-1.6*scale)**2)/(scale*scale*(10+4*clod)))
          const gritPile=Math.max(0,scatter+.32*grit-.17)*smooth((9-edge/scale)/8)
          const strength=p.depth*(.59+.41*clamp(-edge/r))
          floor=Math.min(floor,bed*(-strength+(2*scatter+clumps+.5*grit)*scale))
          lip=Math.max(lip,scale*(rim*(2.3+2.2*wear)+3.8*gritPile))
          coverage=Math.max(coverage,bed+rim*(.56+.31*scatter)+gritPile)
        }
        const fade=smooth((55-Math.abs(x))/6)*smooth((84-Math.abs(y))/10)
        z[i]=fade*(floor+lip)
        mask[i]=fade*clamp(coverage)
        continue
      }
      const shift=(k%2 ? 1 : -1)*(2+4*Math.sin(y/31))+patch*2
      const u=x+shift, v=y+clumps*2
      const oval=(a,b,rx,ry)=>(Math.hypot(a/rx,b/ry)-1)*Math.min(rx,ry)

      // Unequal ploughed shoulders and narrow longitudinal drag striations.
      const taper=1-.36*smooth((v+34)/96)
      let d=oval(u,v,43*taper,72)
      const grooves=noise((u+.9*clod)/2.7,y/35,k+7)+.6*noise(u/7,y/48,k+8)
      const bowl=-7.8+grooves*(1.4+.7*patch)+2.15*scatter+.9*clumps+2.8*smooth((v+10)/80)
      const push=2.1+4.1*smooth((-v-30)/35)
      d+=3.8*scatter+1.5*clumps+.55*grit
      const bed=smooth((4-d)/12)
      const rim=Math.exp(-((d-2)**2)/(27+13*clod))
      const clods=Math.max(0,scatter+.22*grit-.26)*smooth((17-d)/12)
      const fade=smooth((53-Math.abs(x))/10)*smooth((83-Math.abs(y))/14)
      const pressure=1-.67*smooth((v-12)/55)
      z[i]=fade*pressure*(bed*(bowl+.44*grit)+push*rim*(.68+.52*wear)+clods*4.5)
      mask[i]=fade*pressure*clamp(bed+rim*(.76+.37*scatter)+clods)
      continue
    }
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
  if (k>=17) erode(z,mask,k,wornAreas[layout-11][Math.floor((k-17)/6)])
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
    } else if(k>=11) {
      const dest=(Math.floor((k-11)/6)*h+Math.floor(i/w))*6*w+((k-11)%6)*w+i%w
      scuffs.set([grey,grey,grey,255],dest*4)
    }
  }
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
save('assets/Soles.png',atlas,width)
save('docs/media/soles.png',proof,5*w)
save('docs/media/scuffs.png',scuffs,6*w)


// Contact masks for CPU-side wear. One nibble per sample across the central tread.
// Downsample so the ridges themselves don't punch holes in the worn area.
let masks = []
for(let tile=0;tile<tiles;tile++) {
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
