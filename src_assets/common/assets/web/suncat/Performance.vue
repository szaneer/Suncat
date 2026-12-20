<script setup>
/** @file Read a Steam Deck or Moonlight session report in memory, on this device. */
import { ref, computed } from 'vue'
import { ChartNoAxesCombined, FileChartColumn, ShieldCheck } from '@lucide/vue'
import Modal from './Modal.vue'
import { parseReport, observations } from './performance.js'

defineEmits(['close'])
const report = ref(null), message = ref(''), file = ref(null)
const notes = computed(() => report.value ? observations(report.value) : [])
const fields = [
  ['host','Host processing','ms'],
  ['rtt','Network round trip','ms'],
  ['loss','Network loss','%'],
  ['jitter','Dropped for jitter','%'],
  ['decode','Decode time','ms'],
  ['queue','Frame queue','ms'],
  ['render','Render time with V-sync','ms'],
  ['shifts','Turn preview requests','frames'],
  ['luma','Learned upscaling passes','frames'],
  ['timed','Automatic timing available','frames'],
  ['skipped','Automatic timing skipped','frames'],
]

/** @brief Accept one bounded text file. Keep only known measurements in Vue state. */
async function read(event) {
  const selected = event.target.files[0]
  event.target.value = ''
  if (!selected) return
  message.value = ''
  report.value = null
  if (selected.size > 1024 * 1024) {
    message.value = 'Choose a Suncat report or Moonlight text log under 1 MiB.'
    return
  }
  try {
    report.value = parseReport(await selected.text())
    if (!report.value) message.value = 'No complete Moonlight frame statistics found. End the stream normally to finish the report.'
  } catch { message.value = 'Could not read this file. Choose a local text report.' }
}
</script>

<template>
  <Modal title="Session report" label="Performance" @close="$emit('close')">
    <template v-if="!report">
      <div class="wait">
        <ChartNoAxesCombined class="big accent"/>
        <strong>See what reached your screen</strong>
      </div>
      <ol class="steps">
        <li>Choose a Deck shortcut, turn on <strong>Save performance report</strong> and download it.</li>
        <li>Play for a minute, then quit the stream normally. The shortcut saves a text file in the Deck’s <strong>Home → Suncat</strong> folder.</li>
        <li>Copy that report to this PC and choose it below.</li>
      </ol>
    </template>
    <template v-else>
      <p class="small" v-if="report.target">Target · {{ report.target.width }} × {{ report.target.height }} at {{ report.target.fps }} fps</p>
      <div class="session-rates" aria-live="polite">
        <div v-for="[key,label] in [['incoming','Received'],['decoded','Decoded'],['rendered','Rendered']]" :key="key">
          <small>{{label}}</small><strong>{{report[key].toFixed(1)}}</strong><small>fps</small>
        </div>
      </div>
      <div class="status-list">
        <template v-for="[key,title,unit] of fields" :key="key">
          <div v-if="report[key] != null">{{title}}<b>{{report[key]}}{{unit==='%'?'':' '}}{{unit}}</b></div>
        </template>
      </div>
      <p class="small" v-if="report.target?.fps">Each frame has {{(1000/report.target.fps).toFixed(2)}} ms. Stages overlap, so their times don’t add up to input latency.</p>
      <div v-if="notes.length" class="tips"><p v-for="note in notes" :key="note" class="small">{{note}}</p></div>
    </template>
    <p class="error" role="alert" v-if="message">{{message}}</p>
    <p class="small notice"><ShieldCheck/>Only numbers are read into the report. The file stays in your browser and is never uploaded.</p>
    <input ref="file" type="file" hidden accept=".log,.txt,text/plain" aria-label="Session report file" @change="read"/>
    <button class="primary" @click="file.click()"><FileChartColumn/>{{report?'Choose another report':'Choose report'}}</button>
  </Modal>
</template>
