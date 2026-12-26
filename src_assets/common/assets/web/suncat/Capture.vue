<script setup>
/** @file Compare measured capture details with a chosen goal. No display, encoder or client settings are changed. */
import { computed, ref } from 'vue'
import { ChevronRight, ChartNoAxesCombined, RefreshCw } from '@lucide/vue'
import { compareCapture, rateLabel } from './capture.js'
import Modal from './Modal.vue'

const props = defineProps({ capture:Object, active:Boolean, rdp:Boolean, busy:Boolean, offline:Boolean })
defineEmits(['close', 'refresh', 'performance'])
const goals = [
  { label:'TV · 4K, 60 fps, HDR', width:3840, height:2160, fps:60, hdr:true },
  { label:'Deck LCD · 800p, 60 fps, SDR', width:1280, height:800, fps:60, hdr:false },
  { label:'Mac · 1440p, 60 fps, SDR', width:2560, height:1440, fps:60, hdr:false },
  { label:'Fast display · 1080p, 120 fps, SDR', width:1920, height:1080, fps:120, hdr:false },
  { label:'TV · 4K, 120 fps, HDR', width:3840, height:2160, fps:120, hdr:true },
]
const selected = ref(0)
const report = computed(() => compareCapture(props.capture, goals[selected.value]))
const scope = computed(() => !props.capture ? 'Diagnostics' : props.offline ? 'Last known stream' :
  props.active ? 'Current stream' : 'Last stream')
const tone = computed(() => report.value.small || report.value.slow || report.value.sdr)
</script>

<template>
  <Modal title="Source display" :label="scope" @close="$emit('close')">
    <p v-if="rdp" class="small"><strong>Remote Desktop detected.</strong> Its display can replace the console screen. Keep remote access open while you check this.</p>
    <div v-if="!capture" class="tips">
      <p class="small">Start a stream from the Mac or Deck. After a few seconds, refresh here to see the display Sunshine captured. Startup encoder tests are excluded.</p>
    </div>
    <template v-else>
      <p v-if="capture.shared" class="small">Several clients shared this session. The most recent capture may belong to another client.</p>
      <div class="capture-summary">
        <div>
          <small>Desktop</small>
          <strong>{{ capture.width && capture.height ? capture.width+' × '+capture.height : 'Unknown' }}</strong>
        </div>
        <div>
          <small>Refresh</small>
          <strong>{{ rateLabel(capture.refresh) }}{{ capture.refresh ? ' Hz' : '' }}</strong>
        </div>
        <div>
          <small>Video</small>
          <strong>{{ capture.color || 'Unknown' }}</strong>
        </div>
      </div>
      <div class="status-list">
        <div v-if="capture.requested">Requested frame rate <b>{{ rateLabel(capture.requested) }} fps</b></div>
        <div v-if="capture.depth">Encoded depth <b>{{ capture.depth }}-bit</b></div>
        <div v-if="capture.format">Desktop format <b>{{ capture.format }}</b></div>
      </div>
      <label class="compare-target">Compare with
        <select v-model="selected">
          <option v-for="(goal,index) in goals" :key="goal.label" :value="index">{{goal.label}}</option>
        </select>
      </label>
      <section aria-live="polite" class="source-guidance">
        <strong :class="tone?'warning':report.unknown?'muted':'accent'">{{ report.title }}</strong>
        <p v-for="note in report.notes" :key="note" class="small">{{ note }}</p>
      </section>
      <p class="small">This comparison cannot change the PC’s display or measure delivered fps. Test the console or virtual display when you have another way back in.</p>
    </template>
    <button class="link-row" @click="$emit('performance')"><ChartNoAxesCombined/>Read a session report<ChevronRight/></button>
    <button class="primary" :disabled="busy" @click="$emit('refresh')"><RefreshCw/>{{ busy ? 'Checking…' : 'Refresh measurements' }}</button>
  </Modal>
</template>

<style scoped>
.capture-summary {display:grid;grid-template-columns:1.5fr 1fr .8fr;gap:8px;background:var(--secondary);padding:18px;border-radius:16px}
.capture-summary strong {display:block;font-variant-numeric:tabular-nums;letter-spacing:-.02em;font-size:18px;margin-top:4px}
.compare-target {display:block;margin:16px 0}
.source-guidance {border-radius:16px;background:var(--secondary);padding:17px 18px}
.source-guidance p {margin:9px 0 0;color:var(--soft)}
@media(max-width:480px) {
  .capture-summary {padding:13px;grid-template-columns:1fr 1fr}
  .capture-summary div:first-child {grid-column:1/-1}
  .capture-summary strong {font-size:16px}
}
</style>
