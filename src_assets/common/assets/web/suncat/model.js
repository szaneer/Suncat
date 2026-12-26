/**
 * @file Pure host state and Moonlight launch settings for the Suncat console.
 * Display targets belong to the client. Only explicit host changes go to Sunshine.
 */

import { newCapture, captureLine } from './capture.js'

/** @brief Client profiles. Bitrates are starting points, in Mbps. */
export const profiles = [
  { id: 'deck', label: 'Handheld', resolution: '1280x800', fps: 60, hdr: false, rate: 15,
    hint: 'Native resolution for Steam Deck LCD. Leave HDR off on its built-in screen.' },
  { id: 'tv', label: '4K HDR', resolution: '3840x2160', fps: 60, hdr: true, rate: 65,
    hint: 'Use a 4K display in SteamOS Game Mode. Set the Moonlight shortcut to Native and enable HDR on the external display.' },
  { id: 'fast', label: '120 FPS', resolution: '1920x1080', fps: 120, hdr: false, rate: 35,
    hint: 'Start at 1080p with the external screen set to 120 Hz. Move up only when decode and network timing stay stable.' },
]

/** @brief The approved NVENC modes for the small tuning panel. */
export const modes = {
  speed: { title: 'Low latency', preset: '1', pass: 'disabled',
    description: 'P1 with a single pass. Leaves more GPU time for the game.' },
  standard: { title: 'Balanced', preset: '1', pass: 'quarter_res',
    description: 'P1 with a quarter-resolution pass for steadier bitrate.' },
  detail: { title: 'High quality', preset: '4', pass: 'quarter_res',
    description: 'P4 adds encoding work for finer detail. Check frame time under load.' },
}

/** @brief Get the exact tuning preset, preserving existing custom settings. */
export function modeFor(config) {
  return Object.keys(modes).find(key =>
    modes[key].preset === (config.nvenc_preset ?? '1') &&
    modes[key].pass === (config.nvenc_twopass ?? 'quarter_res')
  ) || 'custom'
}

/** @brief Recognize enabled Sunshine flags in their common on-disk forms. */
export const enabled = value => /^(1|true|enabled|yes|on)$/i.test(String(value))

/** @brief Return only writable options, excluding API metadata. */
export function writable(config) {
  const { status, platform, version, ...options } = config
  return options
}

/** @brief Compare snapshots irrespective of the key order returned by the server. */
export function equalOptions(first, second) {
  const a = writable(first)
  const b = writable(second)
  return Object.keys(a).length === Object.keys(b).length &&
    Object.keys(a).every(k => Object.hasOwn(b, k) && String(a[k]) === String(b[k]))
}

/** @brief Read valid Windows display records without displaying the rest of the log. */
function readDisplays(log) {
  const marker = 'Currently available display devices:'
  const start = log.lastIndexOf(marker)
  if (start === -1) return []
  const block = log.slice(start + marker.length).trimStart().split(/\r?\n\[\d{4}-/)[0]
  try {
    const records = JSON.parse(block)
    return Array.isArray(records) ? records.filter(d => typeof d?.device_id === 'string' &&
      /^\{[0-9a-f-]{36}\}$/i.test(d.device_id) && typeof d.friendly_name === 'string') : []
  } catch {
    return []
  }
}

/** @brief Read only facts reported in the latest Sunshine probe and session messages.
 * @param log Text from the authenticated logs endpoint.
 * @return Detected capabilities and activity. An absent value stays unknown.
 */
export function readHost(log = '') {
  const begin = log.lastIndexOf('Info: Sunshine version:')
  const text = begin < 0 ? log : log.slice(begin)
  const displays = readDisplays(text)
  let backend = '', gpu = '', codecs = [], sessions = 0, codec = '', audio = '', color = '', size = ''
  let bitrate = null, fatal = false, connectedAt = '', lastEvent = '', startup = '', videoEncryption = false
  let capture = null
  for (const raw of text.split(/\r?\n/)) {
    const gpuLine = /^Device Description\s*:\s*(.+)$/.exec(raw)
    if (gpuLine) gpu = gpuLine[1].trim().slice(0, 90)
    if (raw.startsWith('Info: Sunshine version:')) startup = raw
    const match = /^\[(\d{4}-\d\d-\d\d \d\d:\d\d:\d\d)\.\d+\]: (Info|Fatal|Error|Warning): (.*)$/.exec(raw)
    if (!match) continue
    const [, when, severity, line] = match
    if (severity === 'Fatal') fatal = true
    const found = /^Found (H\.264|HEVC|AV1) encoder: .+ \[([^\]]+)\]/.exec(line)
    if (found) {
      if (found[1] === 'H.264') { codecs = []; fatal = false }
      if (!codecs.includes(found[1])) codecs.push(found[1])
      backend = found[2]
    }
    if (line === 'Video encryption enabled') videoEncryption = true
    if (line === 'CLIENT CONNECTED') {
      if (!sessions) {
        capture = newCapture()
        codec = color = size = ''
        bitrate = null
      } else if (capture) capture.shared = true
      sessions++
      connectedAt = lastEvent = when
      audio = ''
    } else if (line === 'CLIENT DISCONNECTED') {
      sessions = Math.max(0, sessions - 1)
      if (!sessions) videoEncryption = false
      lastEvent = when
    }
    if (sessions) captureLine(capture, line)
    if (line.startsWith('Found H.264 encoder:')) {
      codec = color = size = ''
      bitrate = null
    }
    const encoding = /^Creating encoder \[([^\]]+)\]/.exec(line)
    if (encoding) codec = /av1/i.test(encoding[1]) ? 'AV1' : /hevc|265/i.test(encoding[1]) ? 'HEVC' : /264/i.test(encoding[1]) ? 'H.264' : ''
    const rate = /^Streaming bitrate is (\d+)/.exec(line)
    if (rate) bitrate = Number(rate[1])
    const resolution = /^(?:Streaming display: .+ with res |Desktop resolution \[)(\d+)x(\d+)/.exec(line)
    if (resolution) size = resolution[1] + ' × ' + resolution[2]
    if (line.startsWith('Color coding:')) color = line.includes('HDR') ? 'HDR' : line.includes('SDR') ? 'SDR' : ''
    if (line.startsWith('Opus initialized:')) audio = 'Opus'
    if (/There will be no audio|Unable to initialize audio capture/.test(line)) audio = 'Unavailable'
  }
  return { backend, gpu, codecs, displays, fatal, sessions, lastEvent, startup, connectedAt, videoEncryption,
    codec, bitrate, color, audio, size, capture }
}

/** @brief Human-readable encoder names from the Sunshine backend identifier. */
export function encoderName(backend) {
  const names = { nvenc: 'NVIDIA NVENC', software: 'Software', quicksync: 'Intel Quick Sync',
    amdvce: 'AMD AMF', videotoolbox: 'Apple VideoToolbox', vaapi: 'VA-API', vulkan: 'Vulkan' }
  return names[backend] || backend || 'Unconfirmed'
}

/** @brief Choose the known active display, without assuming the first entry is primary. */
export function displayName(displays, output) {
  const match = displays.find(d => output ? d.device_id === output : d.info?.primary)
  if (match) return match.friendly_name || match.display_name || 'Display'
  return output ? 'Custom display' : 'Primary display'
}

/** @brief Validate one-line manually entered addresses before using them in a shortcut. */
export function addressFor(host, port) {
  if (typeof host !== 'string') return ''
  const name = host.trim()
  if (!name || name.length > 253 || !name.split('.').every(part =>
    /^(?!-)[a-zA-Z0-9-]{1,63}(?<!-)$/.test(part))) return ''
  if (/^[\d.]+$/.test(name) && (name.split('.').length !== 4 ||
      name.split('.').some(n => Number(n) > 255 || String(Number(n)) !== n))) return ''
  if (!/^\d+$/.test(String(port)) || Number(port) < 1 || Number(port) > 65535) return ''
  return name + ':' + port
}

/** @brief Accept only canonical Tailscale IPv4 addresses or MagicDNS names for an away shortcut. */
export function tailnetAddress(host) {
  if (!addressFor(host, 48189)) return false
  const text = host.trim()
  if (!/^[0-9.]+$/.test(text)) return !text.includes('.') || /^.+\..+\.ts\.net$/i.test(text)
  const [a, b] = text.split('.').map(Number)
  return a === 100 && b >= 64 && b <= 127
}

/** @brief A WireGuard shortcut uses a canonical, private tunnel IPv4, never a public endpoint or key. */
export function wireAddress(host) {
  if (!addressFor(host, 48189) || !/^[0-9.]+$/.test(host.trim())) return false
  const [a, b] = host.trim().split('.').map(Number)
  return a === 10 || (a === 172 && b >= 16 && b <= 31) || (a === 192 && b === 168)
}

/** @brief Conservative starting rates for a remote route. The user's slider remains authoritative. */
export function awayRate(resolution, fps) {
  const tiers = { '1280x800': [10, 15], '1920x1080': [15, 20], '2560x1440': [25, 35], '3840x2160': [40, 55] }
  return tiers[resolution]?.[fps > 60 ? 1 : 0] ?? 10
}

/** @brief Use a separate Flatpak for explicit SDR experiments. Emit only fixed flags and bounded integers. */
function launcher(options) {
  const turn = options.preview ?? 'off'
  if (!['off','gentle','direct'].includes(turn)) return ''
  if (turn === 'off' && options.rebuild !== true) return 'flatpak run com.moonlight_stream.Moonlight stream'
  if (options.hdr || (options.rebuild && options.resolution !== '1920x1080')) return ''
  const flags = ['--env=PREFER_VULKAN=1']
  if (turn !== 'off') {
    flags.push('--env=SUNCAT_VIEW=1','--env=SUNCAT_PITCH_DPS=0')
    if (turn === 'gentle') flags.push('--env=SUNCAT_TURN_DPS=96','--env=SUNCAT_SMOOTH_MS=16')
    if (options.dynamic === true) flags.push('--env=SUNCAT_AUTO_AGE=1')
    else if (Number.isInteger(options.age) && options.age >= 20 && options.age <= 140)
      flags.push('--env=SUNCAT_AGE_MS='+options.age)
    else return ''
  }
  if (options.rebuild === true) flags.push('--env=SUNCAT_UPSCALE=1')
  return ['flatpak run',...flags,'io.github.szaneer.SuncatLab stream'].join(' ')
}

/** @brief Build the Moonlight Qt launch command from bounded, non-executable profile inputs. */
export function deckCommand(host, port, options, app) {
  const address = addressFor(host, port)
  const route = options.route ?? (options.away ? 'tail' : 'home')
  if (!address || !['home', 'tail', 'wire'].includes(route) || (options.away && route === 'home') ||
      (route === 'tail' && !tailnetAddress(host)) || (route === 'wire' && !wireAddress(host)) ||
      !['Desktop', 'Steam Big Picture'].includes(app) ||
      !['1280x800', '1920x1080', '2560x1440', '3840x2160'].includes(options.resolution) ||
      ![60, 90, 120].includes(options.fps) ||
      !Number.isInteger(options.rate) || options.rate < 5 || options.rate > 150 ||
      !['HEVC', 'AV1', 'H.264'].includes(options.codec) ||
      (options.hdr && options.codec === 'H.264')) return ''
  const start = launcher(options)
  if (!start) return ''
  return [start, address, '"' + app + '"',
    '--resolution', options.resolution, '--fps', options.fps, '--bitrate', options.rate * 1000,
    '--video-codec', options.codec, '--video-decoder hardware', '--game-optimization',
    '--display-mode fullscreen', options.hdr ? '--hdr' : '--no-hdr', '--no-yuv444',
    ...(options.response ? ['--no-vsync', '--no-frame-pacing'] : []),
    ...(options.overlay ? ['--performance-overlay'] : []),
  ].join(' ')
}

/** @brief Assemble a Steam launch entry from a numeric catalog ID only. */
export function steamApp(title, id) {
  const name = title.trim()
  if (!name || name.length > 80 || /[\x00-\x1f]/.test(name) ||
      !/^[1-9]\d{0,9}$/.test(id) || Number(id) > 4294967295)
    throw new Error('Enter a game name and a valid Steam app ID.')
  return { index: -1, name, cmd: 'steam://rungameid/' + id, 'auto-detach': true, 'wait-all': true }
}

/** @brief A reported name is a convenience label, never an authenticated identity. */
export function friendlyName(request) {
  if (!request) return ''
  const label = String(request.name || '').replace(/[\p{Cc}\p{Cf}\p{Zl}\p{Zp}]/gu, '').trim()
  return ['roth','unknown',''].includes(label.toLowerCase()) || new TextEncoder().encode(label).length > 128
    ? 'Moonlight device' : label
}

/** @brief Never carry an approval from one request over to a new one. */
export function pairPayload(pairings, id, name, pin) {
  if (!/^[a-f\d]{32}$/i.test(id) || !pairings.some(p => p.id === id))
    throw new Error('This request has ended. Start pairing again in Moonlight.')
  if (!/^\d{4}$/.test(pin)) throw new Error('Enter the four digits shown in Moonlight.')
  if (!name.trim() || /[\p{Cc}\p{Cf}\p{Zl}\p{Zp}]/u.test(name) || new TextEncoder().encode(name.trim()).length > 128)
    throw new Error('Choose a short name for this device.')
  return { pairing_id: id, pin, name: name.trim() }
}
