import { fileURLToPath, URL } from 'node:url'
import { defineConfig } from 'vite'
import vue from '@vitejs/plugin-vue'

/**
 * 成本观测插件界面构建配置（契约见 specs/010-plugin-frontend-runtime，与 QuickLinks / TodoTracker 一致）。
 *
 * 要点：
 * - 产物为标准 ESM（lib 模式，formats: ['es']），入口固定 dist/index.js。
 * - 共享依赖（vue / element-plus）一律 external：产物内保留裸导入，由宿主 import map
 *   解析到宿主**同一份**实例，避免 Vue 双实例导致的响应式失效。
 * - 模板中的 EP 组件须在各 SFC 中显式从 element-plus 导入 ElXxx，
 *   并在入口 index.ts 按需引入各组件的 style/css；仅限宿主 exposeSharedDeps 已暴露的符号。
 */
export default defineConfig({
  plugins: [vue()],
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
      external: ['vue', 'element-plus'],
      output: {
        entryFileNames: 'index.js',
        chunkFileNames: '[name].js',
        assetFileNames: 'style[extname]',
      },
    },
  },
  server: {
    port: 7402,
    proxy: {
      // 本地开发时把插件端点代理到宿主
      '/api': { target: 'http://localhost:7300', changeOrigin: true },
    },
  },
})