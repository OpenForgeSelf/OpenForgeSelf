import { fileURLToPath, URL } from 'node:url'
import { defineConfig } from 'vite'
import vue from '@vitejs/plugin-vue'

/**
 * sems 插件界面构建配置（spec 010 插件界面远程加载）。
 * 产物为标准 ESM（lib 模式），入口固定 dist/index.js；共享依赖 external，
 * 由宿主页面的 import map 解析到宿主同一份实例，避免 Vue 双实例。
 * 模板中的 EP 组件须在各 SFC 中显式从 element-plus 导入 ElXxx，
 * 并在 src/index.ts 按需引入各组件的 style/css（仅限 exposeSharedDeps 已暴露符号）。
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