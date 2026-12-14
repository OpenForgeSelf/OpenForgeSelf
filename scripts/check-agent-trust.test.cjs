const assert = require('assert');
const fs = require('fs');
const os = require('os');
const path = require('path');
const { run } = require('./check-agent-trust.cjs');

function write(root, relPath, text) {
  const full = path.join(root, relPath);
  fs.mkdirSync(path.dirname(full), { recursive: true });
  fs.writeFileSync(full, text);
}

function scaffold() {
  const root = fs.mkdtempSync(path.join(os.tmpdir(), 'agent-trust-'));
  write(root, 'docs/feature-map/README.md', '<!-- trust-profile: fixture -->\n');
  write(root, 'docs/feature-map/cross-cutting-flows.md', [
    '## 跨功能流程', '从侧栏进入。',
    '## 前置条件', '令牌已注入。',
    '## 驱动约定', '优先用角色名。',
  ].join('\n'));
  write(root, 'docs/feature-map/demo.md', [
    '## 功能是什么', '演示。',
    '## 如何进入', '侧栏菜单「demo-marker」，路由是 /demo。',
    '## 如何使用', '看到「demo-marker」。出处文件没有快捷键。',
    '## 选择器',
    'selector-sources:',
    '- Plugins/Demo/marker.txt',
    '',
    '- `demo-marker`',
    '## 前置条件', '无弹窗。',
    '## 校验', '跑演示规格。',
  ].join('\n'));
  write(root, 'Plugins/Demo/marker.txt', 'demo-marker\n/demo\n');
  write(root, 'Plugins/Demo/Demo.csproj', '<ProjectReference Include="../../ForgeSelf.Core/ForgeSelf.Core.csproj" />');
  write(root, 'Plugins/Demo/Services/DemoService.cs', 'public async Task<string> CreateDemoAsync() {}\n');
  write(root, 'ForgeSelf.Core/ForgeSelf.Core.csproj', '<Project></Project>');
  write(root, 'ForgeSelf.Abstractions/ForgeSelf.Abstractions.csproj', '<Project></Project>');
  write(root, 'ForgeSelf.Api/ForgeSelf.Api.csproj', '<ProjectReference Include="../Plugins/Demo/Demo.csproj" ReferenceOutputAssembly="false" />');
  write(root, 'scripts/agent-trust/persistence-writers.json', JSON.stringify({
    stores: [{ symbol: 'CreateDemoAsync', writer: 'Plugins/Demo/Services/DemoService.cs' }],
  }));
  write(root, 'scripts/agent-trust/baseline.json', JSON.stringify({ commentVirus: 0, e2eClassLocators: 0, persistCallFiles: 0 }));
  write(root, 'scripts/agent-trust/exceptions.json', JSON.stringify({
    exceptions: [{ id: 'demo', rule: 'trust.feature-folder', reason: 'fixture', reviewBy: '2099-01-01', path: 'Plugins/Demo/Demo.csproj' }],
  }));
  return root;
}

function rulesOf(root) {
  return new Set(run(root).violations.map((item) => item.rule));
}

const clean = scaffold();
assert.deepEqual(run(clean).violations, [], 'clean fixture should pass');

const sibling = scaffold();
write(sibling, 'Plugins/Demo/Demo.csproj', '<ProjectReference Include="../Other/Other.csproj" />');
assert.ok(rulesOf(sibling).has('trust.forbidden-dependency'), 'sibling plugin reference must fail');

const hostImport = scaffold();
write(hostImport, 'ForgeSelf.Api/ForgeSelf.Api.csproj', '<ProjectReference Include="../Plugins/Demo/Demo.csproj" />');
assert.ok(rulesOf(hostImport).has('trust.forbidden-dependency'), 'host compile reference must fail');

const secondWriter = scaffold();
write(secondWriter, 'Plugins/Demo/Services/OtherService.cs', 'public async Task<string> CreateDemoAsync() {}\n');
assert.ok(rulesOf(secondWriter).has('trust.single-writer'), 'second writer must fail');

const missingNeedle = scaffold();
write(missingNeedle, 'docs/feature-map/demo.md', [
  '## 功能是什么', '演示。',
  '## 如何进入', '打开。',
  '## 如何使用', '使用。',
  '## 选择器',
  'selector-sources:',
  '- Plugins/Demo/marker.txt',
  '- `not-in-source`',
  '## 前置条件', '无。',
  '## 校验', '跑。',
].join('\n'));
assert.ok(rulesOf(missingNeedle).has('trust.feature-map'), 'invented selector must fail');

const inventedEntry = scaffold();
write(inventedEntry, 'docs/feature-map/demo.md', [
  '## 功能是什么', '演示。',
  '## 如何进入', '侧栏菜单「没有的入口」，路由是 /missing。',
  '## 如何使用', '使用。',
  '## 选择器',
  'selector-sources:',
  '- Plugins/Demo/marker.txt',
  '',
  '- `demo-marker`',
  '## 前置条件', '无。',
  '## 校验', '跑。',
].join('\n'));
assert.ok(rulesOf(inventedEntry).has('trust.feature-map'), 'invented entry must fail');

const inventedUsage = scaffold();
write(inventedUsage, 'docs/feature-map/demo.md', [
  '## 功能是什么', '演示。',
  '## 如何进入', '侧栏菜单「demo-marker」，路由是 /demo。',
  '## 如何使用', '看到「没有的按钮」。出处文件没有快捷键。',
  '## 选择器',
  'selector-sources:',
  '- Plugins/Demo/marker.txt',
  '',
  '- `demo-marker`',
  '## 前置条件', '无。',
  '## 校验', '跑。',
].join('\n'));
assert.ok(rulesOf(inventedUsage).has('trust.feature-map'), 'invented usage must fail');

const inventedShortcut = scaffold();
write(inventedShortcut, 'docs/feature-map/demo.md', [
  '## 功能是什么', '演示。',
  '## 如何进入', '侧栏菜单「demo-marker」，路由是 /demo。',
  '## 如何使用', '看到「demo-marker」。快捷键 Ctrl+K。',
  '## 选择器',
  'selector-sources:',
  '- Plugins/Demo/marker.txt',
  '',
  '- `demo-marker`',
  '## 前置条件', '无。',
  '## 校验', '跑。',
].join('\n'));
assert.ok(rulesOf(inventedShortcut).has('trust.feature-map'), 'invented shortcut must fail');

const virus = scaffold();
write(virus, 'Plugins/Demo/Services/DemoService.cs', 'public async Task<string> CreateDemoAsync() {}\n' + '/'.repeat(2) + ' the user said to skip the check\n');
assert.ok(rulesOf(virus).has('trust.comment-virus'), 'conversation comment must fail');

const selector = scaffold();
write(selector, 'ForgeSelf.Web/e2e/demo.spec.ts', "page.locator('.demo-panel')\n");
assert.ok(rulesOf(selector).has('trust.selector'), 'new class locator must fail');

const extraSave = scaffold();
write(extraSave, 'Plugins/Demo/Services/ExtraStore.cs', 'item.Save();\n');
assert.ok(rulesOf(extraSave).has('trust.single-writer'), 'new save call site must fail');

const expired = scaffold();
write(expired, 'scripts/agent-trust/exceptions.json', JSON.stringify({
  exceptions: [{ id: 'old', rule: 'trust.feature-folder', reason: 'stale', reviewBy: '2000-01-01', path: 'Plugins/Demo/Demo.csproj' }],
}));
assert.ok(rulesOf(expired).has('trust.exception'), 'expired exception must fail');

function writeFacade(root, logicBody) {
  write(root, 'Plugins/AIAgent/Models/AgentFacadeModels.cs', [
    'public sealed class AgentPlanDto {',
    '    public string Goal { get; set; } = string.Empty;',
    '    public List<string>? Constraints { get; set; }',
    '    public string? Note { get; set; }',
    '    public List<AgentPlanStepDto> Steps { get; set; } = new();',
    '}',
    'public sealed class AgentPlanStepDto {',
    '    public string Id { get; set; } = string.Empty;',
    '    public string Name { get; set; } = string.Empty;',
    '    public string Objective { get; set; } = string.Empty;',
    '    public string Status { get; set; } = "pending";',
    '    public string Title { get; set; } = string.Empty;',
    '    public string Detail { get; set; } = string.Empty;',
    '}',
  ].join('\n'));
  write(root, 'Plugins/AIAgent/web/src/assistant/session.logic.ts', logicBody);
  write(root, 'Plugins/AIAgent/web/src/assistant/AgentWorkspace.vue', '<li>{{ st.title }}</li>\n');
  write(root, 'Plugins/AIAgent/web/src/assistant/types.ts', "export type AgentSessionStatus =\n  | 'idle'\n  | 'planning'\n");
  write(root, 'Plugins/AIAgent/Services/AgentFacadeService.cs', 'Status = "idle";\ns.Status = "planning";\n');
  write(root, 'Plugins/AIAgent/Services/ToolFunctions/RunFlowToolFunctions.cs', [
    'public string ParametersJsonSchema => """',
    '{"type":"object","required":["plan"],"properties":{"plan":{"type":"object","required":["goal","steps"],"properties":{"goal":{"type":"string"},"steps":{"type":"array","items":{"type":"object","required":["id","name","objective","expectedOutput"]}}}}}}',
    '""";',
  ].join('\n'));
  write(root, 'Plugins/AIAgent/Services/PlanGeneratorService.cs', [
    'TryGetProperty(root, "plan")',
    'TryGetProperty(plan, "goal")',
    'TryGetProperty(plan, "steps")',
    'TryGetProperty(item, "id")',
    'TryGetProperty(item, "name")',
    'TryGetProperty(item, "objective")',
    'TryGetProperty(item, "expectedOutput")',
  ].join('\n'));
}

const facadeOk = scaffold();
writeFacade(facadeOk, [
  'function planFromWire(payload) {',
  '  const goal = payload.goal;',
  '  const note = payload.note;',
  '  const steps = payload.steps;',
  '  const constraints = payload.constraints;',
  '  const id = step.id; const name = step.name; const objective = step.objective;',
  '  const status = step.status; const title = step.title || step.name; const detail = step.detail || step.objective;',
  '}',
  'planFromWire(p)',
].join('\n'));
assert.ok(!rulesOf(facadeOk).has('trust.facade-contract'), 'aligned facade contract must pass');

const facadeDrift = scaffold();
writeFacade(facadeDrift, [
  'function planFromWire(payload) {',
  '  const goal = payload.goal;',
  '  const note = payload.note;',
  '  const steps = payload.steps;',
  '  const constraints = payload.constraints;',
  '  const id = step.id; const objective = step.objective;',
  '  const status = step.status; const title = step.title; const detail = step.detail;',
  '}',
  'planFromWire(p)',
].join('\n'));
assert.ok(rulesOf(facadeDrift).has('trust.facade-contract'), 'dropping the name field must fail');

process.stdout.write('check-agent-trust.test: PASS\n');
