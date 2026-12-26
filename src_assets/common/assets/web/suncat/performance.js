/**
 * @file Optional, local-only Moonlight Qt performance summaries.
 * Numeric fields are the only data retained. Never pass raw logs to the server or storage.
 */

/** @brief Restrict the results to the labels and units printed by Moonlight Qt 6.2. */
const fields = [
  ['incoming', /^Incoming frame rate from network: (\d{1,4}(?:\.\d{1,3})?) FPS$/],
  ['decoded', /^Decoding frame rate: (\d{1,4}(?:\.\d{1,3})?) FPS$/],
  ['rendered', /^Rendering frame rate: (\d{1,4}(?:\.\d{1,3})?) FPS$/],
  ['host', /^Host processing latency min\/max\/average: [\d.]{1,10}\/[\d.]{1,10}\/(\d{1,6}(?:\.\d{1,3})?) ms$/],
  ['loss', /^Frames dropped by your network connection: (\d{1,3}(?:\.\d{1,3})?)%$/],
  ['jitter', /^Frames dropped due to network jitter: (\d{1,3}(?:\.\d{1,3})?)%$/],
  ['rtt', /^Average network latency: (\d{1,6}) ms \(variance: \d{1,6} ms\)$/],
  ['decode', /^Average decoding time: (\d{1,6}(?:\.\d{1,3})?) ms$/],
  ['queue', /^Average frame queue delay: (\d{1,6}(?:\.\d{1,3})?) ms$/],
  ['render', /^Average rendering time \(including monitor V-sync latency\): (\d{1,6}(?:\.\d{1,3})?) ms$/],
]

/** @brief Parse the last complete session report without mixing samples across sessions. */
export function parseReport(text) {
  if (typeof text !== 'string' || text.length > 1024 * 1024) return null
  let last = null, current = null, target = null, effects = null
  for (const raw of text.split(/\n/)) {
    if (raw.length > 190) continue
    const line = raw.trim()
    const mode = /^(?:Suncat target: |(?:\d\d:\d\d:\d\d - SDL Info \(0\): )?Video stream is )(\d{2,5})x(\d{2,5})x(\d{1,3})(?: \(format 0x[\da-fA-F]+\))?$/.exec(line)
    if (mode) {
      target = { width: Number(mode[1]), height: Number(mode[2]), fps: Number(mode[3]) }
      current = effects = null
      continue
    }
    const summary = /^(?:\d\d:\d\d:\d\d - SDL Info \(0\): )?Suncat effects: shifts (\d{1,10}), timed (\d{1,10}), skipped (\d{1,10}), upscaling ([01]), luma (\d{1,10}), bypass ([01])$/.exec(line)
    if (summary) {
      effects = { shifts:Number(summary[1]),timed:Number(summary[2]),skipped:Number(summary[3]),
        upscaling:Number(summary[4]),luma:Number(summary[5]),bypass:Number(summary[6]) }
      continue
    }
    for (const [key, pattern] of fields) {
      const match = pattern.exec(line)
      if (!match) continue
      if (key === 'incoming') {
        current = { target, ...effects }
        effects = null
      }
      if (!current) break
      const number = Number(match[1])
      if ((key === 'loss' || key === 'jitter') && number > 100) break
      current[key] = number
      if (current.rendered != null && current.decoded != null) last = current
      break
    }
  }
  return last
}

/** @brief Give testable, qualitative suggestions. Never sum pipeline stages as end-to-end latency. */
export function observations(data) {
  const notes = []
  const fps = data.target?.fps
  const budget = fps ? 1000 / fps : null
  if (data.bypass) notes.push('Suncat Lab returned to normal rendering. GPU passes were too slow or could not be timed.')
  if (data.upscaling && !data.luma) notes.push('Learned scaling did not run. Check the Vulkan renderer, exact 2× output and unpadded 8-bit SDR video.')
  if (data.timed === 0 && data.skipped > 0) notes.push('Automatic timing was unavailable. For turn preview, try a fixed delay estimate.')
  if (data.loss > 0.1) notes.push('Frames were lost on the network. Try Ethernet or lower the bitrate one step.')
  if (data.jitter > 0.5) notes.push('Moonlight discarded late frames. Check for uneven delivery and CPU or GPU contention.')
  if (budget && data.host > budget) notes.push('Host processing exceeded a frame interval. Check NVENC, cap the game’s frame rate and leave GPU headroom.')
  if ((budget && data.decode > budget) || data.decoded < data.incoming * .95)
    notes.push('Decoding fell behind. Check hardware decoding on the Deck or try a lower resolution.')
  if (data.rendered < data.decoded * .94 || (budget && data.render > 1.1 * budget))
    notes.push('Rendering is a constraint. Check the display refresh rate, frame pacing and the Deck’s workload.')
  if (budget && data.incoming < fps * .92 && !(data.loss > .1 || data.jitter > .5 || data.host > budget)) {
    if (fps >= 59 && data.incoming >= 28 && data.incoming <= 33 && data.rendered >= data.incoming * .94)
      notes.push('About 30 frames per second arrived and most were displayed. Open Diagnostics → Check the source display. A low refresh rate in Remote Desktop, a game cap or little motion can explain this.')
    else notes.push('Fewer frames arrived than requested. Check the game’s frame rate, capture display and encoder.')
  }
  if (!notes.length && fps && data.rendered >= fps * .95)
    notes.push('Rendered frame rate was within 5% of the target or higher. Test input feel in a game before increasing quality.')
  return notes
}

/** @brief Create an optional local metrics export around a validated Moonlight launch.
 * @param command Output of deckCommand only. Inputs are never taken from a log.
 * @param options Validated profile supplied to deckCommand.
 */
export function shortcut(command, options) {
  if (!command) return ''
  const start = '#!/usr/bin/env bash\n# Open with Bash on SteamOS after pairing.\n'
  if (!options.report) return start + 'exec ' + command + '\n'
  if (!['1280x800', '1920x1080', '2560x1440', '3840x2160'].includes(options.resolution) ||
      ![60, 90, 120].includes(options.fps)) return ''
  // Never write the full Moonlight log, which can contain device names and pairing data.
  return start + [
    'set -o pipefail',
    'umask 077',
    'mkdir -p -- "$HOME/Suncat" || exit 1',
    'report=$(mktemp --suffix=.txt "$HOME/Suncat/session-XXXXXXXXXX") || exit 1',
    'echo "Suncat target: ' + options.resolution + 'x' + options.fps + '" > "$report"',
    command + " 2>&1 | LC_ALL=C awk '",
    '  { sub(/\\r$/, "") }',
    '  /^([0-9][0-9]:[0-9][0-9]:[0-9][0-9] - SDL Info \\(0\\): )?Suncat effects: shifts [0-9]+, timed [0-9]+, skipped [0-9]+, upscaling [01], luma [0-9]+, bypass [01]$/ ||',
    '  /^(Incoming frame rate from network|Decoding frame rate|Rendering frame rate): [0-9.]+ FPS$/ ||',
    '  /^Host processing latency min\\/max\\/average: [0-9.]+\\/[0-9.]+\\/[0-9.]+ ms$/ ||',
    '  /^Frames dropped (by your network connection|due to network jitter): [0-9.]+%$/ ||',
    '  /^Average network latency: [0-9]+ ms \\(variance: [0-9]+ ms\\)$/ ||',
    '  /^Average (decoding time|frame queue delay|rendering time \\(including monitor V-sync latency\\)): [0-9.]+ ms$/ { print }',
    "' >> \"$report\"",
    '',
  ].join('\n')
}
