<script setup>
/** @file A native modal with focus containment, dismissal and focus restoration. */
import { onMounted, onBeforeUnmount, ref } from 'vue'
import { X } from '@lucide/vue'
defineProps({ title: String, label: String, busy: Boolean })
const emit = defineEmits(['close'])
const dialog = ref(null)
onMounted(() => dialog.value.showModal())
onBeforeUnmount(() => dialog.value.close())
</script>

<template>
  <dialog ref="dialog" aria-labelledby="dialog-title" @cancel.prevent="!busy && emit('close')"
    @click.self="!busy && emit('close')">
    <section class="dialog-content">
      <div class="row start">
        <div><p class="eyebrow accent" v-if="label">{{ label }}</p><h2 id="dialog-title">{{ title }}</h2></div>
        <button class="icon" :disabled="busy" type="button" aria-label="Close" @click="emit('close')"><X/></button>
      </div>
      <slot/>
    </section>
  </dialog>
</template>
