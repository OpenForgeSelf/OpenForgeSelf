import { defineConfig } from 'vitest/config'
import vue from '@vitejs/plugin-vue'
import AutoImport from 'unplugin-auto-import/vite'
import Components from 'unplugin-vue-components/vite'
import { ElementPlusResolver } from 'unplugin-vue-components/resolvers'
import { fileURLToPath, URL } from 'node:url'
/**
 * 插件前端的组件测试位于宿主 root 之外，插件自身不安装框架依赖（全仓唯一一份 Vue/EP，
 * 见 scripts/check-shared-deps.mjs 门禁），resolve.dedupe 把这些裸模块钉到宿主 root 解析。
 */

export default defineConfig({
  plugins: [
    vue(),
    AutoImport({
      resolvers: [ElementPlusResolver({ importStyle: false })],
    }),
    Components({
      resolvers: [ElementPlusResolver({ importStyle: false })],
    }),
  ],
  test: {
    globals: true,
    environment: 'jsdom',
    // 插件前端的纯逻辑单测也在此入口跑（`pnpm run test` 一条命令覆盖宿主 + 插件，
    // 避免为每个插件单独装一份 vitest）。插件只写 `*.test.ts`（`*.spec.ts` 留给 Playwright e2e）。
    include: [
      'src/**/*.{test,spec}.{ts,tsx}',
      '../Plugins/*/web/src/**/*.test.{ts,tsx}',
    ],
    exclude: [
      'node_modules',
      'dist',
      'e2e/**',
      '**/*.spec.ts',
      '**/*.test-d.ts',
    ],
    coverage: {
      provider: 'v8',
      reporter: ['text', 'json', 'html'],
      exclude: [
        'node_modules/',
        'src/**/*.d.ts',
        'src/main.ts',
        '**/*.config.ts',
        '**/*.config.js',
      ],
    },
  },
  resolve: {
    alias: {
      '@': fileURLToPath(new URL('./src', import.meta.url)),
    },
    // 插件已不再声明任何框架依赖（门禁 check:shared-deps 保证），插件测试文件里的
    // vue / element-plus 等裸模块名由 dedupe 统一从宿主 root 解析 —— 全仓物理上只有
    // 一份 Vue 和一份 Element Plus，不再需要按包名逐个 alias 的兼容层。
    dedupe: [
      'vue',
      'vue-router',
      'pinia',
      'element-plus',
      '@element-plus/icons-vue',
      '@vue/test-utils',
      '@vue/runtime-core',
    ],
  },
  server: {
    fs: {
      // 插件测试位于宿主 root 之外（../Plugins/*/web），
      // 必须显式放行，否则 Vite 拒绝加载并报 "Does the file exist?"（实为 fs allow 限制）。
      allow: [
        fileURLToPath(new URL('.', import.meta.url)),
        fileURLToPath(new URL('../Plugins', import.meta.url)),
      ],
    },
  },
})