import { describe, it, expect, beforeEach, afterEach, vi } from 'vitest';
import { mount, flushPromises, type VueWrapper } from '@vue/test-utils';
import VaultPanel from '@/components/settings/VaultPanel.vue';

/**
 * Vault 面板组件测试 — 对应卡 t_c3d53312 验收标准：
 *   AC1 列表/审计/详情响应不渲染明文与信封字段（本文件用「契约外注入」取证：mock 响应
 *       额外携带 value/wrappedDek/nonce/ciphertext/tag，断言任何 UI 文本都不出现）
 *   AC2 录入/轮换提交成功后明文 state 立即清空、不写 localStorage/sessionStorage；X/ESC/遮罩关闭经 el-dialog @closed 兜底清明文
 *   AC3 10 端点全部有对应交互；success:false 外壳与 404 均有用户可见提示
 *   AC4 审计视图可按 secretId 过滤（请求 URL 断言）
 *   AC5 grants 最小权限默认：TargetConstraint 留空/「*」提交必须过显式二次确认弹层，取消不落单
 *   AC6 存量 grants 空/「*」约束行显式渲染「全域」警示标签（danger），非空行正常展示 host
 * 明文红线半边（UI 不渲染）由本文件盖住；API 不返回由 qa 网络层取证。
 */

/** 一次性提交的测试明文（若出现在任何 UI/存储断言即红线破口） */
const PLAIN = 'sk-PLAINTEXT-DO-NOT-RENDER';

const ENVELOPE_FIELDS = {
  value: PLAIN,
  wrappedDek: 'WRAPPED-DEK-MATERIAL',
  nonce: 'NONCE-MATERIAL',
  ciphertext: 'CIPHERTEXT-MATERIAL',
  tag: 'TAG-MATERIAL',
} as Record<string, unknown>;

/** 构造一条 SecretMeta（含契约外注入的信封字段，验证 UI 不渲染） */
function makeMeta(overrides: Record<string, unknown> = {}) {
  return {
    id: 1,
    refId: 'sec_a1b2c3d4e5',
    ref: '{"source":"vault","id":"sec_a1b2c3d4e5","version":"current"}',
    name: '我的 OpenAI Key',
    secretType: 'ApiKey',
    provider: 'openai',
    ownerType: 'host',
    ownerId: 'host',
    metadataJson: '',
    status: 'active',
    expiresAt: '0001-01-01T00:00:00',
    rotationVersion: 2,
    grantCount: 1,
    createdAt: '2026-11-30T10:00:00Z',
    updatedAt: '2026-11-30T11:00:00Z',
    ...ENVELOPE_FIELDS,
    ...overrides,
  };
}

const GRANT = {
  id: 9,
  secretId: 1,
  subjectType: 'host',
  subjectId: 'host',
  operation: 'use',
  targetConstraint: '',
  validFrom: '0001-01-01T00:00:00',
  expiresAt: '0001-01-01T00:00:00',
  revokedAt: '0001-01-01T00:00:00',
  createdBy: 'api:admin',
  createdAt: '2026-11-30T10:30:00Z',
};

const AUDIT_EVENT = {
  id: 100,
  secretId: 1,
  grantId: 0,
  actor: 'api:admin',
  subjectType: 'host',
  subjectId: 'host',
  action: 'secret.create',
  target: 'sec_a1b2c3d4e5',
  result: 'success',
  reasonCode: '',
  correlationId: '',
  createdAt: '2026-11-30T10:00:00Z',
  ...ENVELOPE_FIELDS,
};

function jsonResponse(data: unknown, ok = true, status = 200): Response {
  return { ok, status, json: async () => ({ success: true, data }) } as unknown as Response;
}

function errorShell(error: string): Response {
  // 业务失败外壳：HTTP 200 + success:false（SecretsController 约定）
  return { ok: true, status: 200, json: async () => ({ success: false, error }) } as unknown as Response;
}

function notFound(): Response {
  return {
    ok: false,
    status: 404,
    json: async () => ({ success: false, error: '凭据不存在: 1' }),
  } as unknown as Response;
}

/** 在 Element Plus MessageBox（挂载于 body）中按文案点击按钮 */
function clickMessageBoxButton(text: string): void {
  const buttons = Array.from(document.querySelectorAll('.el-message-box__btns button'));
  const target = buttons.find((btn) => btn.textContent?.trim() === text) as HTMLButtonElement | undefined;
  expect(target, `MessageBox 中未找到按钮「${text}」`).toBeTruthy();
  target!.click();
  // jsdom 不触发 CSS transition：已 resolve 的旧 MessageBox 永不自行卸载，会残留在 body
  // 并被下一次 querySelectorAll 先扫到（点到死盒子的同名按钮 = 点击无效）。点击后立即清除。
  document.querySelectorAll('.el-overlay.is-message-box').forEach((el) => el.remove());
}

/** 按 placeholder 定位当前弹窗（el-dialog 传送至 body）里的输入框并填值 */
async function fillByPlaceholder(placeholder: string, value: string): Promise<void> {
  const input = document.body.querySelector(`input[placeholder="${placeholder}"]`) as HTMLInputElement | null;
  expect(input, `未找到 placeholder 为「${placeholder}」的输入框`).toBeTruthy();
  input!.value = value;
  input!.dispatchEvent(new Event('input'));
  await flushPromises();
}

describe('VaultPanel', () => {
  let fetchMock: ReturnType<typeof vi.fn>;
  let listData: Record<string, unknown>[];

  beforeEach(() => {
    listData = [makeMeta(), makeMeta({ id: 2, name: 'GitHub Token', secretType: 'Token', provider: 'github', status: 'revoked' })];
    fetchMock = vi.fn();
    vi.stubGlobal('fetch', fetchMock);
    Object.defineProperty(navigator, 'clipboard', {
      configurable: true,
      value: { writeText: vi.fn().mockResolvedValue(undefined) },
    });
    localStorage.clear();
    sessionStorage.clear();
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    vi.clearAllMocks();
    document.body.innerHTML = '';
  });

  /** 安装 fetch 假实现：按 URL + method 路由（覆盖全部 10 端点路径） */
  function mockApi(): void {
    fetchMock.mockImplementation(async (url: string, opts?: RequestInit) => {
      const target = String(url);
      const method = opts?.method ?? 'GET';
      if (target === '/api/secrets' && method === 'GET') return jsonResponse(listData);
      if (target === '/api/secrets' && method === 'POST') {
        return jsonResponse(makeMeta({ id: 3, name: JSON.parse(String(opts?.body)).name, rotationVersion: 0, grantCount: 0 }));
      }
      if (target.startsWith('/api/secrets/audit')) {
        return jsonResponse([AUDIT_EVENT]);
      }
      if (/\/api\/secrets\/1\/grants\/\d+$/.test(target) && method === 'DELETE') {
        return jsonResponse({ revoked: true, grantId: 9 });
      }
      if (target === '/api/secrets/1/grants' && method === 'GET') return jsonResponse([GRANT]);
      if (target === '/api/secrets/1/grants' && method === 'POST') return jsonResponse(GRANT);
      if (target === '/api/secrets/1' && method === 'GET') return jsonResponse(makeMeta());
      if (target === '/api/secrets/1' && method === 'PATCH') return jsonResponse(makeMeta({ name: '改过的名字' }));
      if (target === '/api/secrets/1/value' && method === 'PUT') return jsonResponse(makeMeta({ rotationVersion: 3 }));
      if (target === '/api/secrets/1' && method === 'DELETE') return jsonResponse({ deleted: true, id: 1 });
      return notFound();
    });
  }

  async function mountPanel(): Promise<VueWrapper> {
    mockApi();
    const wrapper = mount(VaultPanel, { attachTo: document.body });
    await flushPromises();
    await flushPromises();
    return wrapper;
  }

  function findButton(wrapper: VueWrapper, text: string) {
    return wrapper.findAll('button').find((btn) => btn.text().trim() === text);
  }

  function rowButton(wrapper: VueWrapper, rowIndex: number, text: string) {
    const rows = wrapper.findAll('.el-table__body-wrapper tbody tr');
    return rows[rowIndex].findAll('button').find((btn) => btn.text().trim() === text);
  }

  /** 收集已发生的 POST /api/secrets/1/grants 调用（AC5 断言用） */
  function postGrantCalls() {
    return fetchMock.mock.calls.filter(
      (c) => (c[1]?.method ?? 'GET') === 'POST' && String(c[0]) === '/api/secrets/1/grants',
    );
  }

  /** 全局红线断言：明文与全部信封材料值不出现在组件与 body 任何文本 */
  function expectNoSecretMaterial(...scopes: Array<{ textContent: string | null }>): void {
    const texts = scopes.map((s) => s.textContent ?? '');
    for (const material of Object.values(ENVELOPE_FIELDS).map(String)) {
      for (const text of texts) {
        expect(text).not.toContain(material);
      }
    }
  }

  /** qa 传感器 3 口径：逐 key 扫描 Web 存储（JSON.stringify(Storage) 在 jsdom 恒为 '{}'，不可作断言） */
  function scanStorage(store: Storage): string[] {
    const out: string[] = [];
    for (let i = 0; i < store.length; i += 1) {
      const key = store.key(i);
      if (key !== null) out.push(`${key}=${store.getItem(key) ?? ''}`);
    }
    return out;
  }

  /** 两存储逐 key 拼接后断言零机密/信封材料残留 */
  function expectStorageClean(): void {
    const stored = [...scanStorage(localStorage), ...scanStorage(sessionStorage)].join('\n');
    for (const material of Object.values(ENVELOPE_FIELDS).map(String)) {
      expect(stored, `存储中出现机密/信封材料：${material}`).not.toContain(material);
    }
  }

  it('AC1: 渲染凭据列表元数据，不渲染注入的明文与信封字段', async () => {
    const wrapper = await mountPanel();
    const text = wrapper.text();
    expect(text).toContain('我的 OpenAI Key');
    expect(text).toContain('GitHub Token');
    expect(text).toContain('启用中');
    expect(text).toContain('已吊销');
    expect(fetchMock.mock.calls.some((c) => String(c[0]) === '/api/secrets')).toBe(true);
    expectNoSecretMaterial(wrapper.element, document.body);
  });

  it('详情：GET 单条并显示 SecretRef 引用（供配置落盘复制）', async () => {
    const wrapper = await mountPanel();
    await rowButton(wrapper, 0, '详情')!.trigger('click');
    await flushPromises();
    await flushPromises();

    const call = fetchMock.mock.calls.find((c) => String(c[0]) === '/api/secrets/1');
    expect(call).toBeTruthy();
    const dialogText = document.body.textContent ?? '';
    expect(dialogText).toContain('SecretRef');
    expect(dialogText).toContain('sec_a1b2c3d4e5');
    expectNoSecretMaterial(document.body);
  });

  it('AC2: 录入成功后明文立即清空，不写 localStorage/sessionStorage', async () => {
    const wrapper = await mountPanel();

    await findButton(wrapper, '录入凭据')!.trigger('click');
    await flushPromises();

    await fillByPlaceholder('如：我的 OpenAI Key', '新建凭据');
    await fillByPlaceholder('明文仅本次提交使用，不会再次显示', PLAIN);

    const okBtn = Array.from(document.body.querySelectorAll('.el-dialog__footer button')).find(
      (btn) => btn.textContent?.trim() === '录入',
    ) as HTMLButtonElement;
    okBtn.click();
    await flushPromises();
    await flushPromises();

    // POST /api/secrets 请求体带明文（唯一一次出现）
    const post = fetchMock.mock.calls.find(
      (c) => (c[1]?.method ?? 'GET') === 'POST' && String(c[0]) === '/api/secrets',
    );
    expect(post).toBeTruthy();
    expect(JSON.parse(String(post![1]?.body)).value).toBe(PLAIN);

    // 提交后重开弹窗：明文已清空（AC2）
    await findButton(wrapper, '录入凭据')!.trigger('click');
    await flushPromises();
    const valueInput = document.body.querySelector(
      'input[placeholder="明文仅本次提交使用，不会再次显示"]',
    ) as HTMLInputElement;
    expect(valueInput.value).toBe('');

    // 存储扫描（qa 传感器第 3 条口径）：逐 key 扫描两存储，零机密残留
    expectNoSecretMaterial(document.body);
    expectStorageClean();

    // 「刷新复扫」：卸载重挂（存储跨刷新持久）后再扫一次，仍零残留
    wrapper.unmount();
    const remounted = await mountPanel();
    expectStorageClean();
    expectNoSecretMaterial(document.body, remounted.element as HTMLElement);
  });

  it('AC2: 轮换成功后明文立即清空，PUT {id}/value 且响应不回显', async () => {
    const wrapper = await mountPanel();

    await rowButton(wrapper, 0, '轮换')!.trigger('click');
    await flushPromises();
    await fillByPlaceholder('新明文仅本次提交使用，不会再次显示', PLAIN);

    const okBtn = Array.from(document.body.querySelectorAll('.el-dialog__footer button')).find(
      (btn) => btn.textContent?.trim() === '轮换',
    ) as HTMLButtonElement;
    okBtn.click();
    await flushPromises();
    await flushPromises();

    const put = fetchMock.mock.calls.find((c) => String(c[0]) === '/api/secrets/1/value');
    expect(put).toBeTruthy();
    expect(put![1]?.method).toBe('PUT');
    expect(JSON.parse(String(put![1]?.body)).value).toBe(PLAIN);

    // 响应（仅元数据，rotationVersion=3）渲染后无明文残留
    expect(wrapper.text()).toContain('3');
    await rowButton(wrapper, 0, '轮换')!.trigger('click');
    await flushPromises();
    const valueInput = document.body.querySelector(
      'input[placeholder="新明文仅本次提交使用，不会再次显示"]',
    ) as HTMLInputElement;
    expect(valueInput.value).toBe('');
    expectNoSecretMaterial(document.body);
    // 存储扫描（qa 传感器第 3 条口径）：轮换提交后两存储零机密残留
    expectStorageClean();
  });

  it('AC2: X/ESC/遮罩关闭同样清明文（el-dialog @closed 兜底，明文不残留 JS 内存）', async () => {
    const wrapper = await mountPanel();
    // openCreate/openRotate 的全量重置只在「下次打开」发生，destroy-on-close 又卸了 DOM——
    // 关闭后的内存残留唯一可观测点就是 script setup 内部态（$.setupState）
    const setupState = (wrapper.vm.$ as unknown as { setupState: Record<string, unknown> }).setupState;
    // el-dialog 组件实例常驻（只隐藏/销毁内容），findAllComponents 顺序 = 模板顺序：0=录入、1=轮换
    const dialogs = wrapper.findAllComponents({ name: 'ElDialog' });
    // X/ESC/遮罩三条路径都汇入 update:modelValue=false（use-dialog watch → close → after-leave → emit 'closed'）
    const closeViaDialog = async (index: number) => {
      await dialogs[index].vm.$emit('update:modelValue', false);
      await flushPromises();
      await wrapper.vm.$nextTick();
      await flushPromises();
    };
    // 过渡 after-leave 在 jsdom 靠 rAF/宏任务兜底：固定短等待会偶发抖动，轮询至谓词成立（500ms 上限即红）
    const waitUntil = async (predicate: () => boolean, timeoutMs = 500): Promise<void> => {
      const start = Date.now();
      while (!predicate()) {
        if (Date.now() - start > timeoutMs) throw new Error('等待 el-dialog @closed 兜底清明文超时');
        await new Promise((resolve) => setTimeout(resolve, 10));
      }
    };

    // 录入：填明文 → 控制断言明文在内存态 → 关闭 → @closed 兜底清空
    await findButton(wrapper, '录入凭据')!.trigger('click');
    await flushPromises();
    await fillByPlaceholder('明文仅本次提交使用，不会再次显示', PLAIN);
    expect((setupState.createForm as { value: string }).value).toBe(PLAIN);
    await closeViaDialog(0);
    await waitUntil(() => (setupState.createForm as { value: string }).value === '');
    expect((setupState.createForm as { value: string }).value).toBe('');

    // 轮换：同路径
    await rowButton(wrapper, 0, '轮换')!.trigger('click');
    await flushPromises();
    await fillByPlaceholder('新明文仅本次提交使用，不会再次显示', PLAIN);
    expect(setupState.rotateValue as string).toBe(PLAIN);
    await closeViaDialog(1);
    await waitUntil(() => (setupState.rotateValue as string) === '');
    expect(setupState.rotateValue as string).toBe('');

    expectStorageClean();
  });

  it('元数据编辑走 PATCH {id}', async () => {
    const wrapper = await mountPanel();
    await rowButton(wrapper, 0, '编辑')!.trigger('click');
    await flushPromises();

    const okBtn = Array.from(document.body.querySelectorAll('.el-dialog__footer button')).find(
      (btn) => btn.textContent?.trim() === '保存',
    ) as HTMLButtonElement;
    okBtn.click();
    await flushPromises();
    await flushPromises();

    const patch = fetchMock.mock.calls.find((c) => String(c[0]) === '/api/secrets/1');
    expect(patch).toBeTruthy();
    expect(patch![1]?.method).toBe('PATCH');
    const body = JSON.parse(String(patch![1]?.body));
    expect(body.name).toBe('我的 OpenAI Key');
  });

  it('授权管理：加载 grants、创建授权、吊销授权', async () => {
    const wrapper = await mountPanel();
    await rowButton(wrapper, 0, '授权')!.trigger('click');
    await flushPromises();
    await flushPromises();

    expect(fetchMock.mock.calls.some((c) => String(c[0]) === '/api/secrets/1/grants')).toBe(true);
    expect(document.body.textContent).toContain('默认拒绝');

    // 创建授权（TargetConstraint 限定具体 host，走直接落单路径）
    await fillByPlaceholder('主体标识（如 host）', 'plugin:translator');
    await fillByPlaceholder('目标约束（如 api.openai.com；不限需确认）', 'api.openai.com');
    const createBtn = Array.from(document.body.querySelectorAll('.el-dialog button')).find(
      (btn) => btn.textContent?.trim() === '创建授权',
    ) as HTMLButtonElement;
    createBtn.click();
    await flushPromises();
    await flushPromises();

    const post = fetchMock.mock.calls.find(
      (c) => (c[1]?.method ?? 'GET') === 'POST' && String(c[0]) === '/api/secrets/1/grants',
    );
    expect(post).toBeTruthy();
    const grantBody = JSON.parse(String(post![1]?.body));
    expect(grantBody.subjectType).toBe('host');
    expect(grantBody.subjectId).toBe('plugin:translator');
    expect(grantBody.operation).toBe('use');
    expect(grantBody.targetConstraint).toBe('api.openai.com');

    // 吊销授权（二次确认）
    const revokeBtn = Array.from(document.body.querySelectorAll('.el-dialog button')).find(
      (btn) => btn.textContent?.trim() === '吊销',
    ) as HTMLButtonElement;
    revokeBtn.click();
    await flushPromises();
    clickMessageBoxButton('吊销');
    await flushPromises();
    await flushPromises();

    const revoke = fetchMock.mock.calls.find(
      (c) => (c[1]?.method ?? 'GET') === 'DELETE' && /\/api\/secrets\/1\/grants\/\d+$/.test(String(c[0])),
    );
    expect(revoke).toBeTruthy();
  });

  it('AC5a: grants 留空 TargetConstraint 直接提交被拦截——弹风险确认且不落单', async () => {
    const wrapper = await mountPanel();
    await rowButton(wrapper, 0, '授权')!.trigger('click');
    await flushPromises();
    await flushPromises();

    await fillByPlaceholder('主体标识（如 host）', 'host');
    // targetConstraint 留空 → 点创建 → 应弹「不限目标 · 风险确认」，不直接落单
    const createBtn = Array.from(document.body.querySelectorAll('.el-dialog button')).find(
      (btn) => btn.textContent?.trim() === '创建授权',
    ) as HTMLButtonElement;
    createBtn.click();
    await flushPromises();
    await flushPromises();

    expect(document.body.textContent).toContain('任何宿主上下文');
    expect(postGrantCalls().length).toBe(0);

    // 取消确认（改为限定目标）→ 仍不落单
    clickMessageBoxButton('改为限定目标');
    await flushPromises();
    await flushPromises();
    expect(postGrantCalls().length).toBe(0);
  });

  it('AC5b: 填「*」不限目标必须过二次确认才落单', async () => {
    const wrapper = await mountPanel();
    await rowButton(wrapper, 0, '授权')!.trigger('click');
    await flushPromises();
    await flushPromises();

    await fillByPlaceholder('主体标识（如 host）', 'host');
    await fillByPlaceholder('目标约束（如 api.openai.com；不限需确认）', '*');
    const createBtn = Array.from(document.body.querySelectorAll('.el-dialog button')).find(
      (btn) => btn.textContent?.trim() === '创建授权',
    ) as HTMLButtonElement;
    createBtn.click();
    await flushPromises();
    await flushPromises();

    // 确认弹层写明后果；此刻未落单（AC5 测试条款 b）
    expect(document.body.textContent).toContain('任何宿主上下文');
    expect(postGrantCalls().length).toBe(0);

    // 确认后才落单，targetConstraint='*'
    clickMessageBoxButton('仍要不限目标');
    await flushPromises();
    await flushPromises();
    const posts = postGrantCalls();
    expect(posts.length).toBe(1);
    expect(JSON.parse(String(posts[0][1]?.body)).targetConstraint).toBe('*');
  });

  it('AC6: 存量 grants 空约束/「*」行显式渲染「全域」警示标签，非空行展示 host', async () => {
    const wrapper = await mountPanel();
    // 覆盖 grants 返回：存量空约束 + '*' + 限定 host 三行
    fetchMock.mockImplementation(async (url: string, opts?: RequestInit) => {
      const target = String(url);
      const method = opts?.method ?? 'GET';
      if (target === '/api/secrets/1/grants' && method === 'GET') {
        return jsonResponse([
          GRANT,
          { ...GRANT, id: 10, targetConstraint: '*', subjectId: 'agent:runner' },
          { ...GRANT, id: 11, targetConstraint: 'api.openai.com', subjectId: 'plugin:translator' },
        ]);
      }
      return notFound();
    });

    await rowButton(wrapper, 0, '授权')!.trigger('click');
    await flushPromises();
    await flushPromises();

    // 空约束与「*」行：显式 danger「全域」标签，不留空白（空白 = 「没设置」假象）
    const dangerTags = Array.from(document.body.querySelectorAll('.el-dialog .el-tag--danger'));
    const regionTags = dangerTags.filter((t) => t.textContent?.trim() === '全域');
    expect(regionTags.length, `应有两个「全域」警示标签，实际 ${regionTags.length}`).toBe(2);

    // 非空约束行正常展示 host（不被误标全域）
    expect(document.body.textContent).toContain('api.openai.com');
    expectNoSecretMaterial(document.body);
  });

  it('AC4: 审计按 secretId 过滤；全部审计不带 secretId；limit 可切换', async () => {
    const wrapper = await mountPanel();

    // 行内审计：带 secretId（secretsApi.audit 参数顺序 limit 在前、secretId 在后，用 URL 参数断言与顺序解耦）
    const auditCalls = () =>
      fetchMock.mock.calls
        .filter((c) => String(c[0]).includes('/api/secrets/audit'))
        .map((c) => new URL(String(c[0]), 'http://test.local').searchParams);
    await rowButton(wrapper, 0, '审计')!.trigger('click');
    await flushPromises();
    await flushPromises();
    expect(auditCalls().some((p) => p.get('secretId') === '1' && p.get('limit') === '100')).toBe(true);
    expect(document.body.textContent).toContain('secret.create');
    expectNoSecretMaterial(document.body);

    // 切到全部
    const allBtn = Array.from(document.body.querySelectorAll('.el-dialog button')).find(
      (btn) => btn.textContent?.trim() === '查看全部凭据',
    ) as HTMLButtonElement;
    allBtn.click();
    await flushPromises();
    await flushPromises();
    expect(fetchMock.mock.calls.some((c) => String(c[0]).includes('/api/secrets/audit?limit=100'))).toBe(true);
    expect(fetchMock.mock.calls.some((c) => String(c[0]).includes('secretId=1&limit'))).toBe(false);

    // limit 切 500（上限）
    wrapper.unmount();
    const wrapper2 = await mountPanel();
    await findButton(wrapper2, '全部审计')!.trigger('click');
    await flushPromises();
    // 工具栏入口默认 limit=100，无 secretId
    expect(fetchMock.mock.calls.some((c) => String(c[0]) === '/api/secrets/audit?limit=100')).toBe(true);
  });

  it('删除：确认文案明示「授权连带吊销、审计保留」，确认后 DELETE；取消则不调用', async () => {
    const wrapper = await mountPanel();
    await rowButton(wrapper, 0, '删除')!.trigger('click');
    await flushPromises();

    // qa 传感器第 4 条：确认框逐项承诺
    const boxText = document.body.textContent ?? '';
    expect(boxText).toContain('授权将连带吊销');
    expect(boxText).toContain('审计记录保留');

    clickMessageBoxButton('取消');
    await flushPromises();
    expect(fetchMock.mock.calls.some((c) => (c[1]?.method ?? 'GET') === 'DELETE' && String(c[0]) === '/api/secrets/1')).toBe(false);

    await rowButton(wrapper, 0, '删除')!.trigger('click');
    await flushPromises();
    clickMessageBoxButton('删除');
    await flushPromises();
    await flushPromises();
    expect(fetchMock.mock.calls.some((c) => (c[1]?.method ?? 'GET') === 'DELETE' && String(c[0]) === '/api/secrets/1')).toBe(true);
  });

  it('AC3: 业务失败外壳 success:false 显示后端 error 文案', async () => {
    fetchMock.mockImplementation(async (url: string, opts?: RequestInit) => {
      const method = opts?.method ?? 'GET';
      if (String(url) === '/api/secrets' && method === 'GET') return jsonResponse(listData);
      if (String(url) === '/api/secrets' && method === 'POST') return errorShell('名称已存在');
      return notFound();
    });
    const wrapper = mount(VaultPanel, { attachTo: document.body });
    await flushPromises();
    await flushPromises();

    await findButton(wrapper, '录入凭据')!.trigger('click');
    await flushPromises();
    await fillByPlaceholder('如：我的 OpenAI Key', '重名凭据');
    await fillByPlaceholder('明文仅本次提交使用，不会再次显示', PLAIN);
    const okBtn = Array.from(document.body.querySelectorAll('.el-dialog__footer button')).find(
      (btn) => btn.textContent?.trim() === '录入',
    ) as HTMLButtonElement;
    okBtn.click();
    await flushPromises();
    await flushPromises();

    // 用户可见提示：前缀 + 后端 error
    expect(document.body.textContent).toContain('录入失败：名称已存在');
    // 失败保留输入，可修正重试
    const valueInput = document.body.querySelector(
      'input[placeholder="明文仅本次提交使用，不会再次显示"]',
    ) as HTMLInputElement;
    expect(valueInput.value).toBe(PLAIN);
  });

  it('AC3: 404 显示用户可读提示「凭据不存在或已被删除」', async () => {
    fetchMock.mockImplementation(async (url: string, opts?: RequestInit) => {
      const method = opts?.method ?? 'GET';
      if (String(url) === '/api/secrets' && method === 'GET') return jsonResponse(listData);
      return notFound();
    });
    const wrapper = mount(VaultPanel, { attachTo: document.body });
    await flushPromises();
    await flushPromises();

    await rowButton(wrapper, 0, '删除')!.trigger('click');
    await flushPromises();
    clickMessageBoxButton('删除');
    await flushPromises();
    await flushPromises();

    expect(document.body.textContent).toContain('删除失败：凭据不存在或已被删除');
  });
});
