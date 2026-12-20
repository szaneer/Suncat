/** @file Measure real input using a phone recording. No camera, file or network access. */
const measuring={count:0,until:-Infinity,last:-Infinity,down:false,connected:null}
const prompts={
  A:'Enter one count per press, separated by spaces or commas.',
  B:'Keep the camera rate fixed and change one setting.',
}

/** @brief Light a small patch immediately on the first signal, at most once a second. */
function respond(now) {
  if($('measure').hidden||document.hidden||!document.hasFocus()||now-measuring.last<1000) return
  measuring.last=now
  measuring.until=now+450
  measuring.count++
  $('signal').classList.add('lit')
  $('signalFace').textContent='✓'
  $('keyHint').textContent='Input received'
  $('counter').textContent=measuring.count+' press'+(measuring.count===1?'':'es')
}

/** @brief Reset transient state while keeping the user's count and measurements. */
function dim() {
  measuring.until=-Infinity
  $('signal').classList.remove('lit')
  $('signalFace').textContent='A'
  $('keyHint').textContent='Press A on the Deck'
}

/** @brief Poll standard gamepads only while the target page is visible and focused. */
function signalFrame(now) {
  if($('measure').hidden) return
  if(now>=measuring.until&&Number.isFinite(measuring.until)) dim()
  const enabled=!document.hidden&&document.hasFocus()
  let seen=false,pressed=false
  if(enabled&&navigator.getGamepads) {
    try {
      for(const controller of navigator.getGamepads()) {
        if(!controller?.connected||controller.mapping!=='standard') continue
        seen=true
        pressed ||= controller.buttons[0]?.pressed===true
      }
    } catch { /* Keyboard and touch still work in a restricted browser. */ }
  }
  const state=!enabled?'Focus this window to test':seen?'Gamepad detected':'Waiting for a gamepad'
  if(measuring.connected!==state) {
    measuring.connected=state
    $('signalState').textContent=state
  }
  if(pressed&&!measuring.down) respond(performance.now())
  measuring.down=pressed
}

/** @brief Use a conventional median and nearest-rank P95 on complete, bounded frame counts. */
function frameStats(raw,rate) {
  const input=raw.trim()
  if(!input) return null
  if(![60,120,240,480,960].includes(rate)) return {error:'Choose a camera frame rate.'}
  if(!/^[0-9]{1,4}(?:(?:\s*,\s*|\s+)[0-9]{1,4})*$/.test(input))
    return {error:'Use whole frame counts separated by commas or spaces.'}
  const values=input.split(/[,\s]+/).map(Number).sort((a,b)=>a-b)
  const n=values.length
  if(n>200||values[n-1]>rate*2) return {error:'Use at most 200 counts between 0 and '+rate*2+' frames.'}
  const middle=(values[Math.floor((n-1)/2)]+values[Math.floor(n/2)])/2
  return {n,median:middle*1000/rate,p95:n>=20?values[Math.ceil(n*.95)-1]*1000/rate:null}
}

/** @brief Invalidate a run as a whole if any value is malformed. Never drop an outlier. */
function readRun(id,rate) {
  const field=$('run'+id),note=$('note'+id)
  const result=frameStats(field.value,rate)
  field.setAttribute('aria-invalid',String(Boolean(result?.error)))
  note.classList.toggle('worse',Boolean(result?.error))
  $('value'+id).textContent=!result||result.error?'—':result.median.toFixed(1)+' ms median'
  if(!result||result.error) {
    note.textContent=result?.error||prompts[id]
    return null
  }
  note.textContent=result.n+' press'+(result.n===1?'':'es')+' · '+
    (result.p95===null?'P95 available at 20 presses':'P95 '+result.p95.toFixed(1)+' ms')
  return result
}

/** @brief Don't imply a meaningful change below the camera's sampling interval. */
function summarize() {
  const rate=Number($('phoneRate').value),period=1000/rate
  const a=readRun('A',rate),b=readRun('B',rate)
  let text='One frame is '+period.toFixed(2)+' ms. Use at least five presses in each run to compare medians.'
  if(a?.n>=5&&b?.n>=5) {
    const change=b.median-a.median
    text=Math.abs(change)<period-1e-7?'The medians are less than one camera frame apart.':
      'The second median was '+Math.abs(change).toFixed(1)+' ms '+(change<0?'faster.':'slower.')
    text+=' One frame is '+period.toFixed(2)+' ms.'
  }
  $('comparison').textContent=text
}

$('signal').onpointerdown=e=>{if(e.button===0) respond(performance.now())}
$('signal').onkeydown=e=>{
  if(e.key===' '||e.key==='Enter') {
    e.preventDefault()
    if(!e.repeat) respond(performance.now())
  }
}
$('signal').onclick=e=>{if(!e.detail) respond(performance.now())}
$('runA').oninput=$('runB').oninput=$('phoneRate').onchange=summarize
summarize()
