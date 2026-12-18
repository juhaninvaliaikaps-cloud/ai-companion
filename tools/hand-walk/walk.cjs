// Run the reviewed JUH-316 canvas animation locally, without a browser or network.
const fs = require('node:fs')
const { createHash } = require('node:crypto')
const { createCanvas, loadImage, Path2D, ImageData } = require('@napi-rs/canvas')

async function openStudy(file) {
  const html = fs.readFileSync(file)
  if (createHash('sha256').update(html).digest('hex') !== '26b8918b32f072a84bb134d3c0779a06374333d7d5c032d3a75cb56449dfe0eb')
    throw Error('Expected the reviewed JUH-316 neck-turn/Happi-Body.html')
  const src = html.toString()
  const start = src.indexOf('const urls=') + 11
  const end = src.indexOf('\n', start)
  const images = await Promise.all(JSON.parse(src.slice(start, end)).map(s => loadImage(Buffer.from(s.split(',')[1], 'base64'))))
  // The desktop moves with each step. There is no scrolling studio backdrop.
  const code = src.slice(end, src.indexOf('const find=s=>', end))
    .replace('this.screen=74*Math.tanh(this.where/143)', 'this.screen=0')
    .replace('row<height;row++', 'row<height;row+=4')
    .replace('size,1,420', 'size,4,420').replace('row,size*spread,1', 'row,size*spread,4')
  const document = { createElement: () => createCanvas(1,1), querySelector: () => ({}) }
  return new Function('console', 'document', 'Path2D', 'ImageData', 'images', code + `
    prepare(images)
    hairRig = makeHead(images)
    const w = new Walk()
    return {w, headMotion, step(){w.step(); headMotion.step(w); contact.step()}, draw(g){paint(g, {...w.p, screen:0})}}
  `)({log(){}}, document, Path2D, ImageData, images)
}

async function main() {
  const { w, step, draw, headMotion } = await openStudy(__dirname + '/Happi-Body.html')
  const canvas = createCanvas(736, 960)
  const g = canvas.getContext('2d')
  g.translate(368, 36)
  const header = Buffer.alloc(32)
  let pending = Buffer.alloc(0), elapsed = 0, rest = 0
  // One outstanding request. Input is four little-endian floats (hand, x, y, seconds).
  for await (const chunk of process.stdin) {
    pending = Buffer.concat([pending, chunk])
    if (pending.length < 16) continue
    const [side, x, y, seconds] = new Float32Array(pending.buffer, pending.byteOffset, 4)
    pending = Buffer.alloc(0)
    headMotion.manual = side === 2 ? x * .58 : null
    if (Math.abs(side) === 1) {
      if (w.down && side !== w.side) w.release()
      w.hold(side, Math.max(-510, Math.min(510, x)), Math.max(18, Math.min(720, y)))
    } else w.release()
    elapsed += Math.min(.25, seconds)
    while (elapsed >= 1/120) {
      step()
      elapsed -= 1/120
    }
    rest = side || w.phase || w.yaw ? 0 : rest + seconds
    header.writeFloatLE(w.where, 0)
    header.writeFloatLE(rest >= .45 ? 1 : 0, 4)
    header.writeFloatLE(w.p.front.x * w.p.s, 8)
    header.writeFloatLE(w.p.front.y, 12)
    header.writeFloatLE(w.p.back.x * w.p.s, 16)
    header.writeFloatLE(w.p.back.y, 20)
    header.writeFloatLE(w.p.s, 24)
    header.writeFloatLE(w.steps, 28)
    g.clearRect(-368, -36, 736, 960)
    draw(g)
    process.stdout.write(header)
    await new Promise(resolve => process.stdout.write(canvas.data(), resolve))
  }
}
process.stdout.on('error', () => process.exit(1))
main().catch(e => { console.error(e); process.exit(1) })

