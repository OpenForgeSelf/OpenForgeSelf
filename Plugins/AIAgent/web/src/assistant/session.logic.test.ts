import { describe, expect, it } from 'vitest'
import { PAGE_TOOL_SCOPE, agentFocusFromQuery, agentRouteQuery, applyEvent, applyPendingApprovalCards, emptyThreadState, extractCodeFences, isLongReply, pickDefaultAgentId, pickSurfaceSessionId, primaryKind, replyPreview, splitProse, statusLabel, stripContextNote, toolApprovalCards, toolExpandText, withContextNote } from './session.logic'

describe('agentFocusFromQuery', () => {
  it('主参数 id 打开对话，planId 打开计划 Run', () => {
    expect(agentFocusFromQuery({ id: 'sess-1', planId: '8' })).toEqual({ sessionId: 'sess-1', planId: '8', agent: '' })
  })

  it('旧名 session 和 runId 仍能打开', () => {
    expect(agentFocusFromQuery({ session: 'sess-1', runId: '8' })).toEqual({ sessionId: 'sess-1', planId: '8', agent: '' })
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
    expect(statusLabel('planning')).toBe('正在规划')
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

  it('opens the plan panel while the model is planning, before any plan exists', () => {
    let s = emptyThreadState('idle')
    s = applyEvent(s, {
      type: 'session.status',
      sessionId: 's1',
      seq: 1,
      ts: '',
      payload: { status: 'planning' },
    })
    expect(s.status).toBe('planning')
    expect(s.autoOpenPanel).toBe('plan')
    expect(s.plan).toBeNull()
    expect(primaryKind({ status: s.status, hasPlan: !!s.plan, approvalPending: false })).toBe('new')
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

  it('maps name and objective onto the card fields title and detail', () => {
    let s = emptyThreadState('planning')
    s = applyEvent(s, {
      type: 'plan.proposed',
      sessionId: 's1',
      seq: 2,
      ts: '',
      payload: {
        goal: '修复按钮',
        steps: [{ id: 's1', name: '侦察定位', objective: '定位按钮', status: 'pending' }],
      },
    })
    expect(s.plan?.steps?.[0]).toEqual({
      id: 's1',
      title: '侦察定位',
      detail: '定位按钮',
      status: 'pending',
    })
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

describe('resolveActiveStuckState', () => {
  it('clears stuck head and marks open stuck cards on session.status running', () => {
    let s = emptyThreadState('stuck')
    s = applyEvent(s, {
      type: 'run.stuck',
      sessionId: 's1',
      runId: 'r1',
      seq: 1,
      ts: '',
      payload: { reason: '等待审批', allowedActions: ['continue', 'skip'] },
    })
    expect(s.stuck?.reason).toBe('等待审批')
    s = applyEvent(s, {
      type: 'session.status',
      sessionId: 's1',
      runId: 'r1',
      seq: 2,
      ts: '',
      payload: { status: 'running', action: 'continue' },
    })
    expect(s.status).toBe('running')
    expect(s.stuck).toBeNull()
    const card = s.items.find((it) => it.kind === 'stuck')
    expect(card?.kind === 'stuck' && card.stuck.resolved).toBe(true)
    expect(card?.kind === 'stuck' && card.stuck.outcome).toBe('continued')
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

describe('pickSurfaceSessionId（嵌入面恢复对话）', () => {
  const rows = [
    { id: 's-new', updatedAt: '2026-01-02' },
    { id: 's-old', updatedAt: '2026-01-01' },
  ]

  it('记住的 id 仍在列表中时优先恢复', () => {
    expect(pickSurfaceSessionId(rows, 's-old')).toBe('s-old')
  })

  it('记住的 id 失效时取列表首条', () => {
    expect(pickSurfaceSessionId(rows, 'gone')).toBe('s-new')
  })

  it('列表空时不开会话', () => {
    expect(pickSurfaceSessionId([], 's-old')).toBeNull()
  })
})

describe('pickDefaultAgentId（嵌入方默认角色）', () => {
  const agents = [{ id: 'a1', name: '协调者' }, { id: 'a2', name: '通用助手' }]

  it('指定名称命中即取该角色', () => {
    expect(pickDefaultAgentId(agents, '通用助手')).toBe('a2')
  })

  it('名单没有该名称或未指定时退回首项，空名单给空串', () => {
    expect(pickDefaultAgentId(agents, '不存在的角色')).toBe('a1')
    expect(pickDefaultAgentId(agents)).toBe('a1')
    expect(pickDefaultAgentId([], '通用助手')).toBe('')
  })

  it('传入 id 也能命中对应角色（/agents「对话」用 agent=id 跳转）', () => {
    expect(pickDefaultAgentId(agents, 'a2')).toBe('a2')
  })
})

describe('withContextNote（宿主上下文随消息下发）', () => {
  it('有说明时追加宿主上下文段，用户原文照旧', () => {
    expect(withContextNote('  看一下当前目录  ', '会话 id=st-1')).toBe(
      '看一下当前目录\n\n[宿主上下文] 会话 id=st-1',
    )
  })

  it('无说明（整页智能体）只返回 trim 后的正文', () => {
    expect(withContextNote('  你好  ', undefined)).toBe('你好')
    expect(withContextNote('你好', '   ')).toBe('你好')
  })
})

describe('stripContextNote（历史回显摘掉宿主上下文附注）', () => {
  it('withContextNote 写进去的附注，重新打开会话时读回原文', () => {
    const sent = withContextNote('帮我确认一下当前终端环境', '当前终端会话 id=s-1')
    expect(sent).toContain('[宿主上下文]')
    expect(stripContextNote(sent)).toBe('帮我确认一下当前终端环境')
  })

  it('没有附注的正文原样返回', () => {
    expect(stripContextNote('普通消息')).toBe('普通消息')
    expect(stripContextNote('')).toBe('')
  })
})


describe('PAGE_TOOL_SCOPE 默认白名单', () => {
  it('默认包含文件三件套和万能工具三件，不含 run_terminal_command', () => {
    const allow = PAGE_TOOL_SCOPE.allow ?? []
    const allowTools = PAGE_TOOL_SCOPE.allowTools ?? []
    for (const name of ['list_files', 'read_file', 'write_file', 'universal_tool', 'list_tools', 'search_tools']) {
      expect(allow).toContain(name)
      expect(allowTools).toContain(name)
    }
    expect(allow).not.toContain('run_terminal_command')
    expect(allowTools).not.toContain('run_terminal_command')
  })
})

describe('agentFocusFromQuery（/agents 跳到对应 Agent）', () => {
  it('读取 agent 或 agentId，并保留会话/计划深链', () => {
    expect(agentFocusFromQuery({ agent: 'agent.writer', id: 's1' })).toEqual({
      sessionId: 's1',
      planId: '',
      agent: 'agent.writer',
    })
    expect(agentFocusFromQuery({ agentId: '通用助手' }).agent).toBe('通用助手')
    expect(agentFocusFromQuery({}).agent).toBe('')
  })
})

describe('applyPendingApprovalCards（审批内联：打开会话即可见可批）', () => {
  it('pending 卡并入线程并把状态翻 awaiting_approval', () => {
    const next = applyPendingApprovalCards(emptyThreadState(), [
      { id: '9', summary: 'delete_file · 删除 tmp.txt', risk: 'high' },
    ])
    expect(next.items).toHaveLength(1)
    expect(next.items[0]).toMatchObject({ kind: 'approval', id: '9' })
    expect(next.status).toBe('awaiting_approval')
    expect(next.approval?.id).toBe('9')
  })

  it('同 id 卡不重复插（SSE replay 与 pending 接口双源去重）', () => {
    const card = { id: '9', summary: 'write_file' }
    const once = applyPendingApprovalCards(emptyThreadState(), [card])
    const twice = applyPendingApprovalCards(once, [{ ...card, summary: '重复卡' }])
    expect(twice.items).toHaveLength(1)
  })

  it('空列表原样返回、不动状态', () => {
    const state = { ...emptyThreadState(), status: 'completed' as const }
    expect(applyPendingApprovalCards(state, [])).toBe(state)
  })
})

describe('applyEvent thinking（思考折叠：事件契约预留）', () => {
  it('thinking.delta 新开思考条并聚合增量，thinking.completed 收束带耗时', () => {
    let s = emptyThreadState()
    s = applyEvent(s, { type: 'thinking.delta', sessionId: 's1', seq: 1, ts: '', payload: { text: '先看目录' } })
    s = applyEvent(s, { type: 'thinking.delta', sessionId: 's1', seq: 2, ts: '', payload: { text: '结构' } })
    s = applyEvent(s, { type: 'thinking.completed', sessionId: 's1', seq: 3, ts: '', payload: { durationMs: 1500 } })
    expect(s.items).toHaveLength(1)
    const item = s.items[0]
    expect(item.kind).toBe('thinking')
    if (item.kind === 'thinking') {
      expect(item.thinking.text).toBe('先看目录结构')
      expect(item.thinking.done).toBe(true)
      expect(item.thinking.durationMs).toBe(1500)
    }
  })

  it('思考不打断后续正文：下一段 message.delta 另起 assistant 条', () => {
    let s = emptyThreadState()
    s = applyEvent(s, { type: 'thinking.delta', sessionId: 's1', seq: 1, ts: '', payload: { text: '想想' } })
    s = applyEvent(s, { type: 'thinking.completed', sessionId: 's1', seq: 2, ts: '', payload: {} })
    s = applyEvent(s, { type: 'message.delta', sessionId: 's1', seq: 3, ts: '', payload: { text: '正文开始' } })
    expect(s.items.map((it) => it.kind)).toEqual(['thinking', 'assistant'])
  })
})

describe('isLongReply / replyPreview（长回复折叠）', () => {
  it('超过 24 行或 1200 字符判长文', () => {
    expect(isLongReply(Array.from({ length: 25 }, () => '行').join('\n'))).toBe(true)
    expect(isLongReply('短'.repeat(1201))).toBe(true)
    expect(isLongReply('短文本')).toBe(false)
  })

  it('replyPreview 折叠态只给前 24 行', () => {
    const text = Array.from({ length: 30 }, (_, i) => `第${i + 1}行`).join('\n')
    const preview = replyPreview(text)
    expect(preview.split('\n')).toHaveLength(24)
    expect(preview).toContain('第24行')
    expect(preview).not.toContain('第25行')
  })
})
