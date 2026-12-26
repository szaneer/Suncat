<script setup>
/**
 * @file Authenticated Suncat dashboard. All network calls terminate at this Sunshine host.
 * While hidden, the native viewer can refresh only the small list of pending requests.
 */
import { computed, ref, shallowRef, onMounted, onBeforeUnmount } from 'vue'
import {
  ChartNoAxesCombined, Plus, ChevronRight, ArrowRight, ArrowUpRight, Check, Copy, RefreshCw, LoaderCircle,
  LayoutGrid, Gamepad2, Monitor, Laptop, Smartphone, Tv, Eclipse, Cpu, Radio, Settings2,
  ShieldCheck, Activity, CircleAlert, WifiOff, Info,
  Trash2, Pause, Play, MonitorSmartphone, Link2,
  Layers, Zap, Unplug,
} from '@lucide/vue'
import { appearance, choose } from './appearance.js'
import { api, removeApp, saveSettings } from './api.js'
import { readHost, encoderName, profiles, displayName, steamApp, addressFor, tailnetAddress, wireAddress, enabled, friendlyName } from './model.js'
import Scene from './Scene.vue'
import Performance from './Performance.vue'
import Capture from './Capture.vue'
import { belowRate, rateLabel } from './capture.js'
import Settings from './Settings.vue'
import Pairing from './Pairing.vue'
import Target from './Target.vue'
import Modal from './Modal.vue'
import mark from './mark.svg'

const navigation = [
  ['overview', 'Overview', LayoutGrid], ['devices', 'Devices', MonitorSmartphone],
  ['library', 'Library', Gamepad2], ['settings', 'Settings', Settings2],
]
const icons = {deck:Gamepad2, tv:Tv, fast:Zap}
const config = shallowRef({}), host = shallowRef(readHost()), input = shallowRef({})
const apps = shallowRef([]), requests = shallowRef([]), devices = shallowRef([])
const path = location.pathname.replace(/\/$/, '')
const page = ref(path === '/clients' ? 'devices' : 'overview')
const dialog = ref(path === '/pin' ? 'pair' : ''), target = ref(profiles[0])
const pending = ref(null), busy = ref(false), loading = ref(true), offline = ref(false)
const error = ref(''), notice = ref(''), saved = ref(false)
const game = ref(''), steamId = ref(''), settings = ref(null), refreshing = ref(false)
const hostName = computed(() => config.value.sunshine_name || 'This PC')
const port = computed(() => config.value.port || '47989')
// Added to authenticated HTML (never to public assets) by the optional Windows launcher.
const lan = document.querySelector('meta[name="suncat-address"]')?.content || ''
const address = computed(() => lan || (config.value.bind_address && config.value.bind_address !== '0.0.0.0' ? config.value.bind_address : ''))
const hint = name => document.querySelector('meta[name="suncat-' + name + '"]')?.content ?? ''
const localOnly = hint('local-only') === '1'
const viewer = hint('managed') === '1' && !localOnly ? window.chrome?.webview : null
const requested = ref('')
// Sunshine lists pending requests in expiry order, oldest first.
const latest = computed(() => requests.value.at(-1))
let checkingPairs = false
const routes = {
  tail: tailnetAddress(hint('tail')) ? hint('tail') : '',
  wire: wireAddress(hint('wire')) ? hint('wire') : '',
  first: 'home',
}
if (['tail','wire'].includes(hint('route')) && routes[hint('route')]) routes.first = hint('route')
const endpoints = computed(() => [
  {name:'At home', value:routes.first === 'home' && hint('home') !== 'off' ? addressFor(address.value, port.value) : ''},
  {name:'Tailscale', value:addressFor(routes.tail, port.value)},
  {name:'Tailscale', value:!routes.tail && tailnetAddress(hint('detected-tail')) ? addressFor(hint('detected-tail'), port.value) : '', detected:true},
  {name:'WireGuard', value:addressFor(routes.wire, port.value)},
].filter(item => item.value))
const endpoint = computed(() => endpoints.value[0]?.value ?? '')
const display = computed(() => displayName(host.value.displays, config.value.output_name))
const capture = computed(() => host.value.capture)
const slowSource = computed(() => !offline.value && !localOnly && !capture.value?.shared &&
  belowRate(capture.value?.refresh, capture.value?.requested))
const gamepadIssue = computed(() => ({
  bus:'Windows could not connect to ViGEmBus.',
  attach:'Windows could not create a virtual gamepad.',
  policy:'The selected Virtual HID Driver is unavailable or unlicensed.',
})[capture.value?.gamepad] || '')
const active = computed(() => host.value.sessions > 0 && !offline.value)
const failed = computed(() => host.value.fatal && !active.value)
const heading = computed(() => offline.value ? 'Host unreachable' : localOnly ? 'Dashboard only' : active.value ? 'Streaming now' :
  failed.value ? 'Check your host' : !host.value.backend ? 'Host online' : 'Ready to stream')
const privacy = computed(() => config.value.origin_web_ui_allowed === 'pc' ? 'Local admin' :
  config.value.origin_web_ui_allowed === 'wan' ? 'Remote admin' : 'LAN admin')
const controllerMissing = computed(() => config.value.platform === 'windows' && input.value.vigembus &&
  !input.value.vigembus.version_compatible && !input.value.virtualhid?.version_compatible &&
  (config.value.controller == null || enabled(config.value.controller)))
let toastTimer, pollTimer, stopped = false, nextFullRead = 0, nextLogRead = 0, seq = 0

/** @brief Show a short, accessible result. Never include a PIN or credentials. */
function toast(message) {
  clearTimeout(toastTimer)
  notice.value = message
  toastTimer = setTimeout(() => { notice.value = '' }, 3600)
}

/** @brief Keep idle polling light. Suspend it on hidden tabs. */
function schedule() {
  clearTimeout(pollTimer)
  if (!document.hidden && !stopped && !busy.value)
    pollTimer = setTimeout(() => refresh(false), offline.value ? 6500 : dialog.value === 'pair' ? 1600 : 4500)
}

/** @brief Refresh pairing requests quickly and query larger resources only when due. */
async function refresh(full = true) {
  if (busy.value || stopped) return
  const ticket = ++seq
  refreshing.value = full || offline.value
  clearTimeout(pollTimer)
  try {
    const read = full || offline.value || Date.now() >= nextFullRead
    const activity = read || Date.now() >= nextLogRead
    const [req, data, logs] = await Promise.all([
      api('pin'),
      read ? Promise.all([api('config'), api('clients/list'), api('apps')]) : null,
      activity ? api('logs').catch(() => '') : null,
    ])
    if (stopped || ticket !== seq) return
    received(req.pairings)
    if (data) {
      const [options, clients, library] = data
      config.value = options
      devices.value = clients.named_certs || []
      apps.value = library.apps || []
      nextFullRead = Date.now() + 60000
      if (options.platform === 'windows') {
        api('virtual-input/status').then(value => {
          if (!stopped && ticket === seq) input.value = value
        }).catch(() => { /* Optional input driver status. */ })
      }
    }
    if (logs !== null) {
      host.value = readHost(logs)
      // The stock API supplies the entire log. Reduce polling for long sessions.
      nextLogRead = Date.now() + (logs.length > 1048576 ? 60000 : 12000)
    }
    offline.value = false
  } catch {
    if (ticket === seq) {
      offline.value = true
      requests.value = []
    }
  } finally {
    if (ticket === seq) {
      refreshing.value = loading.value = false
      schedule()
    }
  }
}

/** @brief Only a pending request ID, bounded address and untrusted label reach the Windows tray. */
function received(entries) {
  requests.value = Array.isArray(entries) ? entries : []
  if (!viewer) return
  if (!requests.value.length) {
    viewer.postMessage('no-pairing')
    return
  }
  const request = latest.value
  if (!/^[0-9a-f]{32}$/.test(request.id) || !/^[0-9.]{7,15}$/.test(request.address)) return
  const name = friendlyName(request).replace(/[^a-zA-Z0-9 _()-]/g, '').trim().slice(0,42)
  viewer.postMessage(['pair', request.id, request.address, name].join('|'))
}

/** @brief The native viewer can ask only for a pending-list refresh or for a review, never approval. */
async function nativeMessage(event) {
  if (!viewer || stopped || busy.value || typeof event.data !== 'string') return
  if (event.data === 'check-pairing') {
    if (checkingPairs || (!document.hidden && document.hasFocus()) || dialog.value === 'confirm') return
    checkingPairs = true
    const ticket = seq
    try {
      const data = await api('pin')
      if (!stopped && ticket === seq) received(data.pairings)
    } catch { /* The normal foreground refresh reports a disconnected host. */ }
    finally { checkingPairs = false }
    return
  }
  const match = /^review-pairing:([a-f0-9]{32})?$/.exec(event.data)
  if (!match || (dialog.value && dialog.value !== 'pair')) return
  requested.value = match[1] || ''
  if (dialog.value !== 'pair') open('pair')
  else refresh(false)
}

/** @brief Navigate without silently discarding unsaved encoder or display edits. */
function navigate(to) {
  if (page.value === to) return
  if (settings.value?.dirty && !window.confirm('Discard unsaved settings?')) return
  page.value = to
  document.title = navigation.find(([id]) => id === to)[1] + ' · Suncat'
  history.replaceState(null, '', '/#' + to)
  window.scrollTo({ top: 0, behavior: 'instant' })
  refresh()
}

/** @brief Open one task at a time and preserve its initiating selection. */
function open(name, payload = null) {
  error.value = ''
  pending.value = payload
  dialog.value = name
  if (name === 'pair') refresh(false)
  if (name === 'add') game.value = steamId.value = ''
}

/** @brief Clear transient modal state, including the direct /pin route. */
function close() {
  dialog.value = error.value = ''
  requested.value = ''
  pending.value = null
  if (/^\/pin\/?$/.test(location.pathname)) history.replaceState(null, '', '/')
}

/** @brief Run a guarded write, keeping errors in context instead of discarding the form. */
async function perform(action, message) {
  if (busy.value) return
  busy.value = true
  seq++
  clearTimeout(pollTimer)
  try {
    await action()
    close()
    toast(message)
  } catch (e) { error.value = e.message }
  finally {
    busy.value = false
    refresh()
  }
}

/** @brief Try to copy the actual connection string, leaving text selectable on failure. */
async function copyAddress() {
  try {
    await navigator.clipboard.writeText(endpoint.value)
    toast('Address copied')
  } catch { toast('Select the address and copy it manually') }
}

/** @brief Append a bounded Steam URI. Advanced non-Steam commands stay in Sunshine. */
function addGame() {
  perform(async () => {
    const app = steamApp(game.value, steamId.value)
    const existing = (await api('apps')).apps
    if (existing.some(item => item.name.toLowerCase() === app.name.toLowerCase() || item.cmd === app.cmd))
      throw new Error('This game or name is already in your library.')
    await api('apps', 'POST', app)
  }, 'Game added to Moonlight')
}

/** @brief Confirm a single disruptive operation on the selected resource. */
function confirmAction() {
  const {kind, value, index, list} = pending.value
  const actions = {
    pause: [() => api('clients/update','POST',{uuid:value.uuid, enabled:false}), 'Device paused'],
    enable: [() => api('clients/update','POST',{uuid:value.uuid, enabled:true}), 'Device enabled'],
    forget: [async () => {
      // Disable first since unpairing alone need not end a running session.
      if (value.enabled !== false) await api('clients/update','POST',{uuid:value.uuid,enabled:false})
      await api('clients/unpair','POST',{uuid:value.uuid})
    }, 'Device unpaired'],
    remove: [() => removeApp(list, index), 'Removed from Moonlight'],
    end: [() => api('apps/close','POST'), 'Close request sent'],
  }
  perform(...actions[kind])
}

/** @brief Persist a reviewed diff. The operator chooses when to interrupt the host. */
function apply() {
  const {config: initial, changes} = pending.value
  perform(async () => {
    config.value = await saveSettings(initial, changes)
    try { sessionStorage.setItem('suncat-restart', '1') } catch { /* No storage. */ }
    saved.value = true
    page.value = 'overview'
    history.replaceState(null, '', '/')
  }, 'Settings saved')
}

/** @brief Ask Sunshine to restart, then verify a fresh host start using its log header. */
async function restart() {
  if (busy.value || active.value) return
  busy.value = true
  clearTimeout(pollTimer)
  seq++
  try {
    const log = await api('logs')
    const previous = log.split('\n')[0]
    if (readHost(log).sessions) throw new Error('A stream is active. Disconnect before restarting.')
    try { await api('restart','POST') } catch (e) {
      if (!e.message.includes('reach the host') && !e.message.includes('timed out')) throw e
    }
    for (let i = 0; i < 20; i++) {
      await new Promise(resolve => setTimeout(resolve, 1100))
      try {
        const latest = await api('logs')
        if (latest && latest.split('\n')[0] !== previous) {
          try { sessionStorage.removeItem('suncat-restart') } catch { /* No storage. */ }
          saved.value = false
          close()
          toast('Host restarted')
          return
        }
      } catch { /* Web service is being restarted. */ }
    }
    error.value = 'Restart not confirmed. Open Suncat again on the gaming PC.'
  } catch (e) { error.value = e.message }
  finally { busy.value = false; refresh() }
}

/** @brief Use device names solely to choose a pictogram. */
function deviceIcon(name) {
  if (/deck|ally|handheld|legion go/i.test(name)) return Gamepad2
  if (/phone|android|ipad|tablet/i.test(name)) return Smartphone
  if (/tv|shield/i.test(name)) return Tv
  return Laptop
}

/** @brief Return to the home page after pairing and get the authoritative client list. */
function paired(message) {
  close()
  toast(message)
  refresh()
}

/** @brief Pause all polling in background tabs. */
function visibility() {
  if (document.hidden) clearTimeout(pollTimer)
  else refresh()
}

onMounted(() => {
  if (navigation.some(([id]) => id === location.hash.slice(1))) page.value = location.hash.slice(1)
  try { saved.value = !!sessionStorage.getItem('suncat-restart') } catch { /* No storage. */ }
  document.addEventListener('visibilitychange', visibility)
  viewer?.addEventListener('message', nativeMessage)
  refresh()
})
onBeforeUnmount(() => {
  stopped = true
  clearTimeout(toastTimer)
  clearTimeout(pollTimer)
  document.removeEventListener('visibilitychange', visibility)
  viewer?.removeEventListener('message', nativeMessage)
})
</script>

<template>
  <header>
    <div class="wrap header">
      <a class="brand" href="/" @click.prevent="navigate('overview')"><img :src="mark" alt=""/>Suncat</a>
      <nav aria-label="Host">
        <button v-for="[id, title, icon] in navigation" :key="id" :aria-current="page===id ? 'page' : undefined" @click="navigate(id)">
          <component :is="icon"/>{{ title }}
          <span v-if="id==='devices' && requests.length" class="dot"></span>
        </button>
      </nav>
      <div class="tools">
        <button :class="['local',{'warning':config.origin_web_ui_allowed==='wan'}]" @click="open('health')">
          <ShieldCheck/>{{ privacy }}</button>
        <span class="divider" aria-hidden="true"/>
        <button class="icon" aria-label="Refresh host" title="Refresh host" :disabled="refreshing" @click="refresh()"><RefreshCw :class="{spin:refreshing}"/></button>
      </div>
    </div>
  </header>

  <main class="wrap main">
    <div class="blank" v-if="loading"><LoaderCircle class="spin"/> Connecting to Sunshine…</div>
    <template v-else>
      <div v-if="offline" class="banner red" role="alert">
        <WifiOff/>Host unavailable. Check that Suncat is running on your PC.
        <button @click="refresh()" class="text">Retry</button>
      </div>
      <div v-if="saved" class="banner">
        <RefreshCw/>{{ active ? 'Settings saved. Disconnect before restarting.' : 'Restart the host to apply saved settings.' }}
        <button @click="open('restart')" class="text" :disabled="active || offline">Restart</button>
      </div>
      <div v-if="requests.length && !localOnly" class="banner" role="status">
        <MonitorSmartphone/><span>Pairing request from <strong><bdi>{{ friendlyName(latest) }}</bdi></strong> · {{ latest.address }}
        <template v-if="requests.length > 1"> and {{ requests.length - 1 }} more</template></span>
        <button @click="open('pair')" class="text">Review <ArrowRight/></button>
      </div>

      <template v-if="page === 'overview'">
        <section class="hero panel">
          <div class="art">
            <Scene/>
            <div class="hero-copy">
              <div class="hostname"><span :class="['dot',{bad:offline || failed}]"/>{{ hostName }}</div>
              <h1 aria-live="polite">{{ heading }}</h1>
              <p v-if="offline">Start the host on your gaming PC and try again.</p>
              <p v-else-if="localOnly">Streaming is off. Stop the dashboard in the launcher, then start Suncat when you’re ready to play.</p>
              <p v-else-if="failed">Sunshine reported a startup error. Check the display and encoder.</p>
              <p v-else-if="active">{{ host.codec || 'Video' }}{{ host.color ? ' · ' + host.color : '' }}{{ host.audio ? ' · Audio ' + host.audio : '' }} · Connected at {{ host.connectedAt.slice(11,16) }}</p>
              <p v-else-if="requests.length">A Moonlight device is waiting for your approval.</p>
              <p v-else-if="devices.some(d=>d.enabled!==false)">Pick a game in Moonlight on a paired device.</p>
              <p v-else>Pair a Moonlight device to start playing.</p>
              <div class="hero-actions">
                <button v-if="offline" class="primary" @click="refresh()"><RefreshCw/>Retry</button>
                <button v-else-if="localOnly" class="primary" @click="navigate('settings')"><Settings2/>Host settings</button>
                <button v-else-if="failed" class="primary" @click="open('health')"><Activity/>Diagnostics</button>
                <button v-else-if="active && !requests.length" class="secondary" @click="open('confirm',{kind:'end', title:'End the session?', description:'Save your game first. Sunshine will close the running app and may disconnect all players.'})"><Unplug/>End session</button>
                <button v-else class="primary" @click="open('pair')"><Plus v-if="!requests.length"/><Link2 v-else/>{{ requests.length ? 'Review request' : 'Pair device' }}</button>
                <button v-if="endpoint && !localOnly" class="address" title="Copy Moonlight address" @click="copyAddress">{{ endpoint }} <Copy/></button>
                <button v-else-if="!localOnly" class="text guide" @click="open('connect')">Connection guide <ChevronRight/></button>
              </div>
            </div>
          </div>
          <div class="facts">
            <div><Cpu/><div><small>Encoder</small><strong>{{ encoderName(host.backend) }}</strong></div></div>
            <div><Layers/><div><small>Video codecs</small><strong>{{ host.codecs.join(' · ') || 'Unconfirmed' }}</strong></div></div>
            <div><Monitor/><div><small>Capture display</small><strong :title="display">{{ display }}</strong></div></div>
            <div><Radio/><div><small>{{ active && host.bitrate ? 'Encoder target' : 'Stream port' }}</small><strong>{{ active && host.bitrate ? (host.bitrate / 1e6).toFixed(1)+' Mbps' : port }}</strong></div></div>
          </div>
        </section>
        <div v-if="slowSource" class="banner amber source-alert">
          <Monitor/>
          <span>{{active ? 'Current stream' : 'Last stream'}} · {{rateLabel(capture.refresh)}} Hz source for a {{rateLabel(capture.requested)}} fps request</span>
          <button class="text" @click="open('capture')">Check source <ChevronRight/></button>
        </div>
        <div class="dashboard">
          <section class="panel pad targets">
            <div class="row"><h2>Deck shortcuts</h2>
              <button class="icon" aria-label="About Deck shortcuts" title="About Deck shortcuts" @click="open('connect')"><Info/></button>
            </div>
            <div class="list">
              <button class="item" v-for="p in profiles" :key="p.id" @click="target=p;open('target')">
                <span :class="['tile',p.id]"><component :is="icons[p.id]"/></span>
                <span class="fill"><strong>{{p.label}}</strong><small>{{p.resolution.replace('x',' × ')}} · {{p.fps}} fps · {{p.hdr?'HDR':'SDR'}}</small></span>
                <span class="rate">{{p.rate}} Mbps</span><ChevronRight/>
              </button>
            </div>
          </section>
          <section class="panel pad companions">
            <div class="row"><h2>Paired devices <span class="count">{{devices.length}}</span></h2>
              <button v-if="devices.length" class="text" @click="navigate('devices')">Manage <ChevronRight/></button>
              <button v-else class="icon" aria-label="Add a device" :disabled="offline || localOnly" @click="open('pair')"><Plus/></button>
            </div>
            <div class="empty" v-if="!devices.length">
              <div class="empty-icon"><MonitorSmartphone/></div>
              <strong>{{ offline ? 'Unable to load devices' : 'No devices paired' }}</strong>
              <p>{{ offline ? 'Refresh once the host is online.' : 'Approved devices will appear here.' }}</p>
            </div>
            <div v-else class="list">
              <button class="item" v-for="d in devices.slice(0,3)" :key="d.uuid" @click="navigate('devices')">
                <span class="tile"><component :is="deviceIcon(d.name)"/></span>
                <span class="fill"><strong>{{d.name || 'Moonlight device'}}</strong><small>{{d.enabled===false ? 'Access paused' : 'Paired with this host'}}</small></span>
                <span v-if="d.enabled!==false" class="tag"><ShieldCheck/>Allowed</span><ChevronRight/>
              </button>
            </div>
              <button v-if="devices.length && devices.length<3 && !localOnly" class="dashed" :disabled="offline" @click="open('pair')"><Plus/> Pair another device</button>
          </section>
        </div>
        <div v-if="gamepadIssue || controllerMissing" class="banner amber source-alert"><CircleAlert/>
          <span>{{ gamepadIssue || 'No compatible gamepad driver detected.' }}</span>
          <button class="text" @click="open('gamepad')">Check input <ChevronRight/></button></div>
      </template>

      <template v-else-if="page==='devices'">
        <div class="page-title"><h1>Devices</h1><button class="primary" :disabled="offline || localOnly" @click="open('pair')"><Plus/> Pair device</button></div>
        <section class="panel pad">
          <h2>Paired devices <span class="count">{{devices.length}}</span></h2>
          <div class="empty" v-if="!devices.length"><MonitorSmartphone class="big"/><strong>No paired devices</strong><p>{{ localOnly ? 'Start the streaming host before pairing.' : 'Start pairing in Moonlight, then enter the PIN here.' }}</p></div>
          <div class="list">
            <div v-for="d in devices" :key="d.uuid" class="item">
              <span class="tile"><component :is="deviceIcon(d.name)"/></span>
              <span class="fill"><strong>{{d.name || 'Moonlight device'}}</strong><small>{{d.enabled===false?'Paused':'Allowed'}} · ID {{d.uuid.slice(0,8)}}</small></span>
              <button class="secondary compact" :disabled="offline" @click="open('confirm',{kind:d.enabled===false?'enable':'pause', value:d,title:d.enabled===false?'Allow this device?':'Pause access?',description:d.enabled===false?'This device will be able to see and control your PC again.':'This ends its active session. Save your game first. You can enable access again later.'})">
                <Play v-if="d.enabled===false"/><Pause v-else/>{{d.enabled===false?'Enable':'Pause'}}
              </button>
              <button class="icon danger" title="Unpair" :aria-label="'Unpair '+d.name" :disabled="offline" @click="open('confirm',{kind:'forget', value:d,title:'Unpair this device?',description:'The current session will end. To reconnect later, you will need to enter a new PIN.'})"><Trash2/></button>
            </div>
          </div>
        </section>
        <button class="link-row muted" @click="open('wake')"><Radio/> Wake the host from sleep <ChevronRight/></button>
      </template>

      <template v-else-if="page==='library'">
        <div class="page-title"><h1>Library</h1><button class="primary" :disabled="offline" @click="open('add')"><Plus/> Add game</button></div>
        <section class="panel pad">
          <div class="row"><h2>Available in Moonlight</h2><a href="/apps" class="text">Advanced <ArrowUpRight/></a></div>
          <div class="empty" v-if="!apps.length"><Gamepad2 class="big"/><strong>No launch options</strong><p>Add a Steam game, or open Advanced to add a desktop app.</p></div>
          <div class="list">
            <div v-for="(app,idx) in apps" :key="idx" class="item">
              <span class="tile"><Gamepad2 v-if="app.cmd || app.detached?.length"/><Monitor v-else/></span>
              <span class="fill"><strong>{{app.name}}</strong>
                <small>{{app.cmd?.startsWith('steam://') ? 'Steam' : app.cmd || app.detached?.length ? 'Application' : 'Desktop session'}}</small>
              </span>
              <a class="text" href="/apps">Edit <ArrowUpRight/></a>
              <button class="icon danger" :aria-label="'Remove '+app.name" title="Remove" :disabled="offline" @click="open('confirm',{kind:'remove', index:idx, list:apps, value:app, title:'Remove from Moonlight?',description:'The game stays installed on this PC. Its launch settings will be removed from the host.'})"><Trash2/></button>
            </div>
          </div>
        </section>
      </template>

      <Settings v-else-if="config.platform" ref="settings" :host="host" :input="input" :config="config" :offline="offline" @review="open('review',$event)"/>
    </template>
  </main>

  <footer class="wrap">
    <span>Suncat <span class="muted">/</span> Sunshine {{config.version || ''}}</span>
    <div>
      <button @click="open('appearance')"><Eclipse/> Appearance</button>
      <button @click="open('wake')"><Radio/> Wake-on-LAN</button>
      <button @click="open('health')"><Activity/> Diagnostics</button>
      <a href="/config">Advanced <ArrowUpRight/></a>
    </div>
  </footer>

  <Pairing v-if="dialog==='pair' && !loading && !localOnly" :requests="requests" :name="hostName" :endpoints="endpoints" :offline="offline"
    :requested="requested" :managed="hint('managed') === '1'" @close="close" @complete="paired" @refresh="refresh()"/>
  <Target v-if="dialog==='target'" :profile="target" :address="address" :routes="routes" :port="port" :apps="apps" :codecs="host.codecs" @close="close"/>
  <Modal v-if="dialog==='confirm'" :title="pending.title" :busy="busy" @close="close">
    <strong v-if="pending.value" class="break">{{pending.value.name}}</strong><p>{{ pending.description }}</p>
    <p v-if="error" role="alert" class="error">{{error}}</p>
    <div class="actions"><button class="secondary" :disabled="busy" @click="close">Cancel</button>
      <button :class="pending.kind==='enable'?'primary':'destructive'" :disabled="busy" @click="confirmAction">{{({enable:'Enable',pause:'Pause access',forget:'Unpair',remove:'Remove',end:'End session'})[pending.kind]}}</button>
    </div>
  </Modal>
  <Modal v-if="dialog==='add'" title="Add a Steam game" :busy="busy" @close="close">
    <form @submit.prevent="addGame">
      <label>Game name<input v-model="game" maxlength="80" placeholder="Name in Moonlight" autofocus required/></label>
      <label>Steam app ID<input v-model="steamId" inputmode="numeric" pattern="[1-9][0-9]{0,9}" required placeholder="123456"/>
        <small>Use the number after /app/ in the game’s Steam Store address.</small>
      </label>
      <p role="alert" class="error" v-if="error">{{error}}</p>
      <div class="actions"><a href="/apps" class="text">Other apps <ArrowUpRight/></a>
        <button class="primary" :disabled="busy || !steamId || !game.trim()"><Plus/>Add game</button></div>
    </form>
  </Modal>
  <Modal v-if="dialog==='review'" title="Review changes" label="Host settings" :busy="busy" @close="close">
    <div class="status-list"><div v-for="(val,key) in pending.changes" :key="key"><span class="break">{{key.replaceAll('_',' ')}}</span><b class="break">{{val || 'Default'}}</b></div></div>
    <p class="small">Sunshine rewrites the settings file when saving, including any custom formatting or comments. Restart separately when you’re ready.</p>
    <p v-if="error" class="error" role="alert">{{error}}</p>
    <div class="actions"><button class="secondary" :disabled="busy" @click="close">Cancel</button><button class="primary" :disabled="busy" @click="apply">Save settings</button></div>
  </Modal>
  <Modal v-if="dialog==='restart'" title="Restart the host?" :busy="busy" @close="close">
    <p>Save any running game first. The stream and dashboard will be unavailable while the host restarts.</p>
    <p v-if="error" class="error" role="alert">{{error}}</p>
    <div class="actions"><button class="secondary" :disabled="busy" @click="close">Later</button><button class="primary" :disabled="busy || active || offline" @click="restart"><LoaderCircle v-if="busy" class="spin"/>{{busy?'Restarting…':'Restart'}}</button></div>
  </Modal>
  <Modal v-if="dialog==='connect'" title="Connect your Deck" label="Moonlight" @close="close">
    <ol class="steps"><li>Install Moonlight from Discover in Desktop Mode. Add it to Steam as a non-Steam game.</li>
      <li>Choose <strong>{{hostName}}</strong> or use Add PC with <strong>{{endpoint || 'your PC’s IP plus :'+port}}</strong>. Approve its PIN in Suncat.</li>
      <li>Choose a shortcut here to copy your desired settings or export a launch script. Moonlight controls resolution, frame rate, bitrate and HDR.</li>
      <li>For a TV, set the Steam shortcut’s resolution to Native. Select the refresh rate and HDR mode in SteamOS before launch.</li>
    </ol>
    <p class="small">Steam Deck LCD supports 1280 × 800 at 60 Hz on its own panel. 120 Hz and HDR require compatible external hardware.</p>
    <button class="primary" @click="open('pair')"><Plus/>Pair device</button>
  </Modal>
  <Modal v-if="dialog==='appearance'" title="Appearance" @close="close">
    <div class="choices" role="radiogroup" aria-label="Color scheme">
      <label class="choice" v-for="[mode,label] in [['auto','System'],['light','Light'],['dark','Dark']]" :key="mode">
        <input type="radio" name="theme" :value="mode" :checked="appearance===mode" @change="choose(mode)"/>
        <span :class="['mini',mode]" aria-hidden="true"></span>{{label}}
      </label>
    </div>
    <p class="small">System follows your device. Your choice stays in this browser.</p>
    <div class="actions"><button class="primary" @click="close">Done</button></div>
  </Modal>
  <Modal v-if="dialog==='wake'" title="Wake-on-LAN" label="Power" @close="close">
    <p>Wake comes from another device while this computer sleeps.</p>
    <ol class="steps"><li>Keep the host connected over Ethernet. Enable Wake on Magic Packet in the adapter settings and check Wake-on-LAN in the PC firmware.</li>
      <li>At home, put the PC to sleep, then choose <strong>Wake PC</strong> in Moonlight using its LAN entry.</li>
      <li>Away from home, run the supplied wake helper with the PC’s physical Ethernet MAC and an awake Tailscale peer on the same LAN.</li>
    </ol>
    <p class="small">A sent packet alone cannot confirm wake. Reconnect in Moonlight to verify that the host is available.</p>
  </Modal>
  <Performance v-if="dialog==='performance'" @close="close"/>
  <Capture v-if="dialog==='capture'" :capture="capture" :active="active" :busy="refreshing" :offline="offline"
    :rdp="hint('remote-desktop')==='1'" @refresh="refresh()" @performance="open('performance')" @close="close"/>
  <Modal v-if="dialog==='gamepad'" label="Diagnostics" title="Controller input" @close="close">
    <p v-if="gamepadIssue" class="warning">{{active?'Current stream':'Last stream'}} · {{gamepadIssue}}</p>
    <p>The Deck can recognize a controller before Windows has a virtual gamepad. Start a stream and check the buttons in Windows Game Controllers (joy.cpl).</p>
    <div class="status-list">
      <div>Host input <b>{{config.controller==null||enabled(config.controller)?'Enabled':'Off'}}</b></div>
      <div>ViGEmBus <b>{{input.vigembus?.version_compatible ? 'Version supported' : input.vigembus ? 'No compatible version reported' : 'Unknown'}}</b></div>
      <div>Virtual HID Driver <b>{{input.virtualhid?.version_compatible ? 'Check license' : input.virtualhid ? 'No compatible version reported' : 'Unknown'}}</b></div>
    </div>
    <p class="small">Check the device and driver in Windows before changing input settings. ViGEmBus is retired and supports Xbox 360 or DualShock 4 emulation. Virtual HID requires a license. A version check alone cannot confirm input.</p>
    <a href="/troubleshooting#virtualhid" class="link-row"><Gamepad2/>Review host input options <ArrowUpRight/></a>
  </Modal>
  <Modal v-if="dialog==='health'" title="Host diagnostics" label="Status" @close="close">
    <div class="status-list">
      <div>Host <b>{{offline?'Unavailable':hostName}}</b></div>
      <div>Encoder <b>{{encoderName(host.backend)}}</b></div>
      <div v-if="host.gpu">Graphics <b>{{host.gpu}}</b></div>
      <div>Codecs <b>{{host.codecs.join(' · ') || 'Unconfirmed'}}</b></div>
      <div>Display <b>{{display}}</b></div>
      <div v-if="active && host.size">Capture size <b>{{host.size}}</b></div>
      <div v-if="active && host.audio">Audio <b>{{host.audio}}</b></div>
      <div>Stream encryption <b>{{config.lan_encryption_mode==='2' && config.wan_encryption_mode==='2'?'Required':active && host.videoEncryption?'Video encrypted':'Check settings'}}</b></div>
      <div>Web dashboard <b>{{privacy}}</b></div>
      <div>Last session event <b>{{host.lastEvent || 'None recorded'}}</b></div>
    </div>
    <p class="small">Activity and capabilities come from Sunshine’s current log. To measure delivered fps and latency, open Moonlight’s performance overlay with Ctrl + Alt + Shift + S.</p>
    <button class="link-row" @click="open('capture')"><Monitor/> Check the source display <ChevronRight/></button>
    <button v-if="config.platform==='windows'" class="link-row" @click="open('gamepad')"><Gamepad2/> Check controller input <ChevronRight/></button>
    <button class="link-row" @click="open('performance')"><ChartNoAxesCombined/> Read a session report <ChevronRight/></button>
    <div class="actions"><a class="text" href="/troubleshooting#logs">View logs <ArrowUpRight/></a><button class="secondary" :disabled="busy || active || offline" @click="open('restart')">Restart host</button></div>
  </Modal>
  <div v-if="notice" class="toast" role="status"><Check/><span>{{notice}}</span></div>
</template>
