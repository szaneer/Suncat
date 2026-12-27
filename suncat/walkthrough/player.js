/** @file Playback only. All media is embedded. No network or filesystem APIs. */
const get=id=>document.getElementById(id)
const video=get('video'), slider=get('seek'), toggle=get('toggle')
const files=[video.getAttribute('src'),video.dataset.wire,video.dataset.panel]
const sections=[
  ['full','Set up your gaming PC','Windows 11 to Steam Deck · Includes Tailscale and Moonlight pairing'],
  ['wire','Use an existing WireGuard tunnel','Windows 11 to Steam Deck · Requires a separate profile on each device'],
  ['panel','Use a virtual display','Suncat Session 1.1.0 · Windows 11, Moonlight and an external TV']
]
let movie=0,chapter=-1,gate=-1,failed=false,tick=0
const current=()=>films[movie]
const duration=()=>Number.isFinite(video.duration)?video.duration:current().end
const format=value=>Math.floor(value/60)+':'+String(Math.floor(value)%60).padStart(2,'0')

/** @brief Position of a time within the active list, including the end of a clip. */
function atTime(sec) {
  const next=current().steps.findIndex(step=>step[0]>sec+.001)
  return next<0?current().steps.length-1:Math.max(0,next-1)
}

/** @brief Reflect the actual playback state in the large primary control. */
function controls() {
  const playing=!video.paused&&!video.ended
  const label=playing?'Pause':video.ended?'Replay':gate>=0?'Play next step':'Play'
  toggle.title=label
  toggle.setAttribute('aria-label',label)
  get('glyph').setAttribute('d',playing?'M5 4h5v16H5zM14 4h5v16h-5z':'M6 4v16l14-8z')
  toggle.disabled=slider.disabled=get('speed').disabled=failed
  get('failure').hidden=!failed
}

/** @brief Reflect current time without changing keyboard focus. */
function progress() {
  const now=video.ended?Math.round(duration()):video.currentTime||0
  if(!Number.isFinite(now)) return
  slider.value=now
  slider.setAttribute('aria-valuetext',format(now)+' of '+get('duration').textContent)
  get('time').textContent=format(now)
}

/** @brief Publish the active step to assistive technologies. */
function activate(index) {
  if(chapter===index) return
  chapter=index
  const list=current().steps
  get('position').textContent=(index+1)+' of '+list.length
  get('chapterTitle').textContent=list[index][1]
  get('instruction').textContent=list[index][2]
  get('back').disabled=index===0
  get('next').disabled=index===list.length-1
  get('resumeSetup').hidden=movie!==1||index!==list.length-1
  for(const [i,item] of Array.from(get('chapters').children).entries()) {
    if(i===index) item.firstChild.setAttribute('aria-current','step')
    else item.firstChild.removeAttribute('aria-current')
  }
}

/** @brief Request playback in direct response to a user's click or key press. */
function run() {
  if(failed) return
  const film=movie
  video.playbackRate=Number(get('speed').value)
  video.play().catch(error=>{
    if(film===movie&&error.name!=='AbortError'&&error.name!=='NotAllowedError') {
      failed=true
      controls()
    }
  })
}

/** @brief Seek explicitly even if the move crosses a step that normally pauses. */
function seek(seconds,play) {
  gate=-1
  const target=Math.max(0,Math.min(seconds,duration()))
  activate(atTime(target))
  if(!failed) video.currentTime=target
  progress()
  controls()
  if(play) {
    const rect=get('player').getBoundingClientRect()
    if(rect.top<0||rect.bottom>innerHeight) {
      toggle.focus({preventScroll:true})
      get('player').scrollIntoView({block:'start'})
    }
    run()
  }
}

/** @brief An interrupted step resumes at the next named boundary. */
function togglePlay() {
  if(!video.paused) video.pause()
  else if(video.ended) seek(0,true)
  else if(gate>=0) seek(current().steps[gate][0],true)
  else run()
}

/** @brief Use the media clock to stop on the outgoing slide in step-by-step mode. */
function frame() {
  if(!video.paused&&!video.seeking&&!video.ended) {
    const t=video.currentTime
    const next=current().steps[chapter+1]
    if(get('stepMode').checked&&next&&t>=next[0]-.038) {
      gate=chapter+1
      video.pause()
      video.currentTime=next[0]-.085
      controls()
    } else if(gate<0) activate(atTime(t))
    progress()
  }
  if(!video.paused&&!video.ended) tick=requestAnimationFrame(frame)
}

/** @brief Build keyboard- and touch-accessible chapter or transcript buttons from local captions. */
function rows(id,items) {
  const list=get(id)
  list.replaceChildren()
  items.forEach(([time,name,body],i)=>{
    const item=document.createElement('li')
    const button=document.createElement('button')
    const stamp=document.createElement('span')
    stamp.className='stamp'
    stamp.textContent=format(Math.round(time))
    if(id==='chapters') {
      const number=document.createElement('span')
      number.className='number'
      number.textContent=i+1
      number.setAttribute('aria-hidden','true')
      button.append(number,document.createTextNode(name),stamp)
    } else {
      button.append(stamp,document.createTextNode(name+'. '+body))
    }
    button.onclick=()=>seek(time,true)
    item.append(button)
    list.append(item)
  })
}

/** @brief Switch between the recorded paths, preserving playback speed and step mode. */
function selectFilm(id) {
  video.pause()
  if(id!==movie) {
    movie=id
    failed=false
    video.src=files[id]
  }
  sections.forEach(([key],index)=>get(key).setAttribute('aria-pressed',String(index===id)))
  get('player').classList.toggle('wide',id===2)
  get('title').textContent=sections[id][1]
  get('subtitle').textContent=sections[id][2]
  rows('chapters',current().steps)
  rows('transcript',current().captions)
  get('duration').textContent=format(Math.ceil(current().end))
  slider.max=current().end
  chapter=-1
  seek(0,false)
}

sections.forEach(([key],id)=>{ get(key).onclick=()=>selectFilm(id) })
get('resumeSetup').onclick=()=>{
  selectFilm(0)
  toggle.focus()
  seek(current().steps[4][0],true)
}
get('back').onclick=()=>seek(current().steps[chapter-1][0],true)
get('next').onclick=()=>seek(current().steps[chapter+1][0],true)
get('speed').onchange=()=>{video.playbackRate=Number(get('speed').value)}
get('stepMode').onchange=()=>{gate=-1;controls()}
slider.oninput=()=>seek(Number(slider.value),false)
video.onclick=toggle.onclick=togglePlay
video.onplay=()=>{
  cancelAnimationFrame(tick)
  controls()
  tick=requestAnimationFrame(frame)
}
video.onpause=()=>{
  cancelAnimationFrame(tick)
  progress()
  controls()
}
document.addEventListener('visibilitychange',()=>{
  if(document.hidden&&get('stepMode').checked) video.pause()
})
video.onloadedmetadata=()=>{
  slider.max=duration()
  get('duration').textContent=format(Math.round(duration()))
  video.playbackRate=Number(get('speed').value)
  progress()
}
video.onseeked=()=>{progress();if(gate<0) activate(atTime(video.currentTime))}
video.onended=()=>{progress();controls()}
video.onerror=()=>{failed=true;controls()}

const expand=get('expand')
expand.hidden=!(document.fullscreenEnabled||video.webkitEnterFullscreen)
expand.onclick=async()=>{
  try {
    if(document.fullscreenElement) await document.exitFullscreen()
    else if(document.fullscreenEnabled) await get('player').requestFullscreen()
    else video.webkitEnterFullscreen()
  } catch { expand.hidden=true }
}
document.onfullscreenchange=()=>{
  expand.title=document.fullscreenElement?'Exit full screen':'Full screen'
  expand.setAttribute('aria-label',expand.title)
}
document.addEventListener('keydown',e=>{
  if(e.altKey||e.ctrlKey||e.metaKey||e.target.closest('input,summary,button,select')) return
  if(e.key===' ') { e.preventDefault();togglePlay() }
  if(e.key==='ArrowLeft'||e.key==='ArrowRight') {
    e.preventDefault()
    seek(video.currentTime+(e.key==='ArrowLeft'?-5:5),false)
  }
})
selectFilm(location.hash==='#virtual-display'?2:0)
