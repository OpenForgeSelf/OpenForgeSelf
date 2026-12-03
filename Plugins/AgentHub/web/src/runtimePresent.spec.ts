import { describe, expect, it } from 'vitest'
import {
  advanceTaskStatus,
  installBadge,
  isFinalTaskStatus,
  isInstalledRuntime,
  parseInstallOutcome,
  parseInstallPreview,
  parseModelMenu,
  readablePayload,
  readableTaskReply,
  resumeAfterSeq,
  resumeAfterSequence,
  taskEventPayload,
  taskTitle,
  hasReadablePayload,
} from './runtimePresent'

describe('parseModelMenu', () => {
  it('读出 id、显示名和默认项', () => {
    const menu = parseModelMenu(JSON.stringify({
      runtimeId: 'grok',
      result: {
        kind: 'ok',
        models: [
          { id: 'grok-4', displayName: 'Grok 4', default: true },
          { id: 'grok-3', displayName: 'Grok 3', disabled: { reason: 'off' } },
        ],
      },
    }))
    expect(menu.status).toBe('ok')
    expect(menu.models[0]).toMatchObject({ id: 'grok-4', isDefault: true, label: 'Grok 4（默认）' })
    expect(menu.models[1]?.disabled).toBe(true)
  })

  it('模型读取失败时只显示短状态，完整错误保留为详情', () => {
    const detail = 'Qwen exited before answering a control request: Usage: qwen [options] [command]\nUnknown arguments: input-format（HTTP 400）'
    const menu = parseModelMenu(JSON.stringify({ result: { kind: 'unsupported', reason: detail } }))
    expect(menu.message).toBe('当前 Agent 版本不支持读取模型列表。')
    expect(menu.detail).toBe(detail)
    expect(menu.message).not.toContain('Unknown arguments')
  })

  it('未登录与无法解析分开说', () => {
    expect(parseModelMenu(JSON.stringify({
      result: { kind: 'unauthenticated', detail: '请先登录' },
    })).message).toBe('请先登录')
    expect(parseModelMenu('not-json').status).toBe('invalid')
  })
})

describe('parseInstallPreview', () => {
  it('把安装说明与命令分开', () => {
    const preview = parseInstallPreview(JSON.stringify({
      plan: {
        kind: 'plan',
        steps: [{ command: ['pwsh', '-c', 'irm https://example/install.ps1 | iex'], display: '在 PowerShell 中运行厂商安装命令' }],
        source: 'https://example/docs',
      },
    }))
    expect(preview.canRun).toBe(true)
    expect(preview.steps).toEqual([{ instruction: '在 PowerShell 中运行厂商安装命令', command: 'pwsh -c irm https://example/install.ps1 | iex' }])
    expect(preview.headline).toContain('已随插件内置')
  })

  it('平台不支持时从厂商说明中拆出命令，并改用中文短说明', () => {
    const preview = parseInstallPreview(JSON.stringify({
      plan: {
        kind: 'unsupported',
        reason: 'platform',
        detail: 'oar runs this installer on macOS and Linux only. On Windows, Google documents, in PowerShell: irm https://antigravity.google/cli/install.ps1 | iex',
      },
    }))
    expect(preview.headline).toBe('当前系统不能由插件自动安装，请按厂商说明自行安装。')
    expect(preview.steps).toEqual([{
      instruction: '可在 PowerShell 中手动运行下面的命令。',
      command: 'irm https://antigravity.google/cli/install.ps1 | iex',
    }])
    expect(preview.detail).not.toContain('irm https://')
  })

  it('不能自动安装时不给执行，并保留厂商说明', () => {
    const preview = parseInstallPreview(JSON.stringify({
      plan: {
        kind: 'unsupported',
        reason: 'platform',
        detail: 'Windows 请自行运行厂商的安装命令。',
        steps: [{ display: 'irm https://example | iex' }],
      },
    }))
    expect(preview.canRun).toBe(false)
    expect(preview.headline).toBe('当前系统不能由插件自动安装，请按厂商说明自行安装。')
    expect(preview.detail).toBe('Windows 请自行运行厂商的安装命令。')
    expect(preview.steps).toEqual([{ instruction: '当前系统不能由插件自动安装，请按厂商说明自行安装。', command: 'irm https://example | iex' }])
  })
})

describe('可读投影', () => {
  it('安装状态使用一致的中文短文案', () => {
    expect(installBadge({ installationKind: 'not_found' }).label).toBe('未安装')
    expect(installBadge({ installationKind: 'unsupported' }).label).toBe('当前版本不支持')
    expect(installBadge({ installationVia: 'bundled' }).label).toBe('随插件内置')
    expect(installBadge({ available: true, installationVia: 'executable' }).label).toBe('已安装')
  })

  it('内置运行时可展示但不得计入已安装与委派', () => {
    const bundled = { available: true, installationVia: 'bundled' }
    expect(installBadge(bundled).label).toBe('随插件内置')
    expect(isInstalledRuntime(bundled)).toBe(false)
    expect(isInstalledRuntime({ available: false, installationVia: 'bundled' })).toBe(false)
    expect(isInstalledRuntime({ available: true, installationVia: 'executable' })).toBe(true)
  })

  it('session.open 记录显示运行时和模型，空协议记录不占正文', () => {
    expect(readablePayload('{"runtimeId":"grok","model":"grok-4"}', 'session.open'))
      .toBe('已打开运行时 grok，模型 grok-4')
    expect(readablePayload('{"kind":"input_queued"}', 'session.event')).toBe('')
  })

  it('历史任务事件从 payloadJson 读取', () => {
    const event = { payloadJson: JSON.stringify({ text: 'agenthub-history-marker' }) }
    expect(taskEventPayload(event)).toBe(event.payloadJson)
    expect(readablePayload(taskEventPayload(event), 'Text')).toBe('agenthub-history-marker')
  })

  it('实时 SSE 事件从 payload 读取', () => {
    const event = { payload: JSON.stringify({ text: 'agenthub-live-marker' }) }
    expect(taskEventPayload(event)).toBe(event.payload)
    expect(readablePayload(taskEventPayload(event), 'Text')).toBe('agenthub-live-marker')
  })

  it('解析旧后端包在 text 字符串里的 OAR 事件，并隐藏思考和协议噪声', () => {
    const legacy = (event: Record<string, unknown>) => JSON.stringify({
      text: JSON.stringify({ sessionKey: 's', event }),
    })
    expect(readablePayload(legacy({ kind: 'text', content: { kind: 'text', text: 'agenthub-event-marker' } }), 'Text'))
      .toBe('agenthub-event-marker')
    expect(readablePayload(legacy({ kind: 'reasoning', content: { kind: 'text', text: '内心思考不应作为回复' } }), 'Text')).toBe('')
    expect(readablePayload(legacy({ kind: 'turn_started', input: 'hello' }), 'Text')).toBe('')
  })

  it('从 JSON 事件中取文本，不把协议包装当回复', () => {
    expect(readablePayload('{"event":{"kind":"text","text":"你好"}}', 'Text')).toBe('你好')
    expect(readablePayload('{"kind":"tool.call","tool":"write_file"}', 'ToolCall')).toContain('write_file')
    expect(readablePayload('{"kind":"unknown","raw":{"x":1}}', 'Meta')).not.toContain('"raw"')
    expect(readablePayload('{"text":"正常回复"}')).toBe('正常回复')
  })

  it('工具结果数组中的文本不能被隐藏', () => {
    expect(readablePayload(JSON.stringify({
      event: { kind: 'tool_call_ended', content: [{ type: 'text', text: '构建通过 12 项' }] },
    }), 'ToolResult')).toBe('构建通过 12 项')
    expect(readablePayload(JSON.stringify({
      event: { kind: 'tool_output', output: ['第一行', { outputDelta: '第二行' }] },
    }), 'ToolResult')).toBe('第一行\n第二行')
  })

  it('兼容旧后端逐行拼接的事件结果并提取失败原因', () => {
    const result = [
      { sessionKey: 's', event: { kind: 'turn_started', input: 'hello' } },
      { sessionKey: 's', event: { kind: 'input_queued' } },
      { sessionKey: 's', event: { kind: 'turn_ended', outcome: { kind: 'failed', reason: 'Internal error', failure: 'billing', status: 402 } } },
    ].map((row) => JSON.stringify(row)).join('\r\n')
    expect(readablePayload(result)).toBe('Agent 执行失败：计费或额度出现问题（HTTP 402）。')
  })

  it('旧结果被截断时保留完整事件中的回复，并忽略思考过程', () => {
    const rows = [
      { event: { kind: 'turn_started', input: 'hello' } },
      { event: { kind: 'reasoning', content: { kind: 'text', text: '内心思考不应作为回复' } } },
      { event: { kind: 'text', content: { kind: 'text', text: 'agenthub-readable-marker' } } },
      { event: { kind: 'text', content: { kind: 'text', text: '后续回复' } } },
    ].map((row) => JSON.stringify(row)).join('\r\n')
    const truncated = `${rows}\r\n{"sessionKey":"s","event":{"kind":"text","text":"切断`
    expect(readablePayload(truncated)).toBe('agenthub-readable-marker\n后续回复')
    expect(readablePayload(truncated)).not.toContain('内心思考')
  })

  it('识别没有可读正文的协议事件，避免时间线铺出无内容占位', () => {
    expect(hasReadablePayload('{"event":{"kind":"input_queued"}}', 'Text')).toBe(false)
    expect(hasReadablePayload('{"event":{"kind":"turn_ended","outcome":{"kind":"failed","failure":"billing","status":402}}}', 'Meta')).toBe(true)
  })

  it('把 OAR 回合失败投影成可读原因', () => {
    const payload = JSON.stringify({
      event: { kind: 'turn_ended', outcome: { kind: 'failed', reason: 'billing', failure: 'billing', status: 402 } },
    })
    expect(readablePayload(payload, 'Meta')).toBe('Agent 执行失败：计费或额度出现问题（HTTP 402）。')
  })

  it('合法 JSON 截断包装不把破碎事件前缀当回复', () => {
    const payload = JSON.stringify({ text: '{"event":{"kind":"text","content":"被截断', truncated: true, originalLength: 9000 })
    expect(readablePayload(payload)).toBe('这条回复已超长截断，仅保留了开头，完整原文未保存。')
    expect(readablePayload(payload)).not.toContain('被截断')
  })

  it('兼容纯文本和损坏 JSON', () => {
    expect(readablePayload('普通回复')).toBe('普通回复')
    expect(readablePayload('{"text":"断开的')).toBe('这条记录的原文已损坏，无法完整读取。')
  })

  it('结果截断到只剩思考时，从输出事件恢复可读回复', () => {
    const truncatedResult = [
      { event: { kind: 'reasoning', content: { kind: 'text', text: '内心思考不应作为回复' } } },
    ].map((row) => JSON.stringify(row)).join('\r\n')
    const events = [
      { type: 'Text', payloadJson: JSON.stringify({ text: JSON.stringify({ event: { kind: 'reasoning', content: '隐藏思考' } }) }) },
      { type: 'Text', payloadJson: JSON.stringify({ text: JSON.stringify({ event: { kind: 'text_delta', content: { kind: 'text', text: 'agenthub-' } } }) }) },
      { type: 'Text', payload: JSON.stringify({ text: JSON.stringify({ event: { kind: 'text_delta', content: { kind: 'text', text: 'event-marker' } } }) }) },
      { type: 'ToolCall', payloadJson: JSON.stringify({ tool: 'write_file' }) },
    ]
    expect(readableTaskReply(truncatedResult, events)).toBe('agenthub-event-marker')
  })

  it('旧后端纯 text 分片按流式增量连续拼接', () => {
    expect(readableTaskReply('', [
      { type: 'Text', payloadJson: JSON.stringify({ text: 'agent-hub-browser-final' }) },
      { type: 'Text', payloadJson: JSON.stringify({ text: '-codebuddy' }) },
    ])).toBe('agent-hub-browser-final-codebuddy')
  })

  it('结果与输出事件都没有正文时不伪造回复', () => {
    expect(readableTaskReply('', [
      { type: 'Text', payloadJson: JSON.stringify({ event: { kind: 'turn_started', input: '提示词不是回复' } }) },
    ])).toBe('')
  })

  it('任务标题使用提示词摘要并隐藏乱码', () => {
    expect(taskTitle('请检查项目里的登录流程并说明原因')).toBe('请检查项目里的登录流程并说明原因')
    expect(taskTitle('????????:?')).toBe('无法显示的任务内容')
    expect(taskTitle('x'.repeat(100))).toHaveLength(53)
  })
})

describe('parseInstallOutcome', () => {
  it('installed 与 failed 文案不同', () => {
    expect(parseInstallOutcome(JSON.stringify({
      result: { kind: 'installed', installation: { kind: 'available' }, output: '' },
    })).level).toBe('ok')
    expect(parseInstallOutcome(JSON.stringify({
      result: { kind: 'failed', exitCode: 1, output: 'nope' },
    })).text).toContain('退出码 1')
  })
})

describe('任务状态推进', () => {
  it('排队中收到事件后推进为执行中', () => {
    expect(advanceTaskStatus('Queued')).toBe('Running')
  })

  it('已经离开排队、未知或缺失状态不覆盖', () => {
    expect(advanceTaskStatus('Running')).toBeNull()
    expect(advanceTaskStatus('Succeeded')).toBeNull()
    expect(advanceTaskStatus(undefined)).toBeNull()
    expect(advanceTaskStatus('')).toBeNull()
  })

  it('终态判定覆盖全部后端终态', () => {
    for (const status of ['Succeeded', 'Failed', 'Cancelled', 'Timeout', 'Interrupted'])
      expect(isFinalTaskStatus(status)).toBe(true)
    for (const status of ['Queued', 'Running', 'AwaitingPermission', undefined, ''])
      expect(isFinalTaskStatus(status)).toBe(false)
  })
})

describe('续读游标', () => {
  it('任务事件水位取最后一条序号本身（后端游标为不含，+1 会漏事件）', () => {
    expect(resumeAfterSeq([{ seq: 1 }, { seq: 2 }, { seq: 7 }])).toBe(7)
    expect(resumeAfterSeq([])).toBe(0)
  })

  it('会话记录水位取最后一条 AgentHubSequence 本身', () => {
    expect(resumeAfterSequence([{ agentHubSequence: 41 }, { agentHubSequence: 2696 }])).toBe(2696)
    expect(resumeAfterSequence([{}])).toBe(0)
    expect(resumeAfterSequence([])).toBe(0)
  })
})
