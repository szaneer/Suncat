<script setup>
/** @file Focused gaming settings layered over the full Sunshine configuration. */
import { computed, ref, reactive } from 'vue'
import { ArrowUpRight, LockKeyhole, Monitor, SlidersHorizontal, Radio, ShieldCheck, Save, Check, Cpu, Settings2 } from '@lucide/vue'
import { managed } from './managed.js'
import { enabled, modeFor, modes } from './model.js'

const props = defineProps({ config: Object, host: Object, input: Object, offline: Boolean })
const emit = defineEmits(['review'])
const initial = props.config
const snapshot = {
  name: initial.sunshine_name || '',
  display: initial.output_name || '',
  mode: modeFor(initial),
  follow: initial.dd_configuration_option || 'disabled',
  hdr: initial.dd_hdr_option || 'auto',
  cap: Number(initial.max_bitrate || 0) / 1000,
  lan: initial.lan_encryption_mode ?? '0',
  revert: enabled(initial.dd_config_revert_on_disconnect),
}
const form = reactive({...snapshot})
const error = ref('')
const windows = computed(() => props.config.platform === 'windows')
const nvidia = computed(() => props.host.backend === 'nvenc' || props.config.encoder === 'nvenc')
const driver = computed(() => {
  if (!windows.value) return ''
  if (props.input?.vigembus?.version_compatible) return 'ViGEmBus detected'
  if (props.input?.virtualhid?.version_compatible) return 'Virtual HID detected · check license'
  return 'No compatible controller driver reported'
})

/** @brief Include only settings the operator actually changed. */
const changes = computed(() => {
  const patch = {}
  if (form.name.trim() !== snapshot.name) patch.sunshine_name = form.name.trim()
  if (form.display !== snapshot.display) patch.output_name = form.display
  if (form.mode !== snapshot.mode && modes[form.mode] && nvidia.value) {
    patch.nvenc_preset = modes[form.mode].preset
    patch.nvenc_twopass = modes[form.mode].pass
  }
  if (form.follow !== snapshot.follow) {
    patch.dd_configuration_option = form.follow
    if (form.follow !== 'disabled') {
      patch.dd_resolution_option = 'auto'
      patch.dd_refresh_rate_option = 'auto'
    }
  }
  if (form.revert !== snapshot.revert) patch.dd_config_revert_on_disconnect = form.revert ? 'enabled' : 'disabled'
  if (form.hdr !== snapshot.hdr) patch.dd_hdr_option = form.hdr
  if (form.cap !== snapshot.cap) patch.max_bitrate = String(Math.round(form.cap * 1000))
  if (!managed && form.lan !== snapshot.lan) patch.lan_encryption_mode = form.lan
  return patch
})
const dirty = computed(() => Object.keys(changes.value).length > 0)
defineExpose({ dirty })

/** @brief Ensure display switching and user-entered host settings are safe to persist. */
function review() {
  error.value = ''
  if (form.name !== snapshot.name && (!form.name.trim() || /[#\r\n\0]/.test(form.name))) {
    error.value = 'Choose a host name without # or line breaks.'
    return
  }
  if (form.follow !== 'disabled' && form.display &&
      !props.host.displays.some(d => d.device_id === form.display) && windows.value) {
    error.value = 'Select a display detected on this PC before enabling automatic switching.'
    return
  }
  emit('review', {config:initial, changes:changes.value})
}
</script>
<template>
  <form @submit.prevent="review">
    <div class="page-title">
      <h1>Settings</h1>
      <button class="primary" :disabled="!dirty || offline"><Save/> Review changes</button>
    </div>
    <p v-if="error" class="error" role="alert">{{ error }}</p>
    <div class="settings-grid">
      <div class="stack">
        <section class="panel pad">
          <h2 class="inline"><Cpu/> Encoding</h2>
          <p class="small">{{ host.gpu || host.backend || 'Automatic detection' }}</p>
          <div v-if="nvidia" class="options">
            <label v-for="(entry,key) in modes" :key="key" :class="['option',{selected: form.mode === key}]">
              <input type="radio" name="mode" v-model="form.mode" :value="key"/>
              <span>{{ entry.title }}<small>{{ entry.description }}</small></span>
              <Check v-if="form.mode===key" class="accent"/>
            </label>
            <p v-if="form.mode==='custom'" class="small">A custom NVENC configuration is active. Select an option to replace the preset and pass count.</p>
          </div>
          <p v-else>NVENC controls appear when Sunshine detects an NVIDIA encoder. You can choose another encoder in Advanced settings.</p>
          <label>Bitrate limit (Mbps)<input v-model.number="form.cap" type="number" min="0" max="1000" step="0.001" required/>
            <small>Use 0 to let Moonlight set the bitrate.</small>
          </label>
        </section>
        <section class="panel pad">
          <h2 class="inline"><Radio/> Connection</h2>
          <label>Host name<input v-model="form.name" maxlength="48" placeholder="Computer name"/></label>
          <p v-if="managed" class="small notice"><ShieldCheck/>Suncat requires encrypted streams on both local and remote connections. Change access in the Windows launcher.</p>
          <label v-else>LAN stream encryption<select v-model="form.lan">
            <option value="1">Use when supported</option>
            <option value="2">Require encryption</option>
            <option value="0" v-if="snapshot.lan==='0'">Off (current)</option>
          </select><small>Requiring encryption may block older Moonlight clients.</small></label>
        </section>
      </div>
      <div class="stack">
        <section v-if="windows" class="panel pad">
          <h2 class="inline"><Monitor/> Display</h2>
          <label>Capture display<select v-model="form.display">
            <option value="">Primary display</option>
            <option v-if="form.display && !host.displays.some(d=>d.device_id===form.display)" :value="form.display">Saved display · unavailable</option>
            <option v-for="d in host.displays" :key="d.device_id" :value="d.device_id">{{ d.friendly_name || d.display_name || 'Display' }}{{ d.info?.primary ? ' · Primary' : !d.info ? ' · Inactive' : '' }}</option>
          </select></label>
          <label>During a stream<select v-model="form.follow">
            <option value="disabled">Leave desktop unchanged</option>
            <option value="verify_only">Match an active screen</option>
            <option value="ensure_active">Wake and match display</option>
            <option value="ensure_primary">Match and make primary</option>
            <option value="ensure_only_display" v-if="snapshot.follow==='ensure_only_display'">Only display (current)</option>
          </select></label>
          <template v-if="form.follow!=='disabled'">
            <label>HDR<select v-model="form.hdr"><option value="auto">Follow Moonlight</option><option value="disabled">Keep current state</option></select></label>
            <label class="toggle"><input type="checkbox" v-model="form.revert"/> Restore the desktop on disconnect</label>
            <p class="small">Enable Optimize game settings in Moonlight for automatic resolution changes. Windows must support the selected mode.</p>
          </template>
          <p class="small">For headless play, turn on the virtual display in the Suncat launcher first. Reopen this page after a display change.</p>
        </section>
        <section class="panel pad">
          <h2 class="inline"><ShieldCheck/> Host access</h2>
          <div class="status-list">
            <div>Web access <b>{{ ({pc:'This PC',lan:'Local network',wan:'Internet'})[config.origin_web_ui_allowed || 'lan'] }}</b></div>
            <div>UPnP <b>{{ enabled(config.upnp)?'On':'Off' }}</b></div>
          </div>
          <a class="link-row" href="/password"><LockKeyhole/>Change dashboard login <ArrowUpRight/></a>
          <a v-if="windows" class="link-row" href="/troubleshooting#virtualhid"><Settings2/>{{ driver }} <ArrowUpRight/></a>
          <a class="link-row" href="/config"><SlidersHorizontal/>Advanced settings <ArrowUpRight/></a>
        </section>
      </div>
    </div>
  </form>
</template>
