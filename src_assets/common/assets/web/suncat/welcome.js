/** @file Mount the first-run account form without loading the dashboard. */
import './appearance.js'
import { createApp } from 'vue'
import Welcome from './Welcome.vue'
import './suncat.css'
import './forms.css'
import './appearance.css'

createApp(Welcome).mount('#suncat')
