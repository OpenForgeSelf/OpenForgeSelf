import { fileURLToPath, URL } from 'node:url'
import { defineConfig } from 'vite'
import vue from '@vitejs/plugin-vue'

/**
 * ClockBadge 插件界面构建配置（形状同 Plugins/QuickLinks/web/vite.config.ts）。
 *
 * - 产物为标准 ESM（lib 模式），入口固定 dist/index.js，样式产物固定 style.css。
 * - vue / vue-router / pinia / element-plus 一律 external：产物保留裸导入，
 *   由宿主 import map 解析到宿主**同一份**实例。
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
      external: ['vue', 'vue-router', 'pinia', 'element-plus'],
      output: {
        entryFileNames: 'index.js',
        chunkFileNames: '[name].js',
        // 固定为 style.css：lib 模式下 CSS 是独立产物，宿主加载器按「入口同目录 style.css」注入 <link>。
        assetFileNames: 'style[extname]',
      },
    },
  },
})