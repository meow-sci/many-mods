// node tools/tread.mjs  (Node 22.2+). Bake five wear patterns into a linear RGBA8 atlas.
// R = remaining tread cut, G = remaining compaction, B = loose grain. A is opaque.
import { writeFileSync } from 'node:fs'
import { crc32, deflateSync } from 'node:zlib'

const size = 128, width = 5 * size, height = 512
let seed = 72413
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
function cut(strokes,x,y) {
    let result = 0
    for (const s of strokes) {
        if (Math.abs(s.y0-y) > .25) continue
        const u = clamp((x-s.x0)/(s.x1-s.x0))
        const dx = x-s.x0-u*(s.x1-s.x0)
        const dy = y-s.y0-u*(s.y1-s.y0)-4*s.bow*u*(1-u)
        const d = Math.sqrt(dx*dx+dy*dy)
        result = Math.max(result, s.depth * smooth((s.half+.018-d)/.036))
    }
    return result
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
for (let tile=0; tile<5; tile++) {
    const strokes = bars(), coarse = noise(9), fine = noise(39)
    const patches = Array.from({length:23}, () => ({
        x:range(-.45,.45), y:range(.15,3.85), rx:range(.06,.22), ry:range(.07,.32), depth:range(.65,1.3)
    }))
    for (let j=0; j<height; j++) for (let i=0; i<size; i++) {
        const u = (i+.5)/size, y = (j+.5)/size, x = u-.5
        const grit = .56*coarse(u,y) + .63*fine(u,y) + .34*(random()-.5)
        let wear = 0
        for (const p of patches) {
            const r2 = ((x-p.x)/p.rx)**2 + ((y-p.y)/p.ry)**2
            wear = Math.max(wear, p.depth*smooth(1.2-r2+.75*grit))
        }
        const tooth = cut(strokes,x+grit*.033,y+grit*.029)
        const pos = j*stride + 1 + (tile*size+i)*4
        pixels[pos] = Math.round(255*clamp(tooth*(1-clamp(wear))*(1+.35*grit)))
        pixels[pos+1] = Math.round(255*clamp(.97-.58*wear+.15*grit))
        pixels[pos+2] = Math.round(255*clamp(.5+grit))
        pixels[pos+3] = 255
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
