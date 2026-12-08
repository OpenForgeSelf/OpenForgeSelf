import { fileURLToPath, URL } from 'node:url'
import { defineConfig } from 'vite'
import vue from '@vitejs/plugin-vue'

/**
 * 设计系统插件界面构建配置（契约与 AIAgent 一致，specs/010-plugin-frontend-runtime）。
 *
 * 要点：
 * - 产物为标准 ESM（lib 模式，formats: ['es']），入口固定 dist/index.js。
 * - 共享依赖（vue / vue-router / pinia / element-plus）一律 external：
 *   由宿主页面 import map 解析到宿主同一份实例，避免 Vue 双实例。
 * - 交互控件（按钮 / 表单 / 确认）走 Element Plus：各 SFC 须显式 `import { ElXxx } from 'element-plus'`，
 *   运行时经宿主 import map 解析到同一份实例；样式在 `src/index.ts` 自备 CSS 侧车。
 * - 工作台表格与 token 演示仍大量用 `--ds-*` 原生皮肤类（`ds-input` 等），与 EP 表单并存。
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
        // 固定为 style.css：lib 模式下 CSS 是独立产物、不会被 JS 引用，
        // 宿主加载器按「入口同目录的 style.css」约定注入 <link>。
        assetFileNames: 'style[extname]',
      },
    },
  },
})
