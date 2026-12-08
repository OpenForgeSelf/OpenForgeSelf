import { fileURLToPath, URL } from 'node:url'
import { defineConfig } from 'vite'
import vue from '@vitejs/plugin-vue'

/**
 * IM 多渠道网关插件界面构建配置（契约与 AIAgent / DesignSystem 一致，specs/010-plugin-frontend-runtime）。
 *
 * 要点：
 * - 产物为标准 ESM（lib 模式，formats: ['es']），入口固定 dist/index.js。
 * - 共享依赖（vue / vue-router / pinia / element-plus）一律 external：
 *   由宿主页面 import map 解析到宿主同一份实例，避免 Vue 双实例。
 * - 模板中的 EP 组件须在各 SFC 中显式从 element-plus 导入 ElXxx，
 *   并在入口 index.ts 按需引入各组件的 style/css；仅限宿主 exposeSharedDeps 已暴露的符号。
 * - 配置页只读/写后端 /api/im-gateway/config、读 /api/im-gateway/status，
 *   认证从 localStorage['forge_api_token'] 取 token（与宿主 services/request.ts 一致）。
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
