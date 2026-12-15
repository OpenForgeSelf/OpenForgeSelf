/**
 * 助手页输入框上方「待你动作」：把线程里的审批 / 卡住态映射成 AskItem 或独立卡住模型。
 * 与 AiAgentView + AskPanel 同视觉区，避免用户去运行实况页处理。
 */
import type { AskItem } from '../composerContext'
import { mapRisk } from '../approvalAsk'
import type { AgentApproval, AgentStuck, AgentThreadItem } from './types'

export function agentApprovalToAskItem(approval: AgentApproval): AskItem {
  const risk = mapRisk(approval.risk)
  const tool = (approval.action ?? '').trim()
  const summary = approval.summary.trim()
  return {
    id: approval.id,
    kind: 'approval',
    title: tool || summary.split(' · ')[0]?.trim() || '工具调用',
    detail: summary && summary !== tool ? summary : undefined,
    risk: risk.risk,
    riskLabel: risk.riskLabel,
  }
}

/** 线程里未解决的审批卡 → AskItem（与轮询列表按 id 合并）。 */
export function askItemsFromThreadItems(items: AgentThreadItem[]): AskItem[] {
  const out: AskItem[] = []
  for (const it of items) {
    if (it.kind !== 'approval' || it.approval.resolved) continue
    out.push(agentApprovalToAskItem(it.approval))
  }
  return out
}

export function mergeAskItems(primary: AskItem[], secondary: AskItem[]): AskItem[] {
  const map = new Map<string, AskItem>()
  for (const item of secondary) map.set(item.id, item)
  for (const item of primary) map.set(item.id, item)
  return [...map.values()]
}

/** 当前应展示的卡住介入（优先线程头字段，否则找最后一条未解决卡住卡）。 */
export function activeStuckFromThread(
  stuck: AgentStuck | null | undefined,
  items: AgentThreadItem[],
): AgentStuck | null {
  if (stuck && !stuck.resolved) return stuck
  for (let i = items.length - 1; i >= 0; i--) {
    const it = items[i]
    if (it.kind === 'stuck' && !it.stuck.resolved) return it.stuck
  }
  return null
}