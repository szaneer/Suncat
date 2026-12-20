<script setup>
/** @file Create reproducible Moonlight Qt shortcuts without changing the host's desktop. */
import { computed, ref, reactive, watch } from 'vue'
import { Copy, Download, Check, ArrowUpRight, House, Globe, Shield } from '@lucide/vue'
import Modal from './Modal.vue'
import { deckCommand, awayRate } from './model.js'
import { shortcut } from './performance.js'

const props = defineProps({ profile: Object, address: String, port: String, apps: Array, codecs: Array, routes: Object })
defineEmits(['close'])
const targets = computed(() => props.apps.map(a => a.name).filter(n => ['Desktop','Steam Big Picture'].includes(n)))
const app = ref(targets.value[0] || '')
const addresses = reactive({home:props.address, tail:props.routes.tail, wire:props.routes.wire})
const options = reactive({ ...props.profile, route:props.routes.first, overlay:false, report:false, response:false,
  preview:'off', dynamic:true, age:65, rebuild:false,
  codec: props.codecs.length === 1 && props.codecs[0] === 'H.264' && !props.profile.hdr ? 'H.264' : 'HEVC' })
const host = computed({
  get: () => addresses[options.route],
  set: value => { addresses[options.route] = value },
})
const away = computed(() => options.route !== 'home')
const wire = computed(() => options.route === 'wire')
const lab = computed(() => options.preview !== 'off' || options.rebuild)
const suggestion = computed(() => awayRate(options.resolution, options.fps))
const customized = ref(false)
const homeRate = ref(props.profile.rate)
const copied = ref(false), message = ref(''), expanded = ref(false)
const command = computed(() => deckCommand(host.value, props.port, options, app.value))
const supported = computed(() => !props.codecs.length || props.codecs.includes(options.codec))

watch(() => options.route, (next, previous) => {
  if (previous === 'home') homeRate.value = options.rate
  options.rate = next === 'home' ? homeRate.value : suggestion.value
  customized.value = false
}, {immediate:true})
watch(() => [options.hdr,options.resolution], ([hdr,resolution]) => {
  if (hdr) options.preview = 'off'
  if (hdr || resolution !== '1920x1080') options.rebuild = false
})
watch(suggestion, rate => {
  if (away.value && !customized.value) options.rate = rate
})
watch(command, () => { message.value = ''; copied.value = false })

/** @brief Copy the exact command or show it for manual selection. */
async function copyCommand() {
  try {
    await navigator.clipboard.writeText(command.value)
    copied.value = true
    setTimeout(() => {copied.value = false}, 2200)
  } catch {
    expanded.value = true
    message.value = 'Select and copy the command below.'
  }
}

/** @brief Export a portable script with bounded arguments for the Moonlight Flatpak. */
function download() {
  if (!command.value) return
  const blob = new Blob([shortcut(command.value, options)], {type:'text/plain'})
  const url = URL.createObjectURL(blob)
  const link = document.createElement('a')
  link.href = url
  link.download = (lab.value ? 'Suncat-Lab-' : 'Suncat-') + (wire.value ? 'WireGuard-' : away.value ? 'Tailscale-' : '') + options.resolution + '-' + options.fps + (options.hdr ? '-HDR' : '') + '.sh'
  link.click()
  setTimeout(() => URL.revokeObjectURL(url), 1500)
  message.value = 'Transfer the file to the Deck. In Desktop Mode, mark it executable and add it to Steam as a non-Steam game.'
}
</script>
<template>
  <Modal :title="profile.label" label="Steam Deck shortcut" @close="$emit('close')">
    <div class="path-switch" role="radiogroup" aria-label="Connection">
      <label><input type="radio" name="route" v-model="options.route" value="home"/><span><House/>At home</span></label>
      <label><input type="radio" name="route" v-model="options.route" value="tail"/><span><Globe/>Tailscale</span></label>
      <label><input type="radio" name="route" v-model="options.route" value="wire"/><span><Shield/>WireGuard</span></label>
    </div>
    <p class="small" v-if="wire">Use this PC’s private tunnel address. Activate WireGuard on the Deck before launching.</p>
    <p class="small" v-else-if="away">Use this PC’s Tailscale address. A direct connection works best. An exit node isn’t needed.</p>
    <p class="small" v-else>{{ profile.hint }}</p>
    <details class="quality">
      <summary><span>Stream quality</span><small>{{options.resolution.replace('x',' × ')}} · {{options.fps}} fps · {{options.hdr ? 'HDR' : 'SDR'}} · {{options.codec}} · {{options.rate}} Mbps</small></summary>
    <div class="split">
      <label>Resolution<select v-model="options.resolution">
        <option v-for="r in ['1280x800','1920x1080','2560x1440','3840x2160']" :key="r" :value="r">{{ r.replace('x',' × ') }}</option>
      </select></label>
      <label>Frame rate<select v-model="options.fps"><option v-for="n in [60,90,120]" :key="n" :value="n">{{ n }} fps</option></select></label>
      <label>Codec<select v-model="options.codec">
        <option v-for="c in ['HEVC','AV1','H.264']" :key="c" :value="c" :disabled="options.hdr && c === 'H.264'">{{ c }}</option>
      </select></label>
      <label>Color<select v-model="options.hdr" @change="options.hdr && options.codec==='H.264' && (options.codec='HEVC')"><option :value="false">SDR</option><option :value="true">HDR10</option></select></label>
    </div>
    <label><span class="row">Video bitrate <span class="accent numeric">{{ options.rate }} Mbps</span></span>
      <input type="range" min="5" max="150" step="5" v-model.number="options.rate" @input="customized=true"/>
    </label>
    <small v-if="away" class="rate-hint">Try {{ suggestion }} Mbps first. Leave room for other traffic on the PC’s upload connection.</small>
    </details>
    <div class="split">
      <label>{{ wire ? 'PC on WireGuard' : away ? 'PC on Tailscale' : 'IP or hostname' }}<input v-model="host" :placeholder="wire ? 'Private IPv4' : away ? '100.x.x.x or name' : 'Gaming PC'" autocomplete="off" spellcheck="false" maxlength="253"/></label>
      <label>Open on launch<select v-model="app"><option v-for="n in targets" :key="n" :value="n">{{ n }}</option></select></label>
    </div>
    <p class="small" v-if="!targets.length">Add Desktop or Steam Big Picture to the library before exporting.</p>
    <p class="small" v-else-if="!command && wire">Enter just the PC’s private WireGuard IPv4. You can find it in Suncat → Network options → WireGuard.</p>
    <p class="small" v-else-if="!command && away">Enter the paired PC’s Tailscale IPv4 or MagicDNS name without a port. Suncat adds port {{ port }}.</p>
    <p class="small" v-else-if="!command">Use the paired PC’s IP or hostname without a port. Suncat adds port {{ port }} for you.</p>
    <p v-if="!supported" class="warning small">This host did not report {{ options.codec }}. Check the encoder before launching.</p>
    <p v-if="options.fps===120 && options.resolution==='3840x2160'" class="warning small">4K at 120 Hz needs a compatible dock, cable and screen. Verify the Deck can decode it on time. Start at 1080p120.</p>
    <p class="small" v-if="lab">Pair separately in Suncat Lab on the Deck. Your normal Moonlight settings and pairings stay separate.</p>
    <p class="small" v-else>Pair first in the <a href="https://flathub.org/apps/com.moonlight_stream.Moonlight" target="_blank" rel="noreferrer">Moonlight Flatpak <ArrowUpRight/></a>. These settings apply to this shortcut.</p>
    <details class="launch-options">
      <summary>Latency and reports <small v-if="options.response || options.overlay || options.report">· Customized</small></summary>
      <label class="toggle"><input type="checkbox" v-model="options.response"/> Test lower display latency</label>
      <p v-if="options.response" class="small">Turns off Moonlight V-sync and frame pacing for this launch. Turn this back off if you see tearing or uneven motion.</p>
      <label class="toggle"><input type="checkbox" v-model="options.overlay"/> Show performance overlay</label>
      <label class="toggle"><input type="checkbox" v-model="options.report"/> Save performance report</label>
      <p v-if="options.report" class="small">The download saves timing and frame counts under Home → Suncat on the Deck. Open Diagnostics to read the file. Copy gives you only the launch command.</p>
    </details>
    <details v-if="!options.hdr" class="launch-options">
      <summary>Suncat Lab <small>{{lab ? '· Enabled' : '· Experimental'}}</small></summary>
      <p class="small">Requires the separate Lab Flatpak and Vulkan. Effects are for SDR only. Leave both off to use regular Moonlight.</p>
      <label>Turn preview<select v-model="options.preview">
        <option value="off">Off</option><option value="gentle">Gentle · Smoothed camera</option>
        <option value="direct">Direct · Fast camera</option>
      </select></label>
      <template v-if="options.preview!=='off'">
        <p class="small">Map a rear button to F8 in Steam Input. Hold it while looking left or right. Release if the image pulls or bends. A trigger pauses the effect. Game actions still wait for the PC.</p>
        <label class="toggle"><input type="checkbox" v-model="options.dynamic"/> Use stream timing</label>
        <p v-if="options.dynamic" class="small">Frames without timing data are skipped. If nothing moves, try a fixed estimate.</p>
        <label v-else><span class="row">Estimated delay <span class="accent numeric">{{options.age}} ms</span></span>
          <input type="range" min="20" max="140" step="1" v-model.number="options.age"/>
          <small>Start with the network round trip plus 16 ms. Lower this if the scene jumps ahead.</small>
        </label>
      </template>
      <label v-if="options.resolution==='1920x1080'" class="toggle"><input type="checkbox" v-model="options.rebuild"/> Learned 2× upscaling</label>
      <p class="small" v-if="options.resolution!=='1920x1080'">Choose 1920 × 1080 to try learned upscaling on a 4K display.</p>
      <p class="small" v-else-if="options.rebuild">Set the Deck’s external output and shortcut to native 4K. Requires an exact 2× image and 8-bit video. Check the performance report after playing.</p>
    </details>
    <details class="preview-command" v-if="command" :open="expanded"><summary>Preview command</summary><code class="command">{{ command }}</code></details>
    <p role="status" class="small" v-if="message">{{ message }}</p>
    <div class="actions launch-actions">
      <button class="secondary" :disabled="!command" @click="copyCommand"><Check v-if="copied"/><Copy v-else/> {{ copied ? 'Copied' : 'Copy' }}</button>
      <button class="primary" :disabled="!command" @click="download"><Download/> Download shortcut</button>
    </div>
  </Modal>
</template>
