<script setup>
/** @file Create reproducible Moonlight Qt shortcuts without changing the host's desktop. */
import { computed, ref, reactive } from 'vue'
import { Copy, Download, Check, ArrowUpRight } from '@lucide/vue'
import Modal from './Modal.vue'
import { deckCommand } from './model.js'
import { shortcut } from './performance.js'

const props = defineProps({ profile: Object, address: String, port: String, apps: Array, codecs: Array })
defineEmits(['close'])
const targets = computed(() => props.apps.map(a => a.name).filter(n => ['Desktop','Steam Big Picture'].includes(n)))
const host = ref(props.address), app = ref(targets.value[0] || '')
const options = reactive({ ...props.profile, overlay:false, report:false, codec: props.codecs.length === 1 && props.codecs[0] === 'H.264' && !props.profile.hdr ? 'H.264' : 'HEVC' })
const copied = ref(false), message = ref(''), expanded = ref(false)
const command = computed(() => deckCommand(host.value, props.port, options, app.value))
const supported = computed(() => !props.codecs.length || props.codecs.includes(options.codec))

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
  link.download = 'Suncat-' + options.resolution + '-' + options.fps + (options.hdr ? '-HDR' : '') + '.sh'
  link.click()
  setTimeout(() => URL.revokeObjectURL(url), 1500)
  message.value = 'Transfer the file to the Deck. In Desktop Mode, mark it executable and add it to Steam as a non-Steam game.'
}
</script>
<template>
  <Modal :title="profile.label" label="Steam Deck shortcut" @close="$emit('close')">
    <p>{{ profile.hint }}</p>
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
      <input type="range" min="5" max="150" step="5" v-model.number="options.rate"/>
    </label>
    <div class="split">
      <label>IP or hostname<input v-model="host" placeholder="Gaming PC" autocomplete="off" spellcheck="false"/></label>
      <label>Open on launch<select v-model="app"><option v-for="n in targets" :key="n" :value="n">{{ n }}</option></select></label>
    </div>
    <p class="small" v-if="!targets.length">Add Desktop or Steam Big Picture to the library before exporting.</p>
    <p class="small" v-else-if="!command">Use the paired PC’s IP or hostname without a port. Suncat adds port {{ port }} for you.</p>
    <p v-if="!supported" class="warning small">This host did not report {{ options.codec }}. Check the encoder before launching.</p>
    <p v-if="options.fps===120 && options.resolution==='3840x2160'" class="warning small">4K at 120 Hz needs a compatible dock, cable and screen. Verify the Deck can decode it on time. Start at 1080p120.</p>
    <p class="small">Pair in Moonlight first. These are client settings for the <a href="https://flathub.org/apps/com.moonlight_stream.Moonlight" target="_blank" rel="noreferrer">Moonlight Flatpak <ArrowUpRight/></a>. The shortcut leaves the host configuration alone.</p>
    <label class="toggle"><input type="checkbox" v-model="options.overlay"/> Show performance overlay</label>
    <label class="toggle"><input type="checkbox" v-model="options.report"/> Save performance report</label>
    <p v-if="options.report" class="small">The download saves timing and frame counts under Home → Suncat on the Deck. Open Diagnostics to read the file. Copy gives you only the launch command.</p>
    <details v-if="command" :open="expanded"><summary>Preview command</summary><code class="command">{{ command }}</code></details>
    <p role="status" class="small" v-if="message">{{ message }}</p>
    <div class="actions">
      <button class="secondary" :disabled="!command" @click="copyCommand"><Check v-if="copied"/><Copy v-else/> {{ copied ? 'Copied' : 'Copy' }}</button>
      <button class="primary" :disabled="!command" @click="download"><Download/> Download shortcut</button>
    </div>
  </Modal>
</template>
