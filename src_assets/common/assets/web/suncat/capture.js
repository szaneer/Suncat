/**
 * @file Read-only source checks. Keep only numeric timings and known labels from a live Sunshine capture.
 * Do not infer the captured mode from the startup probe, a bitrate or a client's requested dimensions.
 */

/** @brief Start a fresh record on the first connection. Repeated clients can share one capture. */
export function newCapture() {
  return { width: null, height: null, refresh: null, requested: null, format: '', color: '', depth: null, shared: false, gamepad: '' }
}

/** @brief Update one record with one unprefixed line from an active session. */
export function captureLine(record, line) {
  if (!record || line.length > 512) return
  const resolution = /^(?:Desktop resolution \[(\d{2,5})x(\d{2,5})\]|Streaming display: .{1,200} with res (\d{2,5})x(\d{2,5})(?: offset by -?\d+x-?\d+)?)$/.exec(line)
  if (resolution) {
    const width = Number(resolution[1] || resolution[3]), height = Number(resolution[2] || resolution[4])
    // A display change invalidates all observations from the previous display.
    Object.assign(record, newCapture(), {shared:record.shared, gamepad:record.gamepad})
    if (width >= 64 && height >= 64 && width <= 32768 && height <= 32768) {
      record.width = width
      record.height = height
    }
  }
  const format = /^Desktop format \[(?:DXGI_FORMAT_)?(B8G8R8A8|R8G8B8A8|R10G10B10A2|R16G16B16A16)(?:_UNORM|_FLOAT)?\]$/.exec(line)
  if (format) record.format = format[1]
  if (line.startsWith('Display refresh rate [')) {
    const rate = /^Display refresh rate \[(\d{1,4}(?:\.\d{1,7})?)Hz\]$/.exec(line)
    const refresh = Number(rate?.[1])
    record.refresh = refresh >= 1 && refresh <= 1000 ? refresh : null
  }
  if (line.startsWith('Requested frame rate [')) {
    const rate = /^Requested frame rate \[(?:(\d{1,9})\/(\d{1,9}) exactly )?(\d{1,4}(?:\.\d{1,7})?) ?fps\]$/.exec(line)
    const requested = rate?.[1] ? Number(rate[1]) / Number(rate[2]) : Number(rate?.[3])
    record.requested = requested >= 1 && requested <= 1000 ? requested : null
  }
  if (line.startsWith('Creating encoder [')) {
    record.color = ''
    record.depth = null
  }
  if (line.startsWith('Color coding:')) {
    // A 10-bit HEVC stream may still carry Rec. 709 or Rec. 2020 SDR.
    const coding = /^Color coding: (SDR|HDR) \(Rec\. (?:601|709|2020(?: \+ SMPTE 2084 PQ)?)\)$/.exec(line)
    record.color = coding?.[1] || ''
  }
  if (line.startsWith('Color depth:')) {
    const depth = /^Color depth: (8|10|12)-bit$/.exec(line)
    record.depth = depth ? Number(depth[1]) : null
  }
  if (/^Couldn't add Gamepad to ViGEm connection \[/.test(line)) record.gamepad = 'attach'
  if (/^ViGEmBus is not installed or running,|^Couldn't setup connection to ViGEm for gamepad support/.test(line)) record.gamepad = 'bus'
  if (/^Virtual HID Driver is selected but is unavailable or unlicensed/.test(line)) record.gamepad = 'policy'
}

/** @brief Equal nominal rates can differ by a factor of 1000/1001. */
export function belowRate(measured, desired) {
  return Number.isFinite(measured) && measured > 0 && Number.isFinite(desired) && desired > 0 &&
    measured < desired * .998
}

/** @brief Avoid reporting fractional 59.94 Hz as a 60 Hz measurement. */
export function rateLabel(value) {
  return Number.isFinite(value) && value > 0 ? String(Math.round(value * 100) / 100) : 'Unknown'
}

/** @brief Compare a selected target with the last observed signal, without changing a mode. */
export function compareCapture(record, target) {
  const {width, height, refresh, color, depth} = record || {}
  const small = !!width && !!height && (width < target.width || height < target.height)
  const slow = belowRate(refresh, target.fps)
  const sdr = target.hdr && (color === 'SDR' || (depth != null && depth < 10))
  const unknown = !width || !height || !refresh || (target.hdr && (!color || !depth))
  const notes = []
  if (slow) notes.push('The source refreshes at ' + rateLabel(refresh) + ' Hz. Select at least ' + target.fps +
    ' Hz in Windows Advanced display. Remote Desktop can limit refresh even when the PC has a faster monitor.')
  if (small) notes.push('The desktop has fewer pixels than this target. Increase the resolution of the captured Windows display for native detail.')
  if (sdr) notes.push(color === 'SDR' && depth === 10 ?
    'The host encoded 10-bit SDR. Enable HDR on the captured Windows display and the client, then check the game’s HDR settings.' :
    'The encoder did not report a 10-bit HDR signal. Check Windows HDR, the client and the game.')
  if (target.hdr && !sdr && color === 'HDR' && depth >= 10)
    notes.push('The encoder reported HDR. Confirm that the dock and TV show an active HDR signal during play.')
  if (unknown) notes.push('Some capture details are missing. Start a stream, move around for a few seconds and refresh the host status.')
  if (!small && !slow && !sdr && !unknown)
    notes.push('The source meets this target. Check delivered fps and drops in the client during fast motion.')
  return {small, slow, sdr, unknown, notes, title: slow ? 'Source refresh is too low' :
    small ? 'Source resolution is too low' : sdr ? 'Check the HDR signal' :
    unknown ? 'Waiting for measurements' : 'Source matches the target'}
}
