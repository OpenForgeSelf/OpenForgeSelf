import { fileURLToPath, URL } from 'node:url'
import { defineConfig } from 'vite'
import vue from '@vitejs/plugin-vue'

/**
 * 数据库管理插件界面构建（契约与 ImGateway / QuickLinks 一致，spec 010）。
 *
 * - 共享依赖 external，由宿主 import map 解析同一份 Vue / Element Plus 实例。
 * - 模板中的 EP 组件须在各 SFC 显式从 element-plus 导入 ElXxx，
 *   并在 index.ts 按需引入对应 style/css。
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
      external: ['vue', 'vue-router', 'pinia', 'element-plus'],
      output: {
        entryFileNames: 'index.js',
        chunkFileNames: '[name].js',
        assetFileNames: 'style[extname]',
      },
    },
  },
})