import { describe, expect, it } from 'vitest'
import { agentFocusFromQuery, agentRouteQuery, applyEvent, emptyThreadState, extractCodeFences, primaryKind, splitProse, statusLabel, toolApprovalCards, toolExpandText } from './session.logic'

describe('agentFocusFromQuery', () => {
  it('主参数 id 打开对话，planId 打开计划 Run', () => {
    expect(agentFocusFromQuery({ id: 'sess-1', planId: '8' })).toEqual({ sessionId: 'sess-1', planId: '8' })
  })

  it('旧名 session 和 runId 仍能打开', () => {
    expect(agentFocusFromQuery({ session: 'sess-1', runId: '8' })).toEqual({ sessionId: 'sess-1', planId: '8' })
  })
})

describe('agentRouteQuery（AC6 路由写回）', () => {
  it('写回保留全部既有 query 并覆盖 id', () => {
    expect(agentRouteQuery({ layout: 'page', planId: '8', id: 'old' }, 'sess-2')).toEqual({
      layout: 'page',
      planId: '8',
      id: 'sess-2',
    })
  })

  it('无 id 时新增 id', () => {
    expect(agentRouteQuery({ layout: 'panel' }, 'sess-9')).toEqual({ layout: 'panel', id: 'sess-9' })
  })

  it('会话清空时移除 id、其余原样', () => {
    expect(agentRouteQuery({ layout: 'page', id: 'sess-1', runId: '3' }, null)).toEqual({
      layout: 'page',
      runId: '3',
    })
  })

  it('空 query 传 null 得空对象', () => {
    expect(agentRouteQuery({}, null)).toEqual({})
  })
})

describe('primaryKind', () => {
  it('yields the header button when a plan awaits confirm', () => {
    expect(primaryKind({ status: 'awaiting_plan', hasPlan: true, approvalPending: false })).toBe('confirm-plan')
  })
  it('lets approval take the gold button', () => {
    expect(primaryKind({ status: 'awaiting_approval', hasPlan: true, approvalPending: true })).toBe('approve')
  })
  it('yields the header button when a run failed and can retry', () => {
    expect(primaryKind({ status: 'failed', hasPlan: false, approvalPending: false })).toBe('retry')
  })
  it('defaults to new session', () => {
    expect(primaryKind({ status: 'idle', hasPlan: false, approvalPending: false })).toBe('new')
  })
})

describe('toolApprovalCards', () => {
  it('只留下这条会话里还没决定的工具', () => {
    const cards = toolApprovalCards([
      { id: 3, sessionId: 'evidence-session', toolName: 'delete_file', description: '删除 evidence-delete.txt', riskLevel: 'high', status: 'Pending' },
      { id: 4, sessionId: 'other', toolName: 'write_file', description: '别的会话', status: 'pending' },
      { id: 5, sessionId: 'evidence-session', toolName: 'write_file', description: '已经决定', status: 'approved' },
    ], 'evidence-session')
    expect(cards).toEqual([
      { id: '3', summary: 'delete_file · 删除 evidence-delete.txt', risk: 'high', action: 'delete_file' },
    ])
  })
})

describe('statusLabel', () => {
  it('uses product wording', () => {
    expect(statusLabel('awaiting_plan')).toBe('计划待确认')
    expect(statusLabel('stuck')).toBe('已卡住')
  })
})

describe('applyEvent', () => {
  it('appends streaming text and completes it', () => {
    let s = emptyThreadState()
    s = applyEvent(s, {
      type: 'message.delta',
      sessionId: 's1',
      seq: 1,
      ts: '',
      payload: { messageId: 'm1', text: '你' },
    })
    s = applyEvent(s, {
      type: 'message.delta',
      sessionId: 's1',
      seq: 2,
      ts: '',
      payload: { messageId: 'm1', text: '好' },
    })
    s = applyEvent(s, {
      type: 'message.completed',
      sessionId: 's1',
      seq: 3,
      ts: '',
      payload: { messageId: 'm1', text: '你好' },
    })
    expect(s.items).toEqual([{ kind: 'assistant', id: 'm1', text: '你好', streaming: false }])
  })

  it('keeps text, tool, text in event order even when messageId stays the same', () => {
    let s = emptyThreadState()
    s = applyEvent(s, {
      type: 'message.delta',
      sessionId: 's1',
      seq: 1,
      ts: '',
      payload: { messageId: 'asst-run', text: '先看目录' },
    })
    s = applyEvent(s, {
      type: 'tool.completed',
      sessionId: 's1',
      seq: 2,
      ts: '',
      payload: { toolCallId: 't1', name: 'list_files', summary: '已完成', result: { root: '/tmp' } },
    })
    s = applyEvent(s, {
      type: 'message.delta',
      sessionId: 's1',
      seq: 3,
      ts: '',
      payload: { messageId: 'asst-run', text: '目录是空的' },
    })
    s = applyEvent(s, {
      type: 'tool.started',
      sessionId: 's1',
      seq: 4,
      ts: '',
      payload: { toolCallId: 't1', name: 'list_files', summary: '进行中' },
    })
    s = applyEvent(s, {
      type: 'message.completed',
      sessionId: 's1',
      seq: 5,
      ts: '',
      payload: { messageId: 'asst-run', text: '先看目录目录是空的' },
    })
    expect(s.items.map((it) => it.kind)).toEqual(['assistant', 'tool', 'assistant'])
    expect(s.items[0]).toMatchObject({ kind: 'assistant', text: '先看目录', streaming: false })
    expect(s.items[1]).toMatchObject({ kind: 'tool', id: 't1', tool: { status: 'running', summary: '进行中' } })
    expect(s.items[2]).toMatchObject({ kind: 'assistant', text: '目录是空的', streaming: false })
  })

  it('shows a completed message when no delta arrived', () => {
    let s = emptyThreadState()
    s = applyEvent(s, {
      type: 'message.completed',
      sessionId: 's1',
      seq: 1,
      ts: '',
      payload: { messageId: 'm9', text: '只有完成事件' },
    })
    expect(s.items).toEqual([{ kind: 'assistant', id: 'm9', text: '只有完成事件', streaming: false }])
  })

  it('does not append the rollup text after a tool', () => {
    let s = emptyThreadState()
    s = applyEvent(s, {
      type: 'message.delta',
      sessionId: 's1',
      seq: 1,
      ts: '',
      payload: { messageId: 'asst-run', text: '先看' },
    })
    s = applyEvent(s, {
      type: 'tool.completed',
      sessionId: 's1',
      seq: 2,
      ts: '',
      payload: { toolCallId: 't1', name: 'list_files', summary: '已完成' },
    })
    s = applyEvent(s, {
      type: 'message.completed',
      sessionId: 's1',
      seq: 3,
      ts: '',
      payload: { messageId: 'asst-run', text: '先看以及后面全部正文' },
    })
    expect(s.items.map((it) => (it.kind === 'assistant' ? it.text : it.kind))).toEqual(['先看', 'tool'])
  })

  it('starts a new segment after a closed assistant row', () => {
    let s = emptyThreadState()
    s = {
      ...s,
      items: [{ kind: 'assistant', id: 'old', text: '整段旧正文', streaming: false }],
    }
    s = applyEvent(s, {
      type: 'message.delta',
      sessionId: 's1',
      seq: 1,
      ts: '',
      payload: { messageId: 'old', text: '新的一句' },
    })
    expect(s.items.map((it) => (it.kind === 'assistant' ? it.text : it.kind))).toEqual(['整段旧正文', '新的一句'])
  })

  it('opens the plan panel when a plan is proposed', () => {
    let s = emptyThreadState('running')
    s = applyEvent(s, {
      type: 'plan.proposed',
      sessionId: 's1',
      seq: 1,
      ts: '',
      payload: { goal: '部署', steps: [{ title: '检查' }] },
    })
    expect(s.status).toBe('awaiting_plan')
    expect(s.autoOpenPanel).toBe('plan')
    expect(s.plan?.goal).toBe('部署')
  })

  it('passes through plan note (planning-fallback marker)', () => {
    let s = emptyThreadState('running')
    s = applyEvent(s, {
      type: 'plan.proposed',
      sessionId: 's1',
      seq: 1,
      ts: '',
      payload: { goal: '部署', note: '规划失败，已用回退计划', steps: [{ title: '检查' }] },
    })
    expect(s.plan?.note).toBe('规划失败，已用回退计划')
  })
})

describe('splitProse', () => {
  it('keeps plain text', () => {
    expect(splitProse('你好')).toEqual([{ type: 'text', text: '你好' }])
  })
  it('splits a fenced block', () => {
    const parts = splitProse('见下面：\n```bash\nls -la\n```\n完成')
    expect(extractCodeFences('见下面：\n```bash\nls -la\n```\n完成')).toEqual([{ language: 'bash', content: 'ls -la' }])
    expect(parts).toEqual([
      { type: 'text', text: '见下面：\n' },
      { type: 'code', language: 'bash', content: 'ls -la' },
      { type: 'text', text: '\n完成' },
    ])
  })
})

describe('applyEvent cancel', () => {
  it('marks stuck cards cancelled and clears stuck state', () => {
    let s = emptyThreadState('stuck')
    s = applyEvent(s, {
      type: 'run.stuck',
      sessionId: 's1',
      runId: 'r1',
      seq: 1,
      ts: '',
      payload: { reason: '步骤回合未调用 complete_step', allowedActions: ['skip', 'cancel'] },
    })
    expect(s.status).toBe('stuck')
    s = applyEvent(s, {
      type: 'run.cancelled',
      sessionId: 's1',
      runId: 'r1',
      seq: 2,
      ts: '',
      payload: {},
    })
    expect(s.status).toBe('cancelled')
    expect(s.stuck).toBeNull()
    const card = s.items.find((it) => it.kind === 'stuck')
    expect(card?.kind === 'stuck' && card.stuck.outcome).toBe('cancelled')
    expect(card?.kind === 'stuck' && card.stuck.resolved).toBe(true)
    const stuckCount = s.items.filter((it) => it.kind === 'stuck').length
    s = applyEvent(s, {
      type: 'run.stuck',
      sessionId: 's1',
      runId: 'r1',
      seq: 3,
      ts: '',
      payload: { reason: '迟到的卡住' },
    })
    expect(s.status).toBe('cancelled')
    expect(s.items.filter((it) => it.kind === 'stuck').length).toBe(stuckCount)
  })
})

describe('toolExpandText', () => {
  it('falls back to summary when detail is missing', () => {
    expect(toolExpandText({ summary: 'list_files · 已完成' })).toBe('list_files · 已完成')
  })
  it('prefers detail', () => {
    expect(toolExpandText({ detail: '{ "ok": true }', summary: '已完成' })).toBe('{ "ok": true }')
  })
})

describe('applyEvent tool.completed', () => {
  it('stringifies object result into detail so the row can expand', () => {
    let s = emptyThreadState()
    s = applyEvent(s, {
      type: 'tool.completed',
      sessionId: 's1',
      runId: 'r1',
      seq: 1,
      ts: '',
      payload: { toolCallId: 't1', name: 'list_files', summary: '已完成', result: { success: true, root: '/tmp' } },
    })
    const item = s.items.find((it) => it.kind === 'tool')
    expect(item?.kind === 'tool' && item.tool.detail?.includes('/tmp')).toBe(true)
    expect(item?.kind === 'tool' && toolExpandText(item.tool).includes('/tmp')).toBe(true)
  })
  it('can still expand from summary alone', () => {
    let s = emptyThreadState()
    s = applyEvent(s, {
      type: 'tool.completed',
      sessionId: 's1',
      runId: 'r1',
      seq: 1,
      ts: '',
      payload: { toolCallId: 't2', name: 'list_files', summary: '列出 /tmp' },
    })
    const item = s.items.find((it) => it.kind === 'tool')
    expect(item?.kind === 'tool' && !item.tool.detail).toBe(true)
    expect(item?.kind === 'tool' && toolExpandText(item.tool)).toBe('列出 /tmp')
  })
})
