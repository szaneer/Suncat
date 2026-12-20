/**
 * @file scenery.js
 * @brief Original cylindrical environment for an infinite-depth camera rotation test.
 * The closed panorama is sampled with perspective rays, never stretched to simulate a turn.
 */
const TAU = Math.PI * 2
const rad = Math.PI / 180
const clamp = (value, lo, hi) => Math.max(lo, Math.min(hi, value))
const $ = id => document.getElementById(id)

/** @brief Generate one repeatable panorama in memory. No asset requests, network or captured frames. */
function panorama() {
  const art = document.createElement('canvas')
  const w = art.width = 4096, h = art.height = 1024
  const c = art.getContext('2d', {alpha:false, willReadFrequently:true})
  let seed = 13573
  const random = () => ((seed = (1664525 * seed + 1013904223) >>> 0) / 4294967296)
  const draw = (color,x,y,width,height) => { c.fillStyle = color; c.fillRect(x,y,width,height) }
  const disk = (color,x,y,r) => { c.fillStyle=color; c.beginPath(); c.arc(x,y,r,0,TAU); c.fill() }
  const line = (color,thick,...pts) => {
    c.beginPath(); c.moveTo(pts[0],pts[1])
    for(let i=2;i<pts.length;i+=2) c.lineTo(pts[i],pts[i+1])
    c.strokeStyle=color; c.lineWidth=thick; c.stroke()
  }
  const shape = (color,...pts) => {
    c.beginPath(); c.moveTo(pts[0],pts[1])
    for(let i=2;i<pts.length;i+=2) c.lineTo(pts[i],pts[i+1])
    c.closePath(); c.fillStyle=color; c.fill()
  }
  const gradient = (from,to,colors) => {
    const g=c.createLinearGradient(0,from,0,to)
    colors.forEach((color,i)=>g.addColorStop(i/(colors.length-1),color))
    return g
  }
  const halo = (x,y,r,inside) => {
    const g=c.createRadialGradient(x,y,0,x,y,r)
    g.addColorStop(0,inside); g.addColorStop(1,'#ffdba800')
    draw(g,x-r,y-r,r*2,r*2)
  }
  function pine(x,y,size,fill) {
    draw(fill,x-size*.023,y-size*.46,size*.046,size*.46)
    for (let i=0;i<5;i++) {
      const v=size*(.085+i*.036), t=y-size+i*size*.145
      shape(fill,x,t,x-v,t+size*.31,x-v*.4,t+size*.28,x,t+size*.32,x+v,t+size*.3)
    }
  }
  const sun = 2206
  draw(gradient(10,495,['#07192e','#12394e','#36788a','#8ecbc0','#ffc592']),0,0,w,h)
  halo(sun,322,520,'#ffc78cbf')
  for (let i=0;i<1720;i++) disk('#ffffff8a',random()*w,random()*280,random()*1.22)
  for (const [x,y] of [[1828,208],[2335,266],[1730,274],[2270,174],[2082,250]]) {
    line('#ffffefbc',1.5,x-4,y,x+4,y); line('#ffffefbc',1.5,x,y-5,x,y+5)
  }
  line('#e8fffe45',1,1820,150,1970,210)
  line('#ffffeebb',2,1939,198,1970,210)
  halo(sun,345,156,'#ffeda6d9')
  disk(gradient(276,412,['#fffbd7','#ffd890','#ffad71']),sun,340,68)
  for (let i=0;i<112;i++) {
    const x=random()*w, y=214+random()*208, r=random()*115+20
    shape(y>315?'#ffedc038':'#b0e4db25',x-r,y,x-r*.56,y-4,x-r*.25,y-3,x-r*.04,y-10,x+r*.45,y-8,x+r,y,x-r*.2,y+4)
  }
  for(let i=0;i<5;i++) {
    const x=2000+22*i, y=322+Math.sin(i*1.5)*13-i*8
    line('#184859',2,x-7,y-1,x-2,y,x+1,y+4,x+5,y-1,x+10,y-2)
  }
  // A mountain range encircles the camera. Small ridges catch the low sun.
  for (let layer=0;layer<3;layer++) {
    const colors=['#69969d','#3f737e','#22546a']
    const shade=['#4f818f','#2d6476','#1a465c']
    const light=['#ffefd4','#aad7ca','#79b5b2']
    const step=layer===0?128:256
    for (let base=-step;base<w;base+=step) {
      const x=base+step*.5, px=x+step*.3*(random()-.5)
      const spread=step*(1.05+.74*random())
      const high=Math.max(0,1-Math.abs(x-sun)/260)
      const y=clamp(259+layer*67+random()*82+high*105,237,490)
      const bottom=530
      shape(colors[layer],x-spread,bottom,px-spread*.42,y+(bottom-y)*.38,px,y,px+spread*.22,y+(bottom-y)*.24,x+spread,bottom)
      const dir=x>sun?1:-1
      shape(shade[layer],px,y,x+spread*dir,bottom,px+dir*spread*.29,bottom,px+dir*spread*.07,y+(bottom-y)*.38,px+dir*spread*.1,y+(bottom-y)*.23)
      const t=spread*dir, k=bottom-y
      shape(light[layer],px,y,px+t*.21,y+k*.23,px+t*.08,y+k*.17,px+t*.09,y+k*.24,px-t*.03,y+k*.13,px-t*.2,y+k*.28,px-t*.13,y+k*.15,px-t*.32,y+k*.29)
    }
  }
  draw(gradient(437,523,['#90ccca00','#ffcc9794']),0,437,w,88)
  // Water, reflected peaks, distant islands and a lighthouse.
  draw(gradient(508,860,['#7cbebd','#398499','#1b5669','#103049','#0b2637']),0,507,w,h-506)
  halo(sun,506,178,'#ffdfa19a')
  for(let i=0;i<6800;i++) {
    const x=random()*w, y=507+random()*305
    const lit=Math.abs(x-sun)<(y-506)*.25+random()*62
    draw(lit?'#ffdf94ca':random()>.42?'#96d8d87c':'#204b6a66',x,y,random()*19+2,random()*1.7+.5)
  }
  for(let j=0;j<18;j++) {
    const x=128+256*j+(random()-.5)*145, y=517+random()*17
    if(Math.abs(x-sun)<190) continue
    shape('#285668',x-185,y,x-87,y-12,x+24,y-22,x+114,y-8,x+180,y)
    for(let i=0;i<65;i++) pine(x+(random()-.5)*229,y-9,4+random()*32,'#285668')
    draw('#c2d5bb75',x-158,y+1,315,2)
  }
  function lighthouse(x,y,z) {
    c.save(); c.translate(x,y); c.scale(z,z)
    shape('#183c50',-152,0,-98,-16,-65,-42,28,-55,78,-18,149,1)
    shape('#22465a',-89,-13,-53,-40,28,-55,9,-26)
    for(let n=0;n<17;n++) pine((random()>.5?-1:1)*(30+random()*47),-23,19+random()*60,'#173949')
    shape('#ffe0af',-19,-46,-11,-147,11,-147,20,-46)
    shape('#9a8072',1,-146,11,-146,20,-46,4,-46)
    shape('#cb6754',-16,-87,-14,-112,14,-112,16,-87)
    draw('#183448',-22,-148,44,6);draw('#182f43',-13,-171,26,24)
    draw('#ffeb8e',-10,-167,20,15);draw('#8f6344',-2,-167,3,15)
    shape('#18354b',-22,-171,0,-190,22,-171)
    draw('#18354b',-1,-204,3,19)
    draw('#2b3b4e',-9,-66,10,19)
    halo(0,-160,51,'#ffd683b0')
    c.restore()
  }
  lighthouse(2348,557,.9)
  lighthouse(926,543,.65)
  // Uneven foreground islands frame the bay.
  for(const x of [640,1220,1730,2920,3470]) {
    for(let i=0;i<58;i++) {
      const u=x-480+random()*435, dist=Math.max(0,x-u)
      pine(u,633+random()*60,Math.min(339,dist*.61+random()*99),'#123547')
    }
    shape('#0c2434',x-490,777,x-434,506,x-241,546,x-171,593,x-66,620,x+72,717,x+110,777)
  }
  for(const x of [1628,1664,1680,2479,2500,2522]) pine(x,742,165+random()*247,'#0b283a')
  // Timber pier with horizontal beam, posts, rope lines and warm pools of light.
  draw(gradient(720,1010,['#30495a','#152c3e','#0b1929']),0,721,w,310)
  for(let y=726;y<1040;y+=25+(y-724)*.23) {
    draw('#0e2434',0,y,w,5);draw('#517581',0,y+5,w,1)
  }
  for(let x=0;x<=w;x+=128) {
    line('#142738',3,x,721,x+(x%256===0?47:-47),1040)
  }
  for(let x=0;x<=w;x+=256) {
    const px=x+33
    c.strokeStyle='#0b2636';c.lineWidth=6;c.beginPath()
    c.moveTo(px,603);c.quadraticCurveTo(px+128,692,px+256,603);c.stroke()
    draw('#0a2130',px-10,587,20,155);draw('#224758',px-10,587,5,155)
    draw('#132838',px-15,582,30,14);draw('#68999c',px-15,582,30,3)
    if(x%512===256) {
      draw('#102637',px-19,545,38,37)
      draw('#ffb766',px-12,548,24,28)
      draw('#ffe09c',px-6,548,12,28)
      shape('#0e2936',px-26,546,px,525,px+26,546)
      halo(px,564,69,'#ffa85e9e')
    }
  }
  draw('#153446',0,663,w,24);draw('#77928b',0,663,w,3);draw('#0a2031',0,686,w,6)
  // A lookout cat built from joined cubic curves, silhouetted against the water.
  c.save(); c.translate(1910,665)
  c.fillStyle='#0a202d';c.strokeStyle='#ffdc9d';c.lineWidth=2
  c.beginPath();c.moveTo(-38,1);c.bezierCurveTo(-57,-40,-19,-47,-16,-76)
  c.lineTo(-29,-90);c.lineTo(-29,-122);c.lineTo(-11,-108)
  c.quadraticCurveTo(0,-113,14,-108);c.lineTo(28,-124);c.lineTo(29,-92)
  c.quadraticCurveTo(32,-83,17,-74);c.bezierCurveTo(13,-56,32,-30,25,0)
  c.lineTo(10,2);c.closePath();c.stroke();c.fill()
  c.beginPath();c.lineWidth=13;c.strokeStyle='#0a202d';c.lineCap='round'
  c.moveTo(-26,-13);c.bezierCurveTo(-69,3,-74,57,-97,36);c.stroke()
  line('#89e8c6',5,-15,-70,0,-67,17,-71)
  disk('#ffd87b',12,-65,4)
  c.restore()
  return art
}
