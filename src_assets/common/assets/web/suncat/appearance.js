/**
 * @file Choose a readable palette at launch. The browser remembers only an explicit
 * appearance preference. Denied storage leaves a fully working temporary choice.
 */
import { ref } from 'vue'

const system = window.matchMedia('(prefers-color-scheme: dark)')
const key = 'suncat-appearance'
const values = ['auto','light','dark']
export const appearance = ref('auto')
try {
  const cached = localStorage.getItem(key)
  if (values.includes(cached)) appearance.value = cached
} catch { /* No storage in a restricted browser. */ }

/** @brief Apply the active system or manual choice to all dashboard components. */
function render() {
  const theme = appearance.value === 'auto' ? (system.matches ? 'dark' : 'light') : appearance.value
  document.documentElement.dataset.theme = theme
  document.documentElement.style.colorScheme = theme
}

/** @brief Save only a validated rendering preference. */
export function choose(theme) {
  if (!values.includes(theme)) return
  appearance.value = theme
  render()
  try { localStorage.setItem(key,theme) } catch { /* This tab still honors the choice. */ }
}

system.addEventListener('change', render)
render()
