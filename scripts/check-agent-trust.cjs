#!/usr/bin/env node
/**
 * 信任闭环守卫。把「纠正 agent 时优先加固更强的一层」落成可重复命令。
 * 用法：node scripts/check-agent-trust.cjs [--root <dir>] [--print-baseline]
 * 退出码 0 = 通过，1 = 有违规。
 */
const fs = require('fs');
const path = require('path');

const SKIP_DIRS = new Set([
  'node_modules', '.git', 'bin', 'obj', 'dist', '.temp', 'screenshots', 'coverage', '.forgeself',
  'publish', 'artifacts', 'TestResults', 'logs', 'wwwroot',
]);

const CODE_ROOTS = [
  'ForgeSelf.Api',
  'ForgeSelf.Core',
  'ForgeSelf.Abstractions',
  'ForgeSelf.Host',
  'ForgeSelf.UpdateAgent',
  'ForgeSelf.Web/src',
  'ForgeSelf.Web/e2e',
  'ForgeSelf.Web/ct',
  'Plugins',
  'scripts',
];

function productMapNames(repoRoot) {
  const names = ['cross-cutting-flows.md'];
  const pluginsDir = path.join(repoRoot, 'Plugins');
  if (!exists(pluginsDir)) return names;
  for (const dir of fs.readdirSync(pluginsDir)) {
    const manifest = path.join(pluginsDir, dir, 'plugin.json');
    if (!exists(manifest)) continue;
    let json;
    try {
      json = JSON.parse(readText(manifest).replace(/^\uFEFF/, ''));
    } catch {
      continue;
    }
    if (json.frontend && json.frontend.route && json.Id) names.push(`${json.Id}.md`);
  }
  return names;
}

const PRODUCT_WRITERS = [
  { symbol: 'CreateTodoAsync', writer: 'Plugins/TodoTracker/Services/TodoService.cs' },
  { symbol: 'AppendAsync', writer: 'Plugins/TodoTracker/Services/TaskExecutionService.cs' },
];

const FEATURE_HEADINGS = ['功能是什么', '如何进入', '如何使用', '选择器', '前置条件', '校验'];

const COMMENT_VIRUS = /用户刚才|按对话|as requested|the user said|per the conversation|对话里说/i;

function parseArgs(argv) {
  const args = argv.slice(2);
  let repoRoot = path.resolve(__dirname, '..');
  let printBaseline = false;
  for (let i = 0; i < args.length; i++) {
    if (args[i] === '--root' && args[i + 1]) {
      repoRoot = path.resolve(args[i + 1]);
      i++;
    } else if (args[i] === '--print-baseline') {
      printBaseline = true;
    }
  }
  return { repoRoot, printBaseline };
}

function rel(repoRoot, file) {
  return path.relative(repoRoot, file).replace(/\\/g, '/');
}

function readText(file) {
  return fs.readFileSync(file, 'utf8');
}

function exists(file) {
  return fs.existsSync(file);
}

function walk(dir, onFile) {
  if (!exists(dir)) return;
  for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
    if (SKIP_DIRS.has(entry.name)) continue;
    const full = path.join(dir, entry.name);
    if (entry.isDirectory()) walk(full, onFile);
    else if (entry.isFile()) onFile(full);
  }
}

function walkCode(repoRoot, onFile) {
  for (const root of CODE_ROOTS) walk(path.join(repoRoot, root), onFile);
}

function isTestPath(relPath) {
  return /(^|\/)[^/]*Tests?(\/|\.)/i.test(relPath) || relPath.includes('.Tests/') || relPath.includes('/Tests/');
}

function profileOf(repoRoot) {
  const readme = path.join(repoRoot, 'docs', 'feature-map', 'README.md');
  if (!exists(readme)) return 'missing';
  const text = readText(readme);
  if (text.includes('trust-profile: product')) return 'product';
  if (text.includes('trust-profile: fixture')) return 'fixture';
  return 'unknown';
}

function sectionBody(markdown, heading) {
  const re = new RegExp(`^## ${heading}\\s*$`, 'm');
  const match = re.exec(markdown);
  if (!match) return null;
  const rest = markdown.slice(match.index + match[0].length);
  const next = rest.search(/^## /m);
  return next === -1 ? rest : rest.slice(0, next);
}

function commentFragments(content) {
  const fragments = [];
  const blocks = content.match(/<!--[\s\S]*?-->/g) || [];
  fragments.push(...blocks);
  for (const line of content.split('\n')) {
    const idx = line.indexOf('//');
    if (idx >= 0) fragments.push(line.slice(idx + 2));
  }
  return fragments;
}

function collectCommentHits(repoRoot) {
  const hits = [];
  const exts = new Set(['.cs', '.vue', '.ts', '.tsx', '.js', '.mjs', '.cjs']);
  walkCode(repoRoot, (file) => {
    const ext = path.extname(file).toLowerCase();
    if (!exts.has(ext)) return;
    const relPath = rel(repoRoot, file);
    if (relPath.startsWith('docs/') || relPath.startsWith('scripts/agent-trust/')) return;
    const lines = readText(file).split('\n');
    lines.forEach((line, index) => {
      const fragments = commentFragments(line);
      if (fragments.some((fragment) => COMMENT_VIRUS.test(fragment))) {
        hits.push(`${relPath}:${index + 1}`);
      }
    });
  });
  return hits;
}

function countPersistFiles(repoRoot) {
  let count = 0;
  walkCode(repoRoot, (file) => {
    if (!file.endsWith('.cs')) return;
    const relPath = rel(repoRoot, file);
    if (isTestPath(relPath)) return;
    const text = readText(file);
    if (text.includes('.InsertAsync(') || text.includes('.Save(')) count += 1;
  });
  return count;
}

function countClassLocators(repoRoot) {
  let count = 0;
  const root = path.join(repoRoot, 'ForgeSelf.Web', 'e2e');
  walk(root, (file) => {
    if (!file.endsWith('.ts')) return;
    const text = readText(file);
    const matches = text.match(/locator\(\s*['"`]\./g);
    if (matches) count += matches.length;
  });
  return count;
}

function checkBoundaries(repoRoot, violations) {
  const pluginsDir = path.join(repoRoot, 'Plugins');
  if (!exists(pluginsDir)) return;
  const loose = fs.readdirSync(pluginsDir).filter((name) => name.endsWith('.cs'));
  for (const name of loose) {
    violations.push({
      rule: 'trust.feature-folder',
      file: `Plugins/${name}`,
      message: '新功能应落在独立插件目录，不要在 Plugins 根上加散落源文件',
    });
  }

  walk(pluginsDir, (file) => {
    if (!file.endsWith('.csproj')) return;
    const relPath = rel(repoRoot, file);
    if (isTestPath(relPath)) return;
    const text = readText(file);
    const refs = text.match(/Include="([^"]+\.csproj)"/g) || [];
    for (const raw of refs) {
      const include = raw.slice('Include="'.length, -1).replace(/\\/g, '/');
      if (/^\.\.\/[^/]+\/[^/]+\.csproj$/.test(include)) {
        violations.push({
          rule: 'trust.forbidden-dependency',
          file: relPath,
          message: `插件不得引用另一个插件（${include}）。框架层只允许引用宿主契约项目`,
        });
      }
    }
  });

  for (const project of ['ForgeSelf.Core', 'ForgeSelf.Abstractions']) {
    const dir = path.join(repoRoot, project);
    if (!exists(dir)) continue;
    walk(dir, (file) => {
      if (!file.endsWith('.csproj')) return;
      const text = readText(file);
      if (text.includes('Plugins\\') || text.includes('Plugins/')) {
        violations.push({
          rule: 'trust.kernel-isolation',
          file: rel(repoRoot, file),
          message: '契约/内核项目不得引用插件业务代码',
        });
      }
    });
  }

  const hostProj = path.join(repoRoot, 'ForgeSelf.Api', 'ForgeSelf.Api.csproj');
  if (!exists(hostProj)) return;
  const hostText = readText(hostProj);
  const tags = hostText.match(/<ProjectReference\b[^>]*\/>/g) || [];
  let pluginRefs = 0;
  for (const tag of tags) {
    if (!tag.includes('Plugins\\') && !tag.includes('Plugins/')) continue;
    pluginRefs++;
    if (!tag.includes('ReferenceOutputAssembly="false"')) {
      violations.push({
        rule: 'trust.forbidden-dependency',
        file: 'ForgeSelf.Api/ForgeSelf.Api.csproj',
        message: '宿主引用插件只能用于构建顺序，必须带 ReferenceOutputAssembly="false"',
      });
    }
  }
  if (pluginRefs === 0) {
    violations.push({
      rule: 'trust.forbidden-dependency',
      file: 'ForgeSelf.Api/ForgeSelf.Api.csproj',
      message: '未扫到任何插件构建引用，守卫会空转',
    });
  }
}

function escapeRegExp(value) {
  return value.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
}

// 登记项的「实现定义」匹配：
//   kind=async（默认，沿用原口径）：`async Task ... Symbol(`。
//   kind=sync：同步方法声明（访问修饰符 + 返回类型 + 符号 + '('）→ 同步写入方也能登记。
//     刻意不匹配「调用点」与「接口声明」（接口无访问修饰符）→ 既能登记同步写入方，
//     又仍能查出第二处实现（同步写入方的单写者约束不被削弱）。
function definitionPattern(symbol, kind) {
  const escaped = escapeRegExp(symbol);
  if (kind === 'sync') {
    return new RegExp(
      '^[ \\t]*(?:public|internal|private|protected)\\s+'
      + '(?:(?:static|sealed|override|virtual|async|new|partial|extern|unsafe)\\s+)*'
      + `(?:[A-Za-z_][\\w<>,\\[\\]\\.?]*\\s+)+${escaped}\\s*(?:<[^>\\n]*>)?\\s*\\(`,
      'm',
    );
  }
  return new RegExp(`${'\\' + 'b'}async\\s+Task(?:<[^>]+>)?\\s+${escaped}\\s*\\(`);
}

function checkWriters(repoRoot, violations, product) {
  const registryPath = path.join(repoRoot, 'scripts', 'agent-trust', 'persistence-writers.json');
  if (!exists(registryPath)) {
    violations.push({
      rule: 'trust.single-writer',
      file: 'scripts/agent-trust/persistence-writers.json',
      message: '缺少持久化写入方登记',
    });
    return;
  }
  const registry = JSON.parse(readText(registryPath));
  const stores = Array.isArray(registry.stores) ? registry.stores : [];
  if (product) {
    for (const required of PRODUCT_WRITERS) {
      const found = stores.some((store) => store.symbol === required.symbol && store.writer === required.writer);
      if (!found) {
        violations.push({
          rule: 'trust.single-writer',
          file: 'scripts/agent-trust/persistence-writers.json',
          message: `产品登记缺少 ${required.symbol} → ${required.writer}`,
        });
      }
    }
  }
  const definitions = new Map();
  const patterns = new Map();
  for (const store of stores) {
    if (!store.symbol) continue;
    patterns.set(store.symbol, definitionPattern(store.symbol, store.kind));
  }
  walkCode(repoRoot, (file) => {
    if (!file.endsWith('.cs')) return;
    const relPath = rel(repoRoot, file);
    if (isTestPath(relPath)) return;
    const text = readText(file);
    for (const store of stores) {
      if (!store.symbol) continue;
      const re = patterns.get(store.symbol);
      if (re.test(text)) {
        const list = definitions.get(store.symbol) || [];
        list.push(relPath);
        definitions.set(store.symbol, list);
      }
    }
  });
  for (const store of stores) {
    const writer = String(store.writer || '').replace(/\\/g, '/');
    const defs = definitions.get(store.symbol) || [];
    if (!defs.includes(writer)) {
      violations.push({
        rule: 'trust.single-writer',
        file: writer,
        message: `${store.symbol} 的实现不在登记的唯一写入方里（实际：${defs.join(', ') || '无'}）`,
      });
    }
    const extras = defs.filter((file) => file !== writer);
    for (const extra of extras) {
      violations.push({
        rule: 'trust.single-writer',
        file: extra,
        message: `${store.symbol} 出现第二处实现；持久化写入方只能有一个`,
      });
    }
  }
}

// 文档里「像路径」的标记（如 ForgeSelf.Web/src/views/MemoryView.vue）：
// 它是**被引用的文件**，不是界面文案 → 判据是「文件真实存在 + 已登记进 selector-sources」，
// 而不是「这串字符出现在出处文件的内容里」（后者对路径恒假 → 上游漂移型误报）。
const PATH_MARKER_RE = /^[A-Za-z0-9_.\-]+(?:\/[A-Za-z0-9_.\-]+)*\.[A-Za-z0-9]{1,10}$/;

function isPathMarker(value) {
  return value.includes('/') && !value.startsWith('/') && PATH_MARKER_RE.test(value);
}

/** 把一节里的 `反引号` / 「书名号」标记拆成「界面文案」与「文件路径」两类。 */
function splitMarkers(section) {
  const labels = [];
  const paths = [];
  for (const match of section.matchAll(/`([^`\n]+)`/g)) {
    const value = match[1].trim();
    if (!value || value.startsWith('/')) continue;
    if (isPathMarker(value)) paths.push(value);
    else labels.push(value);
  }
  for (const match of section.matchAll(/「([^」\n]+)」/g)) {
    const value = match[1].trim();
    if (!value || value === '出处文件没有快捷键') continue;
    if (isPathMarker(value)) paths.push(value);
    else labels.push(value);
  }
  return { labels, paths };
}

/** 文件路径标记的核对：必须真实存在，且必须登记进 selector-sources（文档的出处清单要全）。 */
function checkPathMarkers(repoRoot, relPath, paths, sources, violations) {
  for (const marker of paths) {
    if (!exists(path.join(repoRoot, marker))) {
      violations.push({
        rule: 'trust.feature-map',
        file: relPath,
        message: `引用的文件不存在：${marker}`,
      });
      continue;
    }
    if (!sources.includes(marker)) {
      violations.push({
        rule: 'trust.feature-map',
        file: relPath,
        message: `引用的文件未登记到 selector-sources：${marker}`,
      });
    }
  }
}

function checkUsageAndShortcuts(repoRoot, relPath, entry, usage, sources, corpus, violations) {
  const { labels, paths } = splitMarkers(usage);
  const hasUiSource = sources.some((source) => source.endsWith('.vue') || source.includes('/e2e/'));
  if (hasUiSource && labels.length === 0) {
    violations.push({
      rule: 'trust.feature-map',
      file: relPath,
      message: '有界面出处时，如何使用必须写出处文件里存在的点击或标题文案',
    });
  }
  for (const needle of labels) {
    if (!corpus.includes(needle)) {
      violations.push({
        rule: 'trust.feature-map',
        file: relPath,
        message: `如何使用「${needle}」没有出现在 selector-sources 指向的文件里`,
      });
    }
  }
  checkPathMarkers(repoRoot, relPath, paths, sources, violations);
  const blob = `${entry}\n${usage}`;
  const shortcuts = [...blob.matchAll(/(?:Ctrl|Alt|Shift|Meta)(?:\+[A-Za-z0-9]+)+/g)].map((match) => match[0]);
  if (shortcuts.length === 0) {
    if (!blob.includes('出处文件没有快捷键')) {
      violations.push({
        rule: 'trust.feature-map',
        file: relPath,
        message: '没有快捷键时必须写「出处文件没有快捷键」',
      });
    }
    return;
  }
  for (const shortcut of shortcuts) {
    if (!corpus.includes(shortcut)) {
      violations.push({
        rule: 'trust.feature-map',
        file: relPath,
        message: `快捷键「${shortcut}」没有出现在 selector-sources 指向的文件里`,
      });
    }
  }
}

function entryTokens(section) {
  const labels = [];
  const routes = [];
  const paths = [];
  for (const match of section.matchAll(/`([^`\n]+)`/g)) {
    const value = match[1].trim();
    if (!value) continue;
    if (value.startsWith('/')) routes.push(value);
    else if (isPathMarker(value)) paths.push(value);
    else labels.push(value);
  }
  for (const match of section.matchAll(/「([^」\n]+)」/g)) {
    const value = match[1].trim();
    if (!value) continue;
    if (isPathMarker(value)) paths.push(value);
    else labels.push(value);
  }
  for (const match of section.matchAll(/(^|[^A-Za-z0-9])(\/[A-Za-z0-9][A-Za-z0-9-]*)/g)) {
    routes.push(match[2]);
  }
  return { labels, routes, paths };
}

function checkFeatureMaps(repoRoot, violations, product) {
  const dir = path.join(repoRoot, 'docs', 'feature-map');
  if (!exists(dir)) {
    violations.push({ rule: 'trust.feature-map', file: 'docs/feature-map', message: '缺少功能地图目录' });
    return;
  }
  if (product) {
    for (const name of productMapNames(repoRoot)) {
      if (!exists(path.join(dir, name))) {
        violations.push({ rule: 'trust.feature-map', file: `docs/feature-map/${name}`, message: '带界面的插件必须有一份功能地图' });
      }
    }
  }
  for (const name of fs.readdirSync(dir)) {
    if (!name.endsWith('.md') || name === 'README.md') continue;
    const relPath = `docs/feature-map/${name}`;
    const text = readText(path.join(dir, name));
    if (name === 'cross-cutting-flows.md') {
      for (const heading of ['跨功能流程', '前置条件', '驱动约定']) {
        if (sectionBody(text, heading) == null) {
          violations.push({ rule: 'trust.feature-map', file: relPath, message: `缺少「${heading}」` });
        }
      }
      continue;
    }
    for (const heading of FEATURE_HEADINGS) {
      if (sectionBody(text, heading) == null) {
        violations.push({ rule: 'trust.feature-map', file: relPath, message: `缺少「${heading}」` });
      }
    }
    const selector = sectionBody(text, '选择器');
    if (selector == null) continue;
    const sources = [];
    let listing = false;
    for (const line of selector.split('\n')) {
      if (line.trim() === 'selector-sources:') {
        listing = true;
        continue;
      }
      if (!listing) continue;
      const item = line.match(/^\s*-\s+(\S+)\s*$/);
      if (item && item[1].includes('/') && !item[1].includes('`')) sources.push(item[1]);
      else if (line.trim() !== '' && !line.trim().startsWith('-')) listing = false;
    }
    if (sources.length === 0) {
      violations.push({ rule: 'trust.feature-map', file: relPath, message: '选择器节缺少 selector-sources' });
      continue;
    }
    let corpus = '';
    for (const source of sources) {
      const full = path.join(repoRoot, source);
      if (!exists(full)) {
        violations.push({ rule: 'trust.feature-map', file: relPath, message: `选择器出处不存在：${source}` });
        continue;
      }
      corpus += `\n${readText(full)}`;
    }
    const markers = [...selector.matchAll(/`([^`\n]+)`/g)]
      .map((match) => match[1].trim())
      .filter(Boolean);
    if (markers.length === 0) {
      violations.push({ rule: 'trust.feature-map', file: relPath, message: '选择器节没有任何可核对的标记' });
    }
    for (const needle of markers.filter((marker) => !isPathMarker(marker))) {
      if (!corpus.includes(needle)) {
        violations.push({
          rule: 'trust.feature-map',
          file: relPath,
          message: `选择器「${needle}」没有出现在 selector-sources 指向的文件里`,
        });
      }
    }
    checkPathMarkers(repoRoot, relPath, markers.filter(isPathMarker), sources, violations);
    const entry = sectionBody(text, '如何进入');
    if (entry != null) {
      const tokens = entryTokens(entry);
      if (tokens.labels.length === 0 || tokens.routes.length === 0) {
        violations.push({
          rule: 'trust.feature-map',
          file: relPath,
          message: '如何进入必须同时写出处文件里存在的菜单名和路由',
        });
      }
      for (const needle of [...tokens.labels, ...tokens.routes]) {
        if (!corpus.includes(needle)) {
          violations.push({
            rule: 'trust.feature-map',
            file: relPath,
            message: `如何进入「${needle}」没有出现在 selector-sources 指向的文件里`,
          });
        }
      }
      checkPathMarkers(repoRoot, relPath, tokens.paths, sources, violations);
    }
    const usage = sectionBody(text, '如何使用');
    if (entry != null && usage != null) {
      checkUsageAndShortcuts(repoRoot, relPath, entry, usage, sources, corpus, violations);
    }
  }
}

function checkBaseline(repoRoot, violations) {
  const baselinePath = path.join(repoRoot, 'scripts', 'agent-trust', 'baseline.json');
  if (!exists(baselinePath)) {
    violations.push({ rule: 'trust.ratchet', file: 'scripts/agent-trust/baseline.json', message: '缺少棘轮基线' });
    return null;
  }
  const baseline = JSON.parse(readText(baselinePath));
  const commentHits = collectCommentHits(repoRoot);
  if (commentHits.length > baseline.commentVirus) {
    violations.push({
      rule: 'trust.comment-virus',
      file: commentHits[0] || 'scripts/agent-trust/baseline.json',
      message: `对话复述型注释从 ${baseline.commentVirus} 增到 ${commentHits.length}。先改代码或静态检查，不要用注释记录对话`,
    });
  }
  const classLocators = countClassLocators(repoRoot);
  const persistCallFiles = countPersistFiles(repoRoot);
  if (classLocators > baseline.e2eClassLocators) {
    violations.push({
      rule: 'trust.selector',
      file: 'ForgeSelf.Web/e2e',
      message: `e2e 类选择器从 ${baseline.e2eClassLocators} 增到 ${classLocators}。新定位优先用角色、ARIA 或 data 属性`,
    });
  }
  if (typeof baseline.persistCallFiles !== 'number' || persistCallFiles > baseline.persistCallFiles) {
    violations.push({
      rule: 'trust.single-writer',
      file: 'scripts/agent-trust/baseline.json',
      message: `出现 .Save( 或 .InsertAsync( 的源文件从 ${baseline.persistCallFiles} 增到 ${persistCallFiles}。新的持久化写入要登记到 persistence-writers.json，并在复审后才更新基线`,
    });
  }
  return { commentVirus: commentHits.length, e2eClassLocators: classLocators, persistCallFiles, commentHits };
}

function checkExceptions(repoRoot, violations) {
  const file = path.join(repoRoot, 'scripts', 'agent-trust', 'exceptions.json');
  if (!exists(file)) {
    violations.push({ rule: 'trust.exception', file: 'scripts/agent-trust/exceptions.json', message: '缺少显式例外清单' });
    return;
  }
  const data = JSON.parse(readText(file));
  const today = new Date();
  const todayKey = `${today.getFullYear()}-${String(today.getMonth() + 1).padStart(2, '0')}-${String(today.getDate()).padStart(2, '0')}`;
  for (const item of data.exceptions || []) {
    if (!item.id || !item.rule || !item.reason || !item.reviewBy) {
      violations.push({ rule: 'trust.exception', file: 'scripts/agent-trust/exceptions.json', message: '例外必须有 id、rule、reason、reviewBy' });
      continue;
    }
    if (item.reviewBy < todayKey) {
      violations.push({
        rule: 'trust.exception',
        file: 'scripts/agent-trust/exceptions.json',
        message: `例外 ${item.id} 已过复审日 ${item.reviewBy}，架构变更时必须重新审核`,
      });
    }
    if (item.path && !exists(path.join(repoRoot, item.path))) {
      violations.push({
        rule: 'trust.exception',
        file: 'scripts/agent-trust/exceptions.json',
        message: `例外 ${item.id} 指向的文件不存在：${item.path}`,
      });
    }
  }
}

function checkWiring(repoRoot, violations, product) {
  if (!product) return;
  const agents = path.join(repoRoot, 'AGENTS.md');
  const skill = path.join(repoRoot, '.agents', 'skills', 'agent-trust-loop', 'SKILL.md');
  const closure = path.join(repoRoot, '.agents', 'skills', 'problem-class-closure', 'SKILL.md');
  const e2e = path.join(repoRoot, '.agents', 'skills', 'e2e-testing', 'SKILL.md');
  const expect = [
    [agents, 'agent-trust-loop', 'AGENTS.md 技能表未登记信任闭环'],
    [skill, '先复现', '信任技能缺少「先复现再交给修复」'],
    [skill, 'node scripts/check-agent-trust.cjs', '信任技能没有指向固定 CLI'],
    [closure, 'agent-trust-loop', '问题类闭环没有接上五层顺序'],
    [e2e, '功能地图', 'e2e 技能没有接上功能地图的选择器约定'],
  ];
  for (const [file, needle, message] of expect) {
    if (!exists(file) || !readText(file).includes(needle)) {
      violations.push({ rule: 'trust.wiring', file: rel(repoRoot, file), message });
    }
  }
  const xcode = path.join(repoRoot, 'ForgeSelf.Api', 'Data', 'XCodeConfig.cs');
  if (!exists(xcode)) {
    violations.push({ rule: 'trust.single-registry', file: 'ForgeSelf.Api/Data/XCodeConfig.cs', message: '插件库登记文件缺失' });
  } else {
    const hits = [];
    walkCode(repoRoot, (file) => {
      if (!file.endsWith('.cs')) return;
      const relPath = rel(repoRoot, file);
      if (isTestPath(relPath)) return;
      if (readText(file).includes('IReadOnlyDictionary<string, string> PluginDbs')) hits.push(relPath);
    });
    if (hits.length !== 1 || hits[0] !== 'ForgeSelf.Api/Data/XCodeConfig.cs') {
      violations.push({
        rule: 'trust.single-registry',
        file: hits[0] || 'ForgeSelf.Api/Data/XCodeConfig.cs',
        message: `PluginDbs 登记必须只有一处，实际：${hits.join(', ') || '无'}`,
      });
    }
  }
}

function braceBody(text, start) {
  const open = text.indexOf('{', start);
  if (open < 0) return null;
  let depth = 0;
  for (let i = open; i < text.length; i++) {
    const ch = text[i];
    if (ch === '{') depth++;
    else if (ch === '}') {
      depth--;
      if (depth === 0) return text.slice(open + 1, i);
    }
  }
  return null;
}

function classBody(text, className) {
  const marker = `class ${className}`;
  let from = 0;
  while (from < text.length) {
    const at = text.indexOf(marker, from);
    if (at < 0) return null;
    const next = text[at + marker.length];
    if (!next || !/[A-Za-z0-9_]/.test(next)) return braceBody(text, at);
    from = at + marker.length;
  }
  return null;
}

function publicPropertyNames(body) {
  const names = [];
  const re = /^\s*public\s+(?!class\b|sealed\b|interface\b|record\b)(?:[\w.?]+(?:<[^>\n]+>)?\??)\s+(\w+)\b/gm;
  for (const match of body.matchAll(re)) names.push(match[1]);
  return names;
}

function camel(name) {
  return name.length ? name[0].toLowerCase() + name.slice(1) : name;
}

function collectSchemaRequired(node, out) {
  if (!node || typeof node !== 'object') return;
  if (Array.isArray(node.required)) {
    for (const name of node.required) {
      if (typeof name === 'string') out.push(name);
    }
  }
  if (node.properties && typeof node.properties === 'object') {
    for (const value of Object.values(node.properties)) collectSchemaRequired(value, out);
  }
  if (node.items) collectSchemaRequired(node.items, out);
}

function checkFacadeContract(repoRoot, violations) {
  const modelsPath = 'Plugins/AIAgent/Models/AgentFacadeModels.cs';
  const modelsFile = path.join(repoRoot, modelsPath);
  if (!exists(modelsFile)) return;

  const push = (file, message) => violations.push({ rule: 'trust.facade-contract', file, message });
  const models = readText(modelsFile);
  const planBody = classBody(models, 'AgentPlanDto');
  const stepBody = classBody(models, 'AgentPlanStepDto');
  if (!planBody || !stepBody) {
    push(modelsPath, '缺少 AgentPlanDto 或 AgentPlanStepDto，计划契约无法核对');
    return;
  }
  const planFields = publicPropertyNames(planBody).map(camel);
  const stepFields = publicPropertyNames(stepBody).map(camel);
  if (planFields.length === 0 || stepFields.length === 0) {
    push(modelsPath, '计划 DTO 没有扫到公开属性');
    return;
  }

  const logicPath = 'Plugins/AIAgent/web/src/assistant/session.logic.ts';
  const logicFile = path.join(repoRoot, logicPath);
  if (!exists(logicFile)) {
    push(logicPath, '缺少计划事件归一面');
    return;
  }
  const logic = readText(logicFile);
  const fn = logic.match(/\bfunction\s+planFromWire\b/);
  const fnBody = fn ? braceBody(logic, fn.index) : null;
  if (!fnBody) {
    push(logicPath, 'plan.proposed 必须经 planFromWire 把后端字段收成卡片字段');
    return;
  }
  if (!logic.includes('planFromWire(p)')) {
    push(logicPath, 'plan.proposed / plan.updated 必须调用 planFromWire(p)');
  }
  for (const field of [...planFields, ...stepFields]) {
    if (!fnBody.includes(field)) {
      push(logicPath, `planFromWire 没有读取后端计划字段 ${field}`);
    }
  }

  const viewPath = 'Plugins/AIAgent/web/src/assistant/AgentWorkspace.vue';
  const viewFile = path.join(repoRoot, viewPath);
  if (!exists(viewFile) || !readText(viewFile).includes('st.title')) {
    push(viewPath, '计划卡片必须显示归一后的 st.title');
  }

  const typesPath = 'Plugins/AIAgent/web/src/assistant/types.ts';
  const typesFile = path.join(repoRoot, typesPath);
  const servicePath = 'Plugins/AIAgent/Services/AgentFacadeService.cs';
  const serviceFile = path.join(repoRoot, servicePath);
  if (!exists(typesFile) || !exists(serviceFile)) {
    push(typesPath, '会话状态的前后端来源不齐');
  } else {
    const types = readText(typesFile);
    const statusStart = types.search(/export\s+type\s+AgentSessionStatus\b/);
    const afterStatus = statusStart >= 0 ? types.slice(statusStart) : '';
    const statusEnd = afterStatus.search(/\nexport\s/);
    const statusBody = statusEnd > 0 ? afterStatus.slice(0, statusEnd) : afterStatus.slice(0, 400);
    const statuses = [...statusBody.matchAll(/'([a-z_]+)'/g)].map((match) => match[1]);
    const service = readText(serviceFile);
    if (statuses.length === 0) push(typesPath, '没有扫到 AgentSessionStatus');
    for (const status of statuses) {
      if (!service.includes(`"${status}"`)) {
        push(servicePath, `前端会话状态 ${status} 在门面服务里没有对应字面量`);
      }
    }
  }

  const schemaPath = 'Plugins/AIAgent/Services/ToolFunctions/RunFlowToolFunctions.cs';
  const parserPath = 'Plugins/AIAgent/Services/PlanGeneratorService.cs';
  const schemaFile = path.join(repoRoot, schemaPath);
  const parserFile = path.join(repoRoot, parserPath);
  if (!exists(schemaFile) || !exists(parserFile)) {
    push(schemaPath, 'submit_plan 的 schema 或解析器缺失');
    return;
  }
  const schemaText = readText(schemaFile);
  const toolAt = schemaText.search(/\bclass\s+SubmitPlanToolFunction\b/);
  const schemaSlice = toolAt >= 0 ? schemaText.slice(toolAt) : schemaText;
  const raw = schemaSlice.match(/ParametersJsonSchema\s*=>\s*"""([\s\S]*?)"""/);
  if (!raw) {
    push(schemaPath, 'submit_plan 的 ParametersJsonSchema 不是可扫描的原始字符串');
    return;
  }
  let schema;
  try {
    schema = JSON.parse(raw[1]);
  } catch (err) {
    push(schemaPath, `submit_plan schema 不是合法 JSON：${err.message}`);
    return;
  }
  const required = [];
  collectSchemaRequired(schema, required);
  const parser = readText(parserFile);
  for (const name of required) {
    const needle = new RegExp(`TryGetProperty\\([^\\n]*,\\s*"${name}"`);
    if (!needle.test(parser)) {
      push(parserPath, `submit_plan schema 要求 ${name}，解析器没有读取`);
    }
  }
}

function run(repoRoot) {
  const violations = [];
  const product = profileOf(repoRoot) === 'product';
  if (profileOf(repoRoot) === 'unknown') {
    violations.push({
      rule: 'trust.feature-map',
      file: 'docs/feature-map/README.md',
      message: '功能地图说明缺少 trust-profile',
    });
  }
  checkBoundaries(repoRoot, violations);
  checkWriters(repoRoot, violations, product);
  checkFeatureMaps(repoRoot, violations, product);
  const counts = checkBaseline(repoRoot, violations);
  checkExceptions(repoRoot, violations);
  checkWiring(repoRoot, violations, product);
  checkFacadeContract(repoRoot, violations);
  return { violations, counts, product };
}

function main() {
  const { repoRoot, printBaseline } = parseArgs(process.argv);
  if (printBaseline) {
    const commentHits = collectCommentHits(repoRoot);
    const payload = {
      commentVirus: commentHits.length,
      e2eClassLocators: countClassLocators(repoRoot),
      persistCallFiles: countPersistFiles(repoRoot),
      commentHits,
    };
    process.stdout.write(`${JSON.stringify(payload, null, 2)}\n`);
    process.exit(0);
  }
  const { violations } = run(repoRoot);
  if (violations.length === 0) {
    process.stdout.write('check-agent-trust: PASS\n');
    process.exit(0);
  }
  for (const item of violations) {
    process.stdout.write(`[trust] FAIL ${item.rule} ${item.file}: ${item.message}\n`);
  }
  process.stdout.write(`check-agent-trust: FAIL (${violations.length})\n`);
  process.exit(1);
}

module.exports = { run, collectCommentHits, countClassLocators };

if (require.main === module) main();
