/** @file Regression tests for native dashboard requests, stale edits and error handling. */
import { test } from 'node:test'
import assert from 'node:assert/strict'
import { api, saveSettings, removeApp } from '../../src_assets/common/assets/web/suncat/api.js'
import { awayRate, profiles, deckCommand, tailnetAddress, wireAddress } from '../../src_assets/common/assets/web/suncat/model.js'

/** @brief Queue deterministic responses. Reject any network access outside the test fixture. */
function scenario(t, replies) {
  const sent = []
  t.mock.method(globalThis, 'fetch', async (url, init) => {
    assert.ok(url.startsWith('/api/'))
    assert.equal(init.credentials,'same-origin')
    assert.equal(init.cache,'no-store')
    assert.equal(init.redirect,'error')
    assert.ok(init.signal instanceof AbortSignal)
    sent.push({url, ...init})
    const response = replies.shift()
    assert.notEqual(response, undefined, 'Unexpected API call ' + url)
    if (response instanceof Error) throw response
    return typeof response === 'string' ? new Response(response) : Response.json(response[1],{status:response[0]})
  })
  t.after(() => assert.equal(replies.length,0))
  return sent
}

test('no credential caching, redirect following, or unsolicited token requests', async t => {
  const sent = scenario(t, ['host log', [200,{status:true}], ''])
  assert.equal(await api('logs'),'host log')
  assert.ok((await api('clients/update','POST',{enabled:true})).status)
  assert.equal(await api('restart','POST'),undefined)
  assert.equal(sent[0].headers.Accept, 'text/plain')
  assert.equal(sent[0].body, undefined)
  assert.equal(sent[1].headers['Content-Type'], 'application/json')
  assert.equal(sent[1].body,JSON.stringify({enabled:true}))
  assert.equal(sent[1].headers['X-CSRF-Token'],undefined)
})

test('only explicit rejection before a write permits one token refresh',async t => {
  const bad = [400,{error:'Missing CSRF token'}]
  const sent = scenario(t, [bad,[200,{csrf_token:'fixture'}],bad])
  await assert.rejects(api('config','POST',{port:48189}),/Missing CSRF token/)
  assert.deepEqual(sent.map(s=>s.url),['/api/config','/api/csrf-token','/api/config'])
  assert.equal(sent[1].method,'GET')
  assert.equal(sent[2].headers['X-CSRF-Token'],'fixture')
  assert.equal(sent[2].body,sent[0].body)
})

test('timeouts, missing permissions and ambiguous changes are never retried', async t => {
  const sent = scenario(t, [
    [401,{error:'test'}],[403,{}],[500,{error:'conflict'}],'invalid',
    [200,{status:false}],[200,{status:false,error:'could not write'}],
    new TypeError('offline'), new DOMException('Test timeout','AbortError'),
  ])
  for (const error of [/Sign in again/,/host PC/,/conflict/,/HTTP 200/,/Pairing failed/,/could not write/,/reach the host/,/timed out/])
    await assert.rejects(api(sent.length===4?'pin':'config','POST',{}),error)
  assert.equal(sent.length,8)
})

test('settings preserve unfamiliar keys and confirm the exact result', async t => {
  const original = {version:'old',status:true,port:'48189',upnp:'disabled',extra:'keep',max_bitrate:'10'}
  const expected = {port:'48189',upnp:'disabled',extra:'keep',nvenc_preset:'1'}
  const sent = scenario(t, [[200,original],[200,{status:true}],[200,{...expected,status:true,version:'new'}]])
  const result = await saveSettings(original,{max_bitrate:'',nvenc_preset:'1'})
  assert.deepEqual(JSON.parse(sent[1].body),expected)
  assert.equal(result.version,'new')
})

test('settings reject stale snapshots, unexpected readback and library index changes',async t => {
  const apps = [{name:'A'},{name:'B'}]
  const sent = scenario(t,[[200,{name:'other'}],[200,{name:'first'}],[200,{status:true}],[200,{name:'first'}],
                          [200,{apps:[...apps].reverse()}],[200,{apps}],[200,{apps}],[200,{status:true}]])
  await assert.rejects(saveSettings({name:'first'},{name:'changed'}),/another window/)
  assert.equal(sent.length,1)
  await assert.rejects(saveSettings({name:'first'},{name:'changed'}),/did not match/)
  await assert.rejects(removeApp(apps,0),/library changed/)
  await assert.rejects(removeApp(apps,3),/library changed/)
  assert.equal(sent.filter(req=>req.method==='DELETE').length,0)
  await removeApp(apps,1)
  assert.equal(sent.at(-1).url,'/api/apps/1')
  assert.equal(sent.at(-1).method,'DELETE')
})

test('Tailscale shortcut never reuses a home IP or overrides Moonlight remote detection', () => {
  for (const addr of ['100.64.0.1','100.127.255.254','gaming-pc','pc.example.ts.net']) assert.ok(tailnetAddress(addr),addr)
  for (const addr of ['100.63.1.1','100.128.1.1','100.099.10.1','192.168.1.10','localhost:48189','pc.test.com','a;echo','192.168.1.1/24','::1',null])
    assert.equal(tailnetAddress(addr),false,String(addr))
  for (const [index, rate] of [[0,10],[1,40],[2,20]]) {
    const profile = profiles[index]
    assert.equal(awayRate(profile.resolution,profile.fps),rate)
    const away = {...profile,away:true,response:true,rate,codec:'HEVC'}
    const command = deckCommand('gaming-pc',48189,away,'Desktop')
    assert.match(command,/--no-vsync --no-frame-pacing/)
    assert.ok(command.includes('--bitrate '+rate*1000))
    assert.ok(!command.includes('--packet-size'))
    assert.equal(deckCommand('10.10.10.10',48189,away,'Desktop'),'')
  }
})

test('WireGuard shortcuts take only a private tunnel address, with no key or endpoint fields', () => {
  const profile = {...profiles[0], route:'wire', rate:10, codec:'HEVC'}
  for (const address of ['10.0.1.2','172.16.0.1','172.31.255.1','192.168.42.4']) {
    assert.equal(wireAddress(address),true)
    const cmd = deckCommand(address,48189,profile,'Desktop')
    assert.ok(cmd.includes(address+':48189') && cmd.includes('--bitrate 10000'))
    assert.ok(!cmd.includes('--packet-size'))
  }
  for (const address of ['10.1.1','010.0.1.0','172.32.0.1','192.1.1.1','100.69.1.1','example','10.0.0.1:123',
    '10.3.1.1/16','10.0.0.1;yes','[Interface]','0.0.0.0','127.0.0.1','::1',null]) {
    assert.equal(wireAddress(address),false,String(address))
    assert.equal(deckCommand(address,48189,profile,'Desktop'),'')
  }
  assert.equal(deckCommand('10.0.0.1',48189,{...profile,route:'unknown'},'Desktop'),'')
})
