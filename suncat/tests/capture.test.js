/** @file Verify that diagnostics describe an observed capture and never rely on an initial encoder test. */
import assert from 'node:assert/strict'
import { test } from 'node:test'
import { readHost } from '../../src_assets/common/assets/web/suncat/model.js'
import { belowRate, compareCapture, rateLabel } from '../../src_assets/common/assets/web/suncat/capture.js'
import { observations } from '../../src_assets/common/assets/web/suncat/performance.js'

const log = (...events) => events.map(line=>'[2026-02-01 09:15:38.004]: Info: '+line).join('\r\n')
const probe = ['Sunshine version: test','Desktop resolution [3840x2160]','Display refresh rate [120Hz]',
  'Color coding: HDR (Rec. 2020 + SMPTE 2084 PQ)','Color depth: 10-bit','Found HEVC encoder: hevc_nvenc [nvenc]']
const live = ['CLIENT CONNECTED','Desktop resolution [2304x1426]','Desktop format [DXGI_FORMAT_B8G8R8A8_UNORM]',
  'Display refresh rate [32Hz]','Requested frame rate [60fps]','Creating encoder [hevc_nvenc]',
  'Color coding: SDR (Rec. 709)','Color depth: 10-bit']
const tv = {width:3840,height:2160,fps:60,hdr:true}

test('10-bit SDR at 32 Hz is never labeled HDR, 60 fps or native 4K', () => {
  const {capture} = readHost(log(...probe,...live))
  assert.deepEqual(capture,{width:2304,height:1426,refresh:32,requested:60,format:'B8G8R8A8',color:'SDR',depth:10,shared:false,gamepad:''})
  const report = compareCapture(capture,tv)
  assert.ok(report.small && report.slow && report.sdr && !report.unknown)
  assert.match(report.notes.join(' '),/10-bit SDR/)
  assert.match(report.title,/refresh/)
  const mobile = compareCapture(capture,{width:1280,height:800,fps:60,hdr:false})
  assert.ok(!mobile.small && mobile.slow && !mobile.sdr)
  assert.match(observations({target:{fps:60},incoming:31.85,rendered:31.8,decoded:31.8,loss:0,jitter:.16})[0],/Remote Desktop/)
  assert.doesNotMatch(observations({target:{fps:60},incoming:31,rendered:31,decoded:31,loss:3})[0],/Remote Desktop/)
})

test('startup, restart and connection boundaries exclude stale probe measurements', () => {
  assert.equal(readHost(log(...probe)).capture,null)
  assert.equal(readHost(log(...live,...probe)).capture,null)
  const ended = readHost(log(...live,'CLIENT DISCONNECTED','Desktop resolution [4096x2160]','Display refresh rate [120Hz]'))
  assert.equal(ended.sessions,0)
  assert.equal(ended.capture.width,2304)
  const fresh = readHost(log(...probe,...live,'CLIENT DISCONNECTED','CLIENT CONNECTED'))
  assert.ok(compareCapture(fresh.capture,tv).unknown)
  assert.equal(fresh.capture.requested,null)
  assert.equal(fresh.color,'')
  assert.equal(fresh.size,'')
  assert.equal(readHost(log(...live,'CLIENT CONNECTED','CLIENT DISCONNECTED')).capture.shared,true)
  const resized = readHost(log(...live,'Desktop resolution [1920x1080]'))
  assert.equal(resized.capture.refresh,null)
  assert.equal(resized.capture.depth,null)
  assert.equal(resized.capture.color,'')
})

test('fractional modes, unknown modes and HDR evidence stay distinct', () => {
  const frames = readHost(log('CLIENT CONNECTED','Desktop resolution [3840x2160]',
    'Display refresh rate [59.9401Hz]','Requested frame rate [60000/1001 exactly 59.9401 fps]',
    'Color coding: HDR (Rec. 2020 + SMPTE 2084 PQ)','Color depth: 10-bit')).capture
  assert.equal(frames.requested,60000/1001)
  assert.equal(rateLabel(frames.refresh),'59.94')
  assert.ok(!belowRate(frames.refresh,60) && !belowRate(119.88,120) && belowRate(59,60))
  assert.equal(compareCapture(frames,tv).title,'Source matches the target')
  assert.ok(compareCapture(frames,{...tv,fps:120}).slow)
  assert.ok(compareCapture({...frames,depth:null},tv).unknown)
  assert.ok(compareCapture({...frames,depth:8},tv).sdr)
  assert.equal(rateLabel(null),'Unknown')
  assert.ok(compareCapture(null,tv).unknown)
  const malformed = readHost(log(...live,'Requested frame rate [1/0 exactly 60 fps]','Display refresh rate [infHz]',
    'Color coding: private HDR','Color depth: 10-bit PRIVATE')).capture
  assert.equal(malformed.refresh,null)
  assert.equal(malformed.requested,null)
  assert.equal(malformed.color,'')
  assert.equal(malformed.depth,null)
  assert.ok(!JSON.stringify(malformed).includes('PRIVATE'))
})

test('driver failure during a game remains separate from the startup hardware check', () => {
  const warning = "Couldn't setup connection to ViGEm for gamepad support [E0000001]"
  const capture = readHost(log(...live,warning,'CLIENT DISCONNECTED').replace('Info: Could','Warning: Could')).capture
  assert.equal(capture.gamepad,'bus')
  assert.equal(readHost(log(warning,...live)).capture.gamepad,'')
  assert.equal(readHost(log(...live,"Couldn't add Gamepad to ViGEm connection [STATUS]")).capture.gamepad,'attach')
  assert.equal(readHost(log(...live,'Virtual HID Driver is selected but is unavailable or unlicensed')).capture.gamepad,'policy')
  assert.equal(readHost(log(...live,warning,'CLIENT DISCONNECTED','CLIENT CONNECTED')).capture.gamepad,'')
  assert.ok(!JSON.stringify(capture).includes('E0000001'))
})
