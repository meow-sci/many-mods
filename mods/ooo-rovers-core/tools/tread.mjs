// node tools/tread.mjs  (Node 22.2+). Bake five wear patterns into a linear RGBA8 atlas.
// R = remaining tread cut, G = remaining compaction, B = grains, A = displaced soil height.
import { writeFileSync } from 'node:fs'
import { crc32, deflateSync } from 'node:zlib'

// Pin the five existing wear layouts independently of grain density.
const seeds = [72413, 1787856917, 222065049, 2789989563, 296041890]
const size = 256, width = seeds.length * size, height = 4 * size
let seed
function random() {
    seed = (Math.imul(seed, 1664525) + 1013904223) >>> 0
    return seed / 4294967296
}
const range = (a,b) => a + random() * (b-a)
const clamp = x => Math.min(1, Math.max(0,x))
function smooth(x) {
    const t = clamp(x)
    return t*t*(3-2*t)
}

// Broken bars with unequal halves, shallow bends and an occasional single crossbar.
// Each row is [left end, high point, right end, left drop, right drop] in tire widths.
const rows = [
    [-.39,.04,.31,.13,.09], [-.30,-.05,.41,.09,.13], [-.38,.08,.23,.06,.03],
    [-.22,.02,.39,.02,.09], [-.36,-.04,.32,.06,.04], [-.24,.12,.39,.04,.01],
    [-.40,.01,.35,.13,.09], [-.38,-.06,.27,.07,.11], [-.21,.11,.32,.01,.02],
    [-.32,.03,.40,.02,.08], [-.41,-.08,.34,.06,.12], [-.29,.04,.31,.04,.01],
    [-.32,.1,.38,.08,.04], [-.4,.01,.39,.13,.11], [-.38,-.04,.32,.13,.10],
    [-.38,.06,.36,.1,.10], [-.39,.03,.25,.12,.06], [-.26,-.03,.39,.01,.05],
    [-.30,.08,.41,.08,.12], [-.41,-.04,.35,.11,.09], [-.4,0,.25,.04,.06],
    [-.25,.09,.36,.03,.03], [-.33,-.01,.39,.10,.12], [-.36,.08,.29,.08,.06],
]
function bars() {
    const strokes = []
    function stroke(x0,x1,y0,y1) {
        if (random() < .09) return
        strokes.push({x0,x1,y0,y1, bow:range(-.028,.012), half:range(.022,.038), depth:range(.72,1)})
    }
    rows.forEach(([left,peak,right,dl,dr],i) => {
        const y = (i+.28)/6 + range(-.021,.021)
        if (dl+dr < .09) stroke(left,right,y+dl,y+dr)
        else {
            const split = peak + range(-.05,.05)
            stroke(left+range(0,.09),split,y+dl,y)
            const offset = range(-.035,.035)
            stroke(split+range(-.02,.07),right-range(0,.08),y+offset,y+dr+offset)
        }
    })
    return strokes
}
// The cut and the soil squeezed up beside it share one warped boundary.
// The trailing face carries more loose material. A collapsed section loses
// the crest and lets part of the displaced material slump back into the cut.
function relief(strokes,x,y,width,cohesion) {
    let cut = 0, crest = 0
    for (const s of strokes) {
        if (Math.abs(s.y0-y) > .29) continue
        const u = clamp((x-s.x0)/(s.x1-s.x0))
        const dx = x-s.x0-u*(s.x1-s.x0)
        const dy = y-s.y0-u*(s.y1-s.y0)-4*s.bow*u*(1-u)
        const edge = Math.sqrt(dx*dx+dy*dy) - s.half*width
        const wall = smooth((.015-edge)/.032)
        const ridge = smooth(1-Math.abs(edge-.020)/.026)
        cut = Math.max(cut, s.depth * wall * (.16+.84*cohesion))
        crest = Math.max(crest, ridge * s.depth * (dy>0 ? 1 : .42) * cohesion)
    }
    return [cut,crest*(1-cut)]
}

// Scatter clusters at different scales. Each clod consists of a main lump
// and smaller fragments, with a steep broken face and a shallow run-out.
function aggregates() {
    const field = new Float32Array(size*height)
    function lump(x,y,r,h) {
        const ry = r*range(.55,1.25), pitch = range(-.55,.55)
        for (let j=Math.max(0,Math.floor(y-ry)); j<=Math.min(height-1,y+ry); j++)
            for (let i=Math.max(0,Math.floor(x-r)); i<=Math.min(size-1,x+r); i++) {
                const a = (i-x)/r, b = (j-y)/ry
                const z = (1-a*a-b*b)*(1+pitch*b)
                if (z>0) field[j*size+i] += h*Math.sqrt(z)
            }
    }
    for (let k=0; k<3400; k++) {
        const x = range(0,size), y = range(0,height), r = 1.1 + 6*random()**3
        lump(x,y,r,r*.090)
        for (let j=0; j<5; j++)
            lump(x+r*range(-1.6,1.6),y+r*range(-1,1),range(.75,r*.55+.6),r*.047)
    }
    return field
}

function noise(n) {
    const grid = Float32Array.from({length:(n+1)*(4*n+1)}, () => random()-.5)
    return (x,y) => {
        const a = Math.floor(x*n), b = Math.floor(y*n)
        const u = smooth(x*n-a), v = smooth(y*n-b)
        const j = a + b*(n+1), k = j+n+1
        return (grid[j]*(1-u)+grid[j+1]*u)*(1-v) + (grid[k]*(1-u)+grid[k+1]*u)*v
    }
}
const stride = width*4+1
const pixels = Buffer.alloc(stride * height)
for (const [tile,initial] of seeds.entries()) {
    seed = initial
    const strokes = bars(), coarse = noise(9), fine = noise(39)
    const patches = Array.from({length:23}, () => ({
        x:range(-.45,.45), y:range(.15,3.85), rx:range(.06,.22), ry:range(.07,.32), depth:range(.65,1.3)
    }))
    const clods = aggregates(), lumps = noise(16), chips = noise(62), sand = noise(150)
    const warpX = noise(25), warpY = noise(19)
    for (let j=0; j<height; j++) for (let i=0; i<size; i++) {
        const u = (i+.5)/size, y = (j+.5)/size, x = u-.5
        const mound = lumps(u,y), flake = chips(u,y), dust = sand(u,y), speck = random()-.5
        const grit = .52*coarse(u,y) + .52*fine(u,y) + .26*dust + .23*speck
        let wear = 0
        for (const p of patches) {
            const r2 = ((x-p.x)/p.rx)**2 + ((y-p.y)/p.ry)**2
            wear = Math.max(wear, p.depth*smooth(1.2-r2+.75*grit))
        }
        const intact = 1-clamp(wear)
        const cohesion = smooth(.88 + 1.24*mound + 1.0*flake + .47*dust)
        const [cut,ridge] = relief(strokes,
            x+.040*warpX(u,y)+.016*flake+.009*dust,
            y+.036*warpY(u,y)+.022*fine(u,y)+.014*flake+.007*dust,
            .97+.62*grit+.48*flake,cohesion)
        const bank = smooth(1-Math.abs(Math.abs(x+.044*grit)-.40)/.081)
        const rough = clamp(1.6*ridge+.63*bank+.45*cut)
        const debris = clods[j*size+i]
        const crust = ridge*(.61+.70*flake+.45*dust) + bank*(.11+.18*mound)
        const pile = (crust + debris*(.22+rough) + rough*(.19*dust+.12*speck)) * intact
        const pos = j*stride + 1 + (tile*size+i)*4
        pixels[pos] = Math.round(255*clamp(cut*intact*(1+.37*grit-.46*debris)))
        pixels[pos+1] = Math.round(255*clamp(.97-.58*wear+.15*grit))
        pixels[pos+2] = Math.round(255*clamp(.5+grit+rough*(.28*flake+.26*speck)))
        pixels[pos+3] = Math.round(255*clamp(pile))
    }
}

function word(n) {
    const b = Buffer.alloc(4)
    b.writeUInt32BE(n)
    return b
}
function chunk(name,data) {
    const content = Buffer.concat([Buffer.from(name),data])
    return Buffer.concat([word(data.length),content,word(crc32(content))])
}
writeFileSync(new URL('../assets/Tread.png',import.meta.url), Buffer.concat([
    Buffer.from('89504e470d0a1a0a','hex'),
    chunk('IHDR',Buffer.concat([word(width),word(height),Buffer.from([8,6,0,0,0])])),
    chunk('IDAT',deflateSync(pixels)),chunk('IEND',Buffer.alloc(0))
]))
