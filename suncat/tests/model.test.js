/** @file Host status, profile validation and desktop pairing tests. */
import { test } from 'node:test'
import assert from 'node:assert/strict'
import {
  profiles, modes, modeFor, enabled, writable, equalOptions, readHost, encoderName,
  displayName, addressFor, deckCommand, steamApp, pairPayload, friendlyName,
} from '../../src_assets/common/assets/web/suncat/model.js'

const id = 'a'.repeat(32)
const device = '{01234567-89ab-cdef-0123-456789abcdef}'
const now = '[2026-10-14 21:45:23.111]: '
const info = now + 'Info: '
const boot = info + 'Sunshine version: 2026.914.233613\n'
const probe = info + 'Currently available display devices:\r\n' +
  JSON.stringify([{device_id:device, friendly_name:'Suncat Panel', info:{primary:true}}],null,2) + '\r\n' +
  info + 'Trying encoder [nvenc]\nDevice Description : NVIDIA GeForce RTX\n' +
  info + 'Found H.264 encoder: h264_nvenc [nvenc]\n' + info + 'Found HEVC encoder: hevc_nvenc [nvenc]\n' +
  info + 'Found AV1 encoder: av1_nvenc [nvenc]\n'

test('only real startup facts and the active session are shown', () => {
  const host = readHost(boot + info + 'CLIENT CONNECTED\n' + boot + probe + info + 'Video encryption enabled\n' +
    info + 'CLIENT CONNECTED\n' + info + 'Creating encoder [hevc_nvenc]\n' + info + 'Streaming bitrate is 52000000\n' +
    info + 'Desktop resolution [3840x2160]\n' + info + 'Color coding: HDR (Rec. 2020)\n' + info + 'Opus initialized: 48 kHz')
  for (const [key, value] of Object.entries({sessions:1,gpu:'NVIDIA GeForce RTX',videoEncryption:true,codec:'HEVC',
    codecs:['H.264','HEVC','AV1'],audio:'Opus',bitrate:52000000,size:'3840 × 2160',color:'HDR',connectedAt:'2026-10-14 21:45:23'}))
    assert.deepEqual(host[key],value,key)
  assert.equal(encoderName(host.backend),'NVIDIA NVENC')
  assert.equal(displayName(host.displays,''),'Suncat Panel')
  assert.equal(displayName(host.displays,device),'Suncat Panel')
  assert.equal(displayName([],device),'Custom display')
  assert.equal(displayName([],''),'Primary display')
})

test('unknown, malformed and fatal log states stay conservative', () => {
  assert.equal(encoderName(''),'Unconfirmed')
  assert.deepEqual(readHost().codecs,[])
  assert.deepEqual(readHost(info+'Currently available display devices: [{}]').displays,[])
  assert.deepEqual(readHost(info+'Currently available display devices: [{').displays,[])
  assert.equal(readHost(now+'Fatal: Could not start').fatal,true)
  assert.equal(readHost(now+'Fatal: No output\n'+probe).fatal,false)
  const ended = readHost(info+'Video encryption enabled\n'+info+'CLIENT CONNECTED\n'+info+'CLIENT DISCONNECTED\n'+info+'CLIENT DISCONNECTED')
  assert.equal(ended.sessions,0)
  assert.equal(ended.videoEncryption,false)
  assert.equal(readHost(info+'Creating encoder [av1_nvenc]').codec,'AV1')
  assert.equal(readHost(info+'Creating encoder [libx264]').codec,'H.264')
  assert.equal(readHost(info+'Unable to initialize audio capture').audio,'Unavailable')
})

test('NVENC tuning preserves custom combinations', () => {
  assert.equal(modeFor({}),'standard')
  for (const [key,item] of Object.entries(modes))
    assert.equal(modeFor({nvenc_preset:item.preset, nvenc_twopass:item.pass}),key)
  assert.equal(modeFor({nvenc_preset:'6'}),'custom')
  for (const value of ['on','yes','True',1,'ENABLED']) assert.ok(enabled(value))
  assert.equal(enabled('disabled'),false)
  assert.deepEqual(writable({status:true,version:1,platform:'test',port:'48189'}),{port:'48189'})
  assert.ok(equalOptions({port:48189,version:'1',other:1},{other:'1',version:'2',port:'48189'}))
  assert.equal(equalOptions({x:'a'},{y:'a'}),false)
})

test('request labels stay bounded and cannot smuggle control characters into approval', () => {
  assert.equal(friendlyName(null),'')
  for (const name of ['', 'ROTH', 'Unknown', '😺'.repeat(33), '\n\u202e']) {
    assert.equal(friendlyName({name}),'Moonlight device')
  }
  assert.equal(friendlyName({name:'   Ma\u202ec\u2028Book   '}),'MacBook')
  assert.throws(()=>pairPayload([{id}],id,'Mac\u202e','0123'))
})

test('a PIN can identify only one request and leading zeros survive', () => {
  assert.deepEqual(pairPayload([{id}],id,' Steam Deck ','0024'),{pairing_id:id,name:'Steam Deck',pin:'0024'})
  for (const [list, request, name, pin] of [
    [[],id,'A','1234'], [[{id}],'b'.repeat(32),'Deck','1234'], [[{id}],'bad','Deck','1234'],
    [[{id}],id,'','0000'], [[{id}],id,'😺'.repeat(33),'0000'], [[{id}],id,'Deck','12a4'],
    [[{id}],id,'Deck','12345'], [[{id}],id,'Deck','12 4'],
  ]) assert.throws(()=>pairPayload(list,request,name,pin))
})

test('launch URIs are strictly numeric and bounded', () => {
  assert.equal(steamApp('  Example  ','100').cmd,'steam://rungameid/100')
  for (const key of ['','1&x','0','-1','4294967296','1\n2','12/34','001']) assert.throws(()=>steamApp('Title',key))
  for (const title of [' ','x'.repeat(81),'a\nb','a\0b']) assert.throws(()=>steamApp(title,'1'))
})

test('host, app and profile inputs cannot insert an arbitrary shell argument', () => {
  assert.equal(addressFor('pc.house.ts.net',48189),'pc.house.ts.net:48189')
  assert.equal(addressFor('10.0.0.18','48189'),'10.0.0.18:48189')
  assert.equal(addressFor('deck-pc',47989),'deck-pc:47989')
  for (const host of ['','-a','host name','999.1.1.1','1.1','x;exit','x\nwho','localhost:10','a..b',
    'a'.repeat(64),'http://x','$(who)','bad$code','host|echo','user@pc','::1','x>out'])
    assert.equal(addressFor(host,'48189'),'')
  for (const port of [-1,0,65536,':1', '123 xyz']) assert.equal(addressFor('pc',port),'')
  const opts = {...profiles[0],codec:'HEVC'}
  for (const bad of [{resolution:'1920x1080 --extra'},{fps:'120'},{rate:'1;exit'},{rate:151},{rate:4},{codec:'unknown'},{codec:'H.264',hdr:true}])
    assert.equal(deckCommand('pc','48189',{...opts,...bad},'Desktop'),'')
  assert.equal(deckCommand('pc','48189',opts,'Desktop && exit'),'')
})
