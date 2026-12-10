/**
 * PC-045 类级守卫（G2）：插件前端 SFC 用 Element Plus 组件必须显式 import。
 *
 * 背景：插件 web 是独立预编译产物（vite lib 构建，无 unplugin 自动导入链），
 * SFC 模板里的 <el-*> 组件若未显式 `import { ElXxx } from 'element-plus'`，
 * 宿主侧构建绿、运行时才暴露组件解析失败（渲染成未知自定义元素，无 ARIA 角色、无样式）。
 * 见 docs/11-troubleshooting/problem-classes/PC-045。
 *
 * 2026-12-10 扩面（049 卡二次翻车：ElButton/ElSelect/ElOption 漏 import，ElDialog 守卫拦不住）：
 * 从「只锁 el-dialog」扩为「全量 el-* 扫描」——EP 组件集合在运行时从 element-plus
 * 包的真实导出抓取（零维护），kebab→Pascal 映射与官方导出命名一致（el-select-v2 → ElSelectV2）。
 * 检测逻辑抽为纯函数 findMissingEpImports，配反模式单测验证检测器自身有效。
 */
import { readFileSync, readdirSync, statSync } from 'node:fs';
import { join, sep } from 'node:path';
import { describe, expect, it } from 'vitest';

const repoRoot = join(__dirname, '..', '..', '..');
const pluginsWebSrc = join(repoRoot, 'Plugins');

function collectVueFiles(dir: string, acc: string[] = []): string[] {
  for (const name of readdirSync(dir)) {
    const full = join(dir, name);
    const st = statSync(full);
    if (st.isDirectory()) {
      if (name === 'node_modules' || name === 'dist') continue;
      collectVueFiles(full, acc);
    } else if (name.endsWith('.vue')) {
      acc.push(full);
    }
  }
  return acc;
}

/**
 * 检测 SFC 源码中「模板用到但未显式从 element-plus 导入」的组件名。
 * @param src SFC 全文
 * @param epComponents element-plus 的组件导出名集合（如 ElButton/ElSelectV2）
 * @returns 缺失导入的 PascalCase 组件名（升序）
 */
export function findMissingEpImports(src: string, epComponents: ReadonlySet<string>): string[] {
  // 剥 HTML 注释：文档性注释里的组件示例不应触发导入要求
  const body = src.replace(/<!--[\s\S]*?-->/g, '');
  // 抓模板用法：<el-xxx（后面跟空白/自闭合斜杠/闭合尖括号），kebab→Pascal 转换（补 El 前缀）
  const used = new Set<string>();
  for (const m of body.matchAll(/<el-([a-z][a-z0-9-]*)[\s/>]/g)) {
    used.add(
      'El' +
        m[1]
          .split('-')
          .map((seg) => seg.charAt(0).toUpperCase() + seg.slice(1))
          .join(''),
    );
  }
  const missing: string[] = [];
  for (const name of used) {
    // 不在 element-plus 导出集合的名字（自定义 el- 前缀元素等）不归本守卫管
    if (!epComponents.has(name)) continue;
    const re = new RegExp(
      `import\\s*\\{[^}]*\\b${name}\\b[^}]*\\}\\s*from\\s*['"]element-plus['"]`,
    );
    if (!re.test(body)) missing.push(name);
  }
  return missing.sort();
}

/** 从 element-plus 包导出抓组件名集合（El 开头的大驼峰值导出） */
async function loadEpComponentNames(): Promise<Set<string>> {
  const ep = (await import('element-plus')) as unknown as Record<string, unknown>;
  return new Set(Object.keys(ep).filter((k) => /^El[A-Z]/.test(k)));
}

describe('PC-045 检测函数（含反模式验证：确认检测器自身有效）', () => {
  const epNames = new Set(['ElButton', 'ElDialog', 'ElSelectV2', 'ElInput']);

  it('反模式：模板有用法但缺显式 import → 必须命中（若此用例失败说明检测器失效）', () => {
    const src = [
      '<template>',
      '  <el-dialog v-model="v"><el-button>确定</el-button></el-dialog>',
      '</template>',
      '<script setup lang="ts">',
      '// 漏 import：旧 dist 掩盖，运行时才炸',
      '</script>',
    ].join('\n');
    expect(findMissingEpImports(src, epNames)).toEqual(['ElButton', 'ElDialog']);
  });

  it('有用法且有显式 import → 不命中', () => {
    const src = [
      '<template>',
      '  <el-dialog v-model="v"><el-button>确定</el-button></el-dialog>',
      '</template>',
      '<script setup lang="ts">',
      '// 插件桥约定：EP 组件必须显式 import（多行导入也要能匹配）',
      'import {',
      '  ElButton,',
      '  ElDialog,',
      "} from 'element-plus'",
      '</script>',
    ].join('\n');
    expect(findMissingEpImports(src, epNames)).toEqual([]);
  });

  it('HTML 注释里的用法示例不误报；kebab→Pascal 映射与 EP 导出一致（v2 后缀）', () => {
    const src = [
      '<template>',
      '  <!-- 迁移示例：<el-select-v2 /> 用法参考 -->',
      '  <el-select-v2 :options="opts" />',
      '</template>',
      "<script setup lang=\"ts\">import { ElSelectV2 } from 'element-plus'</script>",
    ].join('\n');
    expect(findMissingEpImports(src, epNames)).toEqual([]);
  });

  it('非 element-plus 导出名的 el- 前缀元素不归本守卫管', () => {
    const src = '<template><el-fake-widget /></template>';
    expect(findMissingEpImports(src, epNames)).toEqual([]);
  });
});

describe('PC-045 插件 SFC 全量扫描：el-* 用法必须显式 import', () => {
  it('全部插件 SFC 无「有用法无导入」的漏网组件', async () => {
    const epNames = await loadEpComponentNames();
    const offenders: string[] = [];
    for (const file of collectVueFiles(pluginsWebSrc)) {
      const src = readFileSync(file, 'utf8');
      const missing = findMissingEpImports(src, epNames);
      if (missing.length > 0) {
        offenders.push(`${file.split(sep).join('/')} → 缺 ${missing.join(', ')}`);
      }
    }
    expect(
      offenders,
      `以下插件 SFC 用了 el-* 组件但缺显式导入（插件产物无 unplugin，运行时才炸，修复时记得 bump 插件版本重建 dist）：\n${offenders.join('\n')}`,
    ).toEqual([]);
  });
});
