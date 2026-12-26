<script setup>
/** @file Local-only first-run account setup using Sunshine's native credentials endpoint. */
import { computed, ref } from 'vue'
import { ArrowRight, Eye, EyeOff, LockKeyhole, CheckCircle2, LoaderCircle } from '@lucide/vue'
import Scene from './Scene.vue'
import { api } from './api.js'
import mark from './mark.svg'

const standaloneSetup = document.querySelector('meta[name="suncat-setup"]')?.content === 'local'
const show = ref(false), busy = ref(false), saved = ref(false), message = ref('')
const account = ref('suncat'), secret = ref(''), repeat = ref(''), confirmed = ref(false)
const mismatch = computed(() => confirmed.value && repeat.value.length > 0 && secret.value !== repeat.value)
const valid = computed(() => /^[a-zA-Z0-9_.-]{1,64}$/.test(account.value.trim()) &&
  secret.value.length >= 12 && secret.value === repeat.value)

/** @brief Submit exactly once and clear sensitive fields after a successful response. */
async function create() {
  if (!valid.value || busy.value) return
  busy.value = true
  message.value = ''
  try {
    await api('password', 'POST', {newUsername: account.value.trim(),
      newPassword: secret.value, confirmNewPassword: repeat.value})
    saved.value = true
    secret.value = repeat.value = ''
  } catch (e) { message.value = e.message }
  finally { busy.value = false }
}
</script>
<template>
  <div class="onboard">
    <main class="setup">
      <div class="intro">
        <Scene/>
        <div class="brand"><img :src="mark" alt=""/>Suncat</div>
        <div><div class="eyebrow">Moonlight host</div><h1>Your PC.<br>Any screen.</h1></div>
      </div>
      <div class="account">
        <template v-if="saved">
          <CheckCircle2 class="big accent"/>
          <h2>Account created</h2>
          <p v-if="standaloneSetup" role="status">Suncat will open your dashboard when the host is ready. Sign in as <strong>{{ account.trim() }}</strong>.</p>
          <p v-else>Sign in as <strong>{{ account.trim() }}</strong> when your browser prompts you. Then open Moonlight to pair a device.</p>
          <a href="/" class="button primary">{{ standaloneSetup ? 'Open dashboard' : 'Open Suncat' }} <ArrowRight/></a>
          <p v-if="standaloneSetup" class="small">Still waiting? In the Suncat window, choose Dashboard only to manage settings without a display.</p>
        </template>
        <form v-else @submit.prevent="create">
          <h2>Set up your host</h2>
          <p>Choose a login for this dashboard. Your Windows and Steam passwords are separate.</p>
          <label>Username<input v-model="account" autocomplete="username" required maxlength="64" pattern="[a-zA-Z0-9_.\-]+" title="Use letters, numbers, periods, underscores or hyphens."/></label>
          <label>Password<span class="field-icon"><input v-model="secret" :type="show ? 'text' : 'password'" autocomplete="new-password" required minlength="12" maxlength="256" placeholder="At least 12 characters"/>
            <button type="button" class="icon" :aria-label="show ? 'Hide password' : 'Show password'" @click="show=!show"><EyeOff v-if="show"/><Eye v-else/></button>
          </span></label>
          <label>Confirm password<input v-model="repeat" type="password" autocomplete="new-password" required maxlength="256" placeholder="Re-enter password"
            @focus="confirmed=false" @blur="confirmed=true" :aria-invalid="mismatch" :aria-describedby="mismatch ? 'confirm-error' : undefined"/></label>
          <p class="error" v-if="mismatch" id="confirm-error" role="alert">Passwords do not match.</p>
          <p class="error" role="alert" v-if="message">{{ message }}</p>
          <button class="primary block" :disabled="busy || !valid">Create account <LoaderCircle v-if="busy" class="spin"/><ArrowRight v-else/></button>
          <p class="small inline"><LockKeyhole/> Your login stays on this PC.</p>
        </form>
      </div>
    </main>
  </div>
</template>
