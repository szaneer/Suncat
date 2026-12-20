/**
 * @file Build the four runtime-only Suncat pages and the six advanced Sunshine tools separately.
 * The normal dashboard never loads the legacy template compiler or the advanced settings bundle.
 */
import fs from 'node:fs'
import { resolve } from 'node:path'
import { defineConfig } from 'vite'
import { ViteEjsPlugin } from 'vite-plugin-ejs'
import vue from '@vitejs/plugin-vue'

const root = resolve('src_assets/common/assets/web')

export default defineConfig(({ mode }) => {
  const advanced = mode === 'advanced'
  const pages = advanced
    ? ['apps', 'config', 'featured', 'logout', 'password', 'troubleshooting']
    : ['index', 'pin', 'welcome', 'clients']
  const prefix = advanced ? 'suncat-tools-' : 'suncat-'
  const header = fs.readFileSync(resolve(root, 'template_header.html'))
  return {
    root,
    base: '/',
    publicDir: advanced ? 'public' : false,
    resolve: advanced ? { alias: { vue: 'vue/dist/vue.esm-bundler.js' } } : {},
    plugins: advanced ? [vue(), ViteEjsPlugin({ header })] : [vue()],
    build: {
      outDir: resolve('cmake-build-suncat/web'),
      emptyOutDir: !advanced,
      copyPublicDir: false,
      rollupOptions: {
        input: Object.fromEntries(pages.map(name => [name, resolve(root, name + '.html')])),
        output: {
          entryFileNames: 'assets/' + prefix + '[name]-[hash].js',
          chunkFileNames: 'assets/' + prefix + '[name]-[hash].js',
          assetFileNames: 'assets/' + prefix + '[name]-[hash][extname]',
        },
      },
    },
  }
})
