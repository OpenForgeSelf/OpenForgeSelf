import { readFileSync } from 'node:fs'
import { fileURLToPath, URL } from 'node:url'
import { defineConfig } from 'vite'
import vue from '@vitejs/plugin-vue'

// 版本串单一来源：视图内版本徽标从 plugin.json 构建期注入，禁止在视图里硬编码
// （2026-11-15 实测：清单 bump 后视图字面量滞后，徽标报旧版；PC-034 批 live 走查发现）
// 两路探测：原位构建时 plugin.json 在上级（../plugin.json）；
// 出树构建（scripts/build-plugin-web.ps1 会把 plugin.json 同拷进临时目录）时就在同级（./plugin.json）。
function readPluginManifest(): string {
  for (const rel of ['../plugin.json', './plugin.json']) {
    try {
      return readFileSync(fileURLToPath(new URL(rel, import.meta.url)), 'utf-8')
    } catch {
      /* try next location */
    }
  }
  throw new Error('plugin.json not found (原位或出树构建目录内均无)')
}

const pluginManifest = JSON.parse(readPluginManifest()) as { Version: string }

export default defineConfig({
  plugins: [vue()],
  define: {
    __PLUGIN_VERSION__: JSON.stringify(pluginManifest.Version),
  },
  build: {
    outDir: 'dist',
    emptyOutDir: false,
    cssCodeSplit: false,
    lib: {
      entry: fileURLToPath(new URL('./src/index.ts', import.meta.url)),
      formats: ['es'],
      fileName: () => 'index.js',
    },
    rollupOptions: {
      external: ['vue', 'vue-router', 'pinia', 'element-plus'],
      output: {
        entryFileNames: 'index.js',
        chunkFileNames: '[name].js',
        assetFileNames: 'style[extname]',
      },
    },
  },
})
