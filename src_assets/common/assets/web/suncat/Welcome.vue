<script setup>
/** @file Local-only first-run account setup using Sunshine's native credentials endpoint. */
import { computed, ref } from 'vue'
import { ArrowRight, Eye, EyeOff, LockKeyhole, CheckCircle2, LoaderCircle } from '@lucide/vue'
import Scene from './Scene.vue'
import { api } from './api.js'
import mark from './mark.svg'

const standaloneSetup = document.querySelector('meta[name="suncat-setup"]')?.content === 'local'
const show = ref(false), busy = ref(false), saved = ref(false), message = ref('')
const account = ref('suncat'), secret = ref(''), repeat = ref('')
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
          <p v-if="standaloneSetup">Suncat is enabling streaming. Wait for the Windows app to say “Ready”, then sign in as <strong>{{ account.trim() }}</strong> in the dashboard.</p>
          <p v-else>Sign in as <strong>{{ account.trim() }}</strong> when your browser prompts you. Then open Moonlight to pair a device.</p>
          <a v-if="!standaloneSetup" href="/" class="button primary">Open Suncat <ArrowRight/></a>
        </template>
        <form v-else @submit.prevent="create">
          <h2>Set up your host</h2>
          <p>Choose a login for this dashboard. Your Windows and Steam passwords are separate.</p>
          <label>Username<input v-model="account" autocomplete="username" required maxlength="64" pattern="[a-zA-Z0-9_.\-]+" title="Use letters, numbers, periods, underscores or hyphens."/></label>
          <label>Password<span class="field-icon"><input v-model="secret" :type="show ? 'text' : 'password'" autocomplete="new-password" required minlength="12" maxlength="256" placeholder="At least 12 characters"/>
            <button type="button" class="icon" :aria-label="show ? 'Hide password' : 'Show password'" @click="show=!show"><EyeOff v-if="show"/><Eye v-else/></button>
          </span></label>
          <label>Confirm password<input v-model="repeat" type="password" autocomplete="new-password" required maxlength="256" placeholder="Re-enter password"/></label>
          <p class="error" v-if="repeat && secret !== repeat">Passwords do not match.</p>
          <p class="error" role="alert" v-if="message">{{ message }}</p>
          <button class="primary block" :disabled="busy || !valid">Create account <LoaderCircle v-if="busy" class="spin"/><ArrowRight v-else/></button>
          <p class="small inline"><LockKeyhole/> Your login stays on this PC.</p>
        </form>
      </div>
    </main>
  </div>
</template>
