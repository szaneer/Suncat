<script setup>
/** @file Pair only a selected Moonlight request, without ever persisting a PIN. */
import { computed, ref, watch, nextTick } from 'vue'
import { LoaderCircle, ShieldCheck, MonitorSmartphone, ArrowRight, RefreshCw, Check, Copy } from '@lucide/vue'
import { api } from './api.js'
import { pairPayload } from './model.js'
import Modal from './Modal.vue'
const props = defineProps({ requests: Array, name: String, endpoints: Array, offline: Boolean })
const emit = defineEmits(['close', 'complete', 'refresh'])
const id = ref(''), pin = ref(''), deviceName = ref(''), error = ref(''), input = ref(null)
const busy = ref(false), first = ref(true)
const copied = ref('')

/** @brief Copy only the displayed host and port. Do not touch a pending PIN. */
async function copyAddress(value) {
  try {
    await navigator.clipboard.writeText(value)
    copied.value = value
    setTimeout(() => { copied.value = '' }, 2000)
  } catch { error.value = 'Select the address and copy it manually.' }
}
const current = computed(() => props.requests.find(p => p.id === id.value))

/** @brief Explicit selection discards the previous device's PIN. */
function select(value) {
  id.value = value
  pin.value = error.value = ''
  deviceName.value = ['roth', 'unknown'].includes(current.value?.name?.toLowerCase()) ? '' : current.value?.name || ''
  first.value = false
  nextTick(() => input.value?.focus())
}

watch(() => props.requests, requests => {
  if (busy.value) return
  if (id.value && !current.value) {
    select('')
    error.value = 'That request ended. Select a new request to continue.'
  } else if (first.value && requests.length === 1) select(requests[0].id)
}, {immediate:true})

/** @brief Approve or decline one request using its original 32-character identifier. */
async function submit(decline = false) {
  if (busy.value || !current.value) return
  error.value = ''
  busy.value = true
  try {
    const data = decline ? {pairing_id: id.value} : pairPayload(props.requests, id.value, deviceName.value, pin.value)
    await api('pin', decline ? 'DELETE' : 'POST', data)
    emit('complete', decline ? 'Request declined' : deviceName.value.trim() + ' paired')
  } catch (e) {
    error.value = e.message
    emit('refresh')
  } finally {
    pin.value = ''
    busy.value = false
  }
}
</script>
<template>
  <Modal title="Pair a device" label="Moonlight" :busy="busy" @close="emit('close')">
    <template v-if="!requests.length">
      <div class="wait"><MonitorSmartphone class="big accent"/>
        <span class="inline"><LoaderCircle v-if="!offline" class="spin"/>{{ offline ? 'Host unavailable' : 'Waiting for a request' }}</span>
      </div>
      <ol class="steps">
        <li>Open Moonlight and select <strong>{{ name }}</strong>.</li>
        <li v-if="endpoints.length">If it is missing, choose <strong>Add PC</strong> and enter the address for your connection.
          <button v-for="item in endpoints" :key="item.name" class="pair-address" @click="copyAddress(item.value)"
            title="Copy address">
            <span>{{ item.name }}</span><code>{{ item.value }}</code><Check v-if="copied===item.value"/><Copy v-else/>
          </button>
        </li>
        <li v-else>If it is missing, use <strong>Add PC</strong> and enter this PC’s address with its stream port.</li>
        <li>Keep the four-digit PIN visible. The entry field will appear here.</li>
      </ol>
      <button type="button" class="secondary block" @click="emit('refresh')"><RefreshCw/> Check again</button>
    </template>
    <form v-else @submit.prevent="submit()">
      <label>Request from
        <select :value="id" @change="select($event.target.value)" required :disabled="busy">
          <option disabled value="">Select the device in front of you</option>
          <option v-for="entry in requests" :key="entry.id" :value="entry.id">
            {{ entry.name || 'Moonlight' }} · {{ entry.address || 'Address unknown' }}
          </option>
        </select>
      </label>
      <label>Moonlight PIN<input ref="input" type="text" autocomplete="off" inputmode="numeric"
        class="pin" placeholder="0000" maxlength="4" required pattern="[0-9]{4}" :disabled="!current || busy"
        :value="pin" @input="pin=$event.target.value.replace(/\D/g, '').slice(0,4); $event.target.value=pin"/></label>
      <label>Device name<input v-model="deviceName" autocomplete="off" maxlength="128" placeholder="Steam Deck" :disabled="!current || busy" required/></label>
      <p class="small notice"><ShieldCheck/>Only pair a device you recognize. It will be able to see and control this PC.</p>
      <div class="actions">
        <button class="secondary" type="button" :disabled="!current || busy" @click="submit(true)">Decline</button>
        <button class="primary" :disabled="!current || busy || pin.length !== 4 || !deviceName.trim()">Pair device <LoaderCircle v-if="busy" class="spin"/><ArrowRight v-else/></button>
      </div>
    </form>
    <p class="error" role="alert" v-if="error">{{ error }}</p>
  </Modal>
</template>
