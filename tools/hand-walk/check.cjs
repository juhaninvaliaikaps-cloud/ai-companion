const assert = require('node:assert/strict')
const {spawn} = require('node:child_process')
const path = require('node:path')
const child = spawn(process.execPath,[path.join(process.argv[2],'walk.cjs')],{stdio:['pipe','pipe','inherit']})
const packet = Buffer.alloc(32+736*960*4)
let pos = 0, done
child.stdout.on('data', chunk => {
  pos += chunk.copy(packet,pos)
  if (pos === packet.length) {
    pos = 0
    done(Array.from(new Float32Array(packet.buffer,packet.byteOffset,8)))
  }
})
function frame(part, x, y = 410) {
  return new Promise(resolve => {
    done = resolve
    child.stdin.write(Buffer.from(new Float32Array([part,x,y,.20]).buffer))
  })
}
async function run(){
  for (const side of [-1,1]) {
    const start = await frame(0,0)
    for (let i=0;i<5;i++){
      const reach = await frame(side,side*152)
      assert.equal(reach[0],start[0])
      assert.equal(reach[7],start[7])
    }
    let pose
    for (let i=0;i<8;i++) pose = await frame(side,side*310)
    assert.ok((pose[0]-start[0])*side>150)
    assert.ok(pose[7]>start[7])
    for(let i=0;i<14;i++)pose=await frame(0,0)
    assert.equal(pose[1],1)
    assert.equal((await frame(0,0))[0],pose[0])
    console.log('Passed reach, pull, release and idle for side',side,'steps',pose[7])
  }
}
const timer=setTimeout(()=>{child.kill();process.exitCode=1},60000)
run().finally(()=>{child.stdin.end();clearTimeout(timer)})
