/**
 * @file Read-only network policy for the portable Windows distribution.
 * Native command-line overrides protect the running process even on restart.
 */

/** @brief Only the Windows launcher inserts this marker. Full source builds use regular host settings. */
export const managed = typeof document !== 'undefined' &&
  document.querySelector('meta[name="suncat-managed"]')?.content === '1'

/** @brief Keep required settings explicit even where the advanced UI normally removes defaults. */
export function enforceProfile(config) {
  return {
    ...config,
    port: '48189',
    upnp: 'disabled',
    address_family: 'ipv4',
    origin_web_ui_allowed: 'pc',
    lan_encryption_mode: '2',
    wan_encryption_mode: '2',
    install_steam_audio_drivers: 'disabled',
  }
}
