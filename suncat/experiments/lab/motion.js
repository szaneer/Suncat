/** @file A deterministic 1 ms camera simulator with observed stick history and a shared return path. */

/** @brief Reproduce the trace in turn_bench.cpp, sampled at 250 Hz. */
function stickTrace(time) {
  const t=time%8000
  if (t<600) return 0
  if (t<2150) return .48*Math.sin((t-600)*.006)
  if (t<2400) return 0
  if (t<5000) return Math.floor((t-2400)/190)%2 ? -.72 : .72
  if (t<5500) return 0
  if (t<7000) return .27+.105*Math.sin(t*.012)
  if (t<7430) return .95
  return 0
}

/** @brief Convert one normalized horizontal axis to degrees per second. */
function velocity(x,sensitivity,exponent) {
  const level=clamp((Math.abs(x)-.14)/.86,0,1)
  return Math.sign(x)*sensitivity*Math.pow(level,exponent)
}

/** @brief Integrate the game and the local input history on separate timelines. */
class Camera {
  constructor(rtt=60,fps=60,kind='match',profile='basic') {
    this.delay=rtt+16
    this.fps=fps
    this.speed=kind==='slow'?80:kind==='fast'?220:140
    this.curve=this.speed===140?1.45:1.7
    this.lag=kind==='slow'?38:kind==='fast'?5:12
    this.gain=1-Math.exp(-1/this.lag)
    this.previewSpeed=profile==='tuned'?this.speed:profile==='gentle'?96:140
    this.previewCurve=profile==='tuned'?this.curve:1.45
    this.tau=profile==='tuned'?this.lag:profile==='gentle'?16:0
    this.step=this.tau?1-Math.exp(-1/this.tau):1
    this.previewRate=this.harmful=this.moving=0
    this.sign=kind==='inverted'?-1:1
    this.actual=new Float64Array(512)
    this.control=new Float64Array(512)
    this.time=this.frame=this.received=this.rate=this.gameTarget=this.viewTarget=0
    this.angle=this.shift=this.before=this.after=this.count=this.x=0
    this.inhibit=0
  }

  /** @brief Sample the model at each source frame boundary, even on a slower monitor. */
  advance(until,manual,demo,trigger=false) {
    while(this.time<until) {
      const t=this.time++, k=t&511, next=(t+1)&511
      if (t%4===0) {
        this.x=demo?stickTrace(t):manual
        this.gameTarget=this.sign*velocity(this.x,this.speed,this.curve)
        this.viewTarget=velocity(this.x,this.previewSpeed,this.previewCurve)
        if (trigger) this.inhibit=t+120
      }
      this.rate+=(this.gameTarget-this.rate)*this.gain
      this.actual[next]=this.actual[k]+.001*this.rate
      // Exact integral for a first-order camera over one millisecond, matching late_view.hpp.
      const delta=(this.viewTarget-this.previewRate)*this.step
      this.previewRate+=delta
      this.control[next]=this.control[k]+.001*(this.viewTarget-this.tau*delta)
      if(t<Math.floor(this.frame*1000/this.fps)) continue
      this.frame++
      const jitter=Math.sin(this.frame*.737)*3.2 + Math.cos(this.frame*.149)*1.8
      const spike=this.frame%(this.fps*3)<=1 ? 32 : 0
      this.received=Math.max(this.received,t-Math.round(this.delay+jitter+spike))
      this.angle=this.actual[this.received&511]
      const missing=this.actual[k]-this.angle
      const start=Math.max(0,t-Math.min(this.delay,140))
      const sum=this.control[k]-this.control[start&511]
      this.shift=t<this.inhibit||Math.abs(sum)<.00001?0:clamp(sum,-2.4,2.4)
      const shift=rayShift(this.shift)
      const naive=rayShift(clamp(this.viewTarget*Math.min(this.delay,140)*.001,-2.4,2.4))
      if(Math.abs(missing)<.01 && Math.abs(shift)<.01 && Math.abs(naive)<.01) continue
      this.before+=Math.abs(missing)
      this.after+=Math.abs(missing-shift)
      if(Math.abs(shift)>.01) {
        this.moving++
        if(Math.abs(missing-shift)>Math.abs(missing)+.05) this.harmful++
      }
      this.count++
    }
  }
}

/** @brief Extract anonymous counts and bounded times only. Do not retain user-provided text. */
function parseRoute(text) {
  if(typeof text!=='string'||text.length>4096) return null
  const rows=text.trim().split(/\r?\n/)
  if(rows.length!==11||rows[0]!=='Suncat route v1') return null
  const path=/^Route: (direct|DERP|peer relay|mixed|unknown)$/.exec(rows[1])?.[1]
  const count=(index,key)=>Number(new RegExp('^'+key+': ([0-9]{1,2})$').exec(rows[index])?.[1])
  const ms=(index,key)=>Number(new RegExp('^'+key+': ([0-9]{1,5}[.][0-9]{2}) ms$').exec(rows[index])?.[1])
  const sent=count(2,'Probes'), replies=count(3,'Replies')
  const types=[count(4,'Direct'),count(5,'DERP'),count(6,'Peer relay'),count(7,'Unknown')]
  const median=ms(8,'Median RTT'), p95=ms(9,'P95 RTT'), spread=ms(10,'P95 minus median')
  if(!path||!(sent>=5&&sent<=60&&replies>=3&&replies<=sent)||
     replies!==types.reduce((n,k)=>n+k,0)||!(median>=0&&p95>=median&&p95<=10000&&Math.abs(p95-median-spread)<.03)) return null
  const label=['direct','DERP','peer relay','unknown'][types.indexOf(replies)] || 'mixed'
  return label===path?{path,median,p95,replies,sent}:null
}
