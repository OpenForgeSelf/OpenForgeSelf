import { describe, expect, it } from 'vitest'
import {
  activeStuckFromThread,
  agentApprovalToAskItem,
  mergeAskItems,
} from './composerAsk'

describe('composerAsk', () => {
  it('maps pending approval to ask item', () => {
    const item = agentApprovalToAskItem({
      id: 'a1',
      summary: 'rm -rf /tmp · 清理目录',
      action: 'run_terminal_command',
      risk: 'high',
    })
    expect(item.kind).toBe('approval')
    expect(item.title).toBe('run_terminal_command')
    expect(item.risk).toBe('high')
  })

  it('merge prefers primary args on id clash', () => {
    const merged = mergeAskItems(
      [{ id: '1', kind: 'approval', title: 'a', argsText: 'full' }],
      [{ id: '1', kind: 'approval', title: 'b' }],
    )
    expect(merged).toHaveLength(1)
    expect(merged[0].title).toBe('a')
    expect(merged[0].argsText).toBe('full')
  })

  it('active stuck from thread head', () => {
    const stuck = activeStuckFromThread(
      { runId: 'r', reason: 'wait', allowedActions: ['continue'] },
      [],
    )
    expect(stuck?.reason).toBe('wait')
  })
})