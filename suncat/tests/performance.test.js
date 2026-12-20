/** @file Exercise the exported report, parser and Moonlight shortcuts. */
import { test } from 'node:test'
import assert from 'node:assert/strict'
import { mkdtempSync, mkdirSync, readFileSync, readdirSync, writeFileSync, rmSync, statSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { spawnSync } from 'node:child_process'
import { profiles, deckCommand } from '../../src_assets/common/assets/web/suncat/model.js'
import { parseReport, observations, shortcut } from '../../src_assets/common/assets/web/suncat/performance.js'

const metrics = [
  'Incoming frame rate from network: 60.01 FPS',
  'Decoding frame rate: 59.98 FPS',
  'Rendering frame rate: 59.94 FPS',
  'Host processing latency min/max/average: 1.1/4.9/2.3 ms',
  'Frames dropped by your network connection: 0.00%',
  'Frames dropped due to network jitter: 0.00%',
  'Average network latency: 3 ms (variance: 1 ms)',
  'Average decoding time: 1.25 ms',
  'Average frame queue delay: 0.40 ms',
  'Average rendering time (including monitor V-sync latency): 3.30 ms',
]

test('each preset launches stock Moonlight and reports are opt-in', () => {
  for (const profile of profiles) {
    const opts = {...profile,codec:'HEVC'}
    const command = deckCommand('pc',48189,opts,'Steam Big Picture')
    assert.ok(command.includes('pc:48189 "Steam Big Picture" --resolution '+opts.resolution+' --fps '+opts.fps))
    assert.ok(command.includes('--bitrate '+opts.rate*1000))
    assert.ok(command.includes(opts.hdr?' --hdr ':' --no-hdr '))
    assert.ok(command.includes('--game-optimization'))
    assert.ok(!command.includes('--performance-overlay'))
    const simple = shortcut(command,opts)
    assert.ok(!simple.includes('mktemp'))
    assert.ok(simple.endsWith('exec '+command+'\n'))
  }
  assert.equal(shortcut('',{}),'')
  assert.equal(shortcut('cmd',{report:true,resolution:'untrusted',fps:60}),'')
})

test('load only measured numbers, never infer success from a requested rate', () => {
  assert.equal(parseReport('Suncat target: 1280x800x60'),null)
  assert.equal(parseReport('x'.repeat(1024*1024+1)),null)
  const record = parseReport('00:00:04 - SDL Info (0): Video stream is 3840x2160x60 (format 0x1)\r\n'+metrics.join('\r\n'))
  assert.deepEqual(record.target,{width:3840,height:2160,fps:60})
  assert.deepEqual([record.incoming,record.decoded,record.rendered,record.host,record.loss,record.jitter,record.rtt,record.decode,record.queue,record.render],
    [60.01,59.98,59.94,2.3,0,0,3,1.25,.4,3.3])
  assert.match(observations(record)[0],/within 5%/)
  assert.equal(observations({...record,host:40,decoded:42,rendered:16,loss:1,jitter:2}).length,5)
  const next = parseReport(metrics.join('\n')+'\n'+metrics.slice(0,3).join('\n'))
  assert.equal(next.host,undefined)
  assert.equal(next.target,null)
  assert.ok(!JSON.stringify(next).includes('latency'))
  assert.match(observations({target:{fps:120},incoming:50,decoded:50,rendered:50})[0],/Fewer/)
  assert.deepEqual(observations(next),[])
})

test('the exported Bash shortcut strips private data and preserves the Flatpak exit status', {
  skip:process.platform!=='linux',
}, () => {
  const home = mkdtempSync(join(tmpdir(),'suncat test '))
  try {
    const bin = join(home,'bin')
    mkdirSync(bin)
    const summary='00:01:02 - SDL Info (0): Suncat effects: shifts 4, timed 51, skipped 2, upscaling 1, luma 48, bypass 0'
    const fake = ['#!/bin/bash','cat >&2 <<\'MOCK\'','Unrelated computer or token',summary+' PRIVATE',summary,...metrics,
      'Average decoding time: 0.0 ms PRIVATE','MOCK','exit 17'].join('\n')
    writeFileSync(join(bin,'flatpak'),fake,{mode:0o700})
    const opts = {...profiles[1],codec:'HEVC',overlay:true,report:true}
    const command = deckCommand('pc',48189,opts,'Desktop')
    assert.match(command,/--performance-overlay/)
    const shell = spawnSync('bash',['-s'],{encoding:'utf8',input:shortcut(command,opts),env:{HOME:home,PATH:bin+':/usr/bin:/bin'}})
    assert.equal(shell.status,17,shell.stderr)
    const dir = join(home,'Suncat')
    const file = join(dir,readdirSync(dir)[0])
    const content = readFileSync(file,'utf8')
    assert.equal(content,['Suncat target: 3840x2160x60',summary,...metrics,''].join('\n'))
    assert.equal(statSync(file).mode & 0o077,0)
    assert.equal(parseReport(content).rendered,59.94)
    assert.equal(parseReport(content).luma,48)
  } finally { rmSync(home,{recursive:true}) }
})

test('Lab shortcuts use a separate sandbox, exact launch flags and opt-in SDR controls', () => {
  const options = {...profiles[2],codec:'HEVC',preview:'gentle',dynamic:true,rebuild:true,report:true}
  const command = opts => deckCommand('gaming-pc',48189,opts,'Desktop')
  assert.match(command(options),/^flatpak run --env=PREFER_VULKAN=1 .*io\.github\.szaneer\.SuncatLab stream /)
  for (const flag of ['VIEW=1','TURN_DPS=96','SMOOTH_MS=16','PITCH_DPS=0','AUTO_AGE=1','UPSCALE=1'])
    assert.ok(command(options).includes('--env=SUNCAT_'+flag+' '))
  for (const invalid of [{hdr:true},{resolution:'1280x800'},{preview:'unsafe'},{dynamic:false,age:141},
                         {dynamic:false,age:19},{dynamic:false,age:'42;exit 1'}])
    assert.equal(command({...options,...invalid}),'')
  const direct = command({...options,dynamic:false,age:76,preview:'direct',rebuild:false})
  assert.ok(direct.includes('--env=SUNCAT_AGE_MS=76'))
  assert.doesNotMatch(direct,/SMOOTH_MS|AUTO_AGE|UPSCALE/)
  const detail = command({...options,preview:'off'})
  assert.ok(detail.includes('UPSCALE=1'))
  assert.doesNotMatch(detail,/VIEW=1|AUTO_AGE/)
  assert.match(command({...options,preview:'off',rebuild:false}),/^flatpak run com\.moonlight_stream\.Moonlight stream/)
})

test('parse bounded Lab counters and keep summaries separate across sessions', () => {
  const line = '00:02:04 - SDL Info (0): Suncat effects: shifts 0, timed 0, skipped 72, upscaling 1, luma 0, bypass 1'
  const result=parseReport([line,...metrics].join('\n'))
  assert.deepEqual([result.shifts,result.timed,result.skipped,result.upscaling,result.luma,result.bypass],[0,0,72,1,0,1])
  assert.equal(observations(result).length,3)
  for(const invalid of [line+' SECRET',line.replace('72','9'.repeat(14)),line.replace('bypass 1','bypass 7')])
    assert.equal(parseReport([invalid,...metrics].join('\n')).skipped,undefined)
  assert.equal(parseReport([line,...metrics,...metrics].join('\n')).bypass,undefined)
  assert.equal(parseReport([line,'Suncat target: 1280x800x60',...metrics].join('\n')).skipped,undefined)
})
