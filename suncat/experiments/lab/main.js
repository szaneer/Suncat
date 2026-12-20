/** @file Local-only interaction, camera trial and report import. */
const originalView=renderer($('standard')),previewView=renderer($('warped'))
const fps=()=>Number(document.querySelector('input[name=fps]:checked').value)
const selected=()=>new Camera(Number($('rtt').value),fps(),$('response').value,$('tuning').value)
const guidance={
  match:'Stick and camera use the same curve.',
  slow:'Preview can move ahead of a slow camera.',
  fast:'The angle cap limits fast turns.',
  inverted:'The wrong direction makes delay look worse.',
}
let sim=selected(),playing=false,manual=0,last=0,coast=0,key=0,dual=false,drawn=-1
let activePad=false,returnTimeout=0,finishTimeout=0,drag=null
let tally=0
const defaultMessage='The preview only moves the image. Both cameras receive a flash at the same time.'

/** @brief Draw only on a new source frame. Never present a locally guessed game event. */
function paint(force=false) {
  if(!force&&drawn===sim.frame) return
  drawn=sim.frame
  originalView(sim.angle,0)
  previewView(sim.angle,sim.shift)
  $('stick').value=Math.round(sim.x*100)
  const divisor=Math.max(1,sim.count)
  const standard=sim.before/divisor, experimental=sim.after/divisor
  $('normalValue').textContent=standard.toFixed(2)+'°'
  $('previewValue').textContent=experimental.toFixed(2)+'°'
  $('previewValue').classList.toggle('worse',experimental>standard+.01)
}

/** @brief Toggle the same deterministic motion for repeatable comparisons. */
function play(value) {
  playing=value
  $('play').querySelector('span').textContent=playing?'Stop':'Play a turn'
  $('play').querySelector('path').setAttribute('d',playing?'M5 5h14v14H5z':'M7 4v16l13-8z')
  $('play').setAttribute('aria-pressed',String(value))
  $('status').textContent=playing?'Eight-second sweep · Includes small corrections, reversals and a sudden stop.':defaultMessage
}

/** @brief Clear the model after parameter changes so measurements never mix different conditions. */
function reset() {
  sim=selected()
  manual=key=coast=tally=0
  last=performance.now()
  $('rttVal').textContent=$('rtt').value+' ms'
  $('frameAge').textContent=sim.delay+' ms'
  $('preset').textContent=sim.previewSpeed+'°/s with '+(sim.tau?sim.tau+' ms of':'no')+' smoothing.'
  $('hzHint').textContent=(1000/sim.fps).toFixed(2)+' ms per source frame.'
  $('match').textContent=guidance[$('response').value]
  $('match').classList.toggle('worse',$('response').value==='inverted')
  play(playing)
  paint(true)
}

/** @brief Read a gamepad only while this local page has focus. Triggers inhibit the visual correction. */
function pad() {
  if(!navigator.getGamepads||!document.hasFocus()||document.hidden) return null
  try {
    const g=Array.from(navigator.getGamepads()).find(p=>p?.connected&&p.mapping==='standard'&&p.axes.length>=4)
    if(!g) return null
    const x=g.axes[2]
    return {x:Number.isFinite(x)&&Math.abs(x)>.14?clamp(x,-1,1):0,inhibit:(g.buttons[6]?.value||0)>.04||(g.buttons[7]?.value||0)>.04}
  } catch { return null }
}

/** @brief Use deterministic model time for preset sweeps, real elapsed input for manual turns. */
function tick(now) {
  if(!$('measure').hidden) signalFrame(now)
  if(!$('turn').hidden&&!document.hidden) {
    const controller=pad()
    if(Boolean(controller)!==activePad) {
      activePad=Boolean(controller)
      $('gamepad').textContent=activePad?'Gamepad ready · Triggers pause the preview':'Drag, use arrows or move the right stick'
    }
    const x=controller?.x||key||manual
    if(x&&playing) play(false)
    const dt=clamp(now-last,0,80)
    if(x) {
      if(!coast) {
        // Start a new manual measurement without snapping the view to the initial heading.
        sim.count=sim.before=sim.after=sim.harmful=sim.moving=0
        $('status').textContent=defaultMessage
      }
      coast=Math.max(340,Math.min(sim.delay,140)+sim.tau*15+30)
    }
    if(playing||coast>0||dual) {
      tally+=dt
      sim.advance(playing?Math.min(8000,Math.floor(tally)):Math.floor(tally),x,playing,!playing&&controller?.inhibit)
      if(!x) coast=Math.max(0,coast-dt)
      paint()
      if(playing&&sim.time>=8000) {
        play(false)
        const pct=sim.before>0?100*(1-sim.after/sim.before):0
        $('status').textContent='Simulated turn · '+Math.abs(pct).toFixed(1)+'% '+(pct>=0?'less':'more')+' mean camera error. '+sim.harmful+' of '+sim.moving+' corrected frames were worse. Game events arrive at the same time.'
      }
    }
  }
  last=now
  requestAnimationFrame(tick)
}

$('play').onclick=()=>{
  const next=!playing
  play(false);reset();play(next)
}
$('rtt').oninput=()=>{$('routeNote').textContent='';reset()}
$('response').onchange=reset
$('tuning').onchange=reset
document.querySelectorAll('input[name=fps]').forEach(el=>el.onchange=reset)

$('stick').oninput=event=>{manual=Number(event.target.value)/100}
$('stick').onchange=()=>{manual=0;$('stick').value=0}
for(const surface of document.querySelectorAll('.scene canvas')) {
  surface.onpointerdown=e=>{
    drag={id:e.pointerId,x:e.clientX,width:surface.getBoundingClientRect().width}
    surface.setPointerCapture(e.pointerId)
    dual=true
  }
  surface.onpointermove=e=>{
    if(drag?.id===e.pointerId) manual=clamp((e.clientX-drag.x)*3.5/drag.width,-1,1)
  }
  surface.onlostpointercapture=surface.onpointercancel=()=>{manual=0;dual=false;drag=null}
}
document.addEventListener('keydown',e=>{
  if($('turn').hidden||e.altKey||e.metaKey||e.ctrlKey||e.target.matches('select,input:not(#stick)')) return
  if(e.key==='ArrowLeft'||e.key==='ArrowRight') {
    e.preventDefault()
    key=e.key==='ArrowRight' ? .44 : -.44
  }
})
document.addEventListener('keyup',e=>{
  if(e.key==='ArrowLeft'||e.key==='ArrowRight') key=0
})
window.addEventListener('blur',()=>{manual=key=0;dual=false;drag=null})
document.addEventListener('visibilitychange',()=>{last=performance.now()})

/** @brief Show one remote event on the same animation tick for both views. */
$('pulse').onclick=()=>{
  const delay=sim.delay
  clearTimeout(returnTimeout);clearTimeout(finishTimeout)
  $('turn').classList.remove('flashing')
  $('status').textContent='Signal sent. Waiting for the simulated game…'
  returnTimeout=setTimeout(()=>{
    $('turn').classList.add('flashing')
    $('status').textContent='Same flash in both views · Modeled return after '+delay+' ms. Local camera movement cannot reveal this event sooner.'
    finishTimeout=setTimeout(()=>$('turn').classList.remove('flashing'),550)
  },delay)
}
$('load').onclick=()=>$('routeFile').click()
$('routeFile').onchange=async e=>{
  const file=e.target.files[0]
  e.target.value=''
  if(!file) return
  let report=null
  try { if(file.size<=4096) report=parseRoute(await file.text()) } catch { /* Show one local error. */ }
  if(!report) {
    $('routeNote').textContent='Choose a route-*.txt report saved by suncat_route.py --save.'
    return
  }
  $('rtt').value=clamp(Math.round(report.median),0,180)
  reset()
  $('routeNote').textContent='Measured route · '+report.path+' · '+report.replies+'/'+report.sent+' replies · Median '+report.median+' ms · P95 '+report.p95+' ms. Model uses '+$('rtt').value+' ms and simulated jitter.'
}

/** @brief Switch experiments without background simulation or page navigation. */
function tab(id) {
  if(playing) play(false)
  manual=key=coast=0;drag=null;dual=false
  for(const page of ['turn','detail','measure']) {
    $(page).hidden=page!==id
    $(page+'Tab').removeAttribute('aria-current')
  }
  $(id+'Tab').setAttribute('aria-current','page')
  $('privacyNote').textContent=id==='measure'?'Local measurements · No camera or network access':'Simulated scenes · No connection to your gaming PC'
  if(id==='detail') compare()
  if(id==='turn') paint(true)
  dim()
  measuring.down=false
}
for(const id of ['turn','detail','measure']) $(id+'Tab').onclick=()=>tab(id)
$('method').onchange=compare
$('reveal').oninput=compare
document.querySelectorAll('input[name=zoom]').forEach(el=>el.onchange=compare)
window.addEventListener('resize',()=>{if(!$('detail').hidden) compare()})
reset()
requestAnimationFrame(tick)
