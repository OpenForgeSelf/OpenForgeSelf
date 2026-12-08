export enum MemoryThreadStatus {
  Open = 0,
  Active = 1,
  Settled = 2,
  Archived = 3
}

export const memoryThreadStatusLabels: Record<MemoryThreadStatus, string> = {
  [MemoryThreadStatus.Open]: '打开',
  [MemoryThreadStatus.Active]: '进行中',
  [MemoryThreadStatus.Settled]: '已收束',
  [MemoryThreadStatus.Archived]: '已归档'
}

export interface MemoryThread {
  id: number
  title: string
  subjectKey?: string
  workspacePath?: string
  status: MemoryThreadStatus
  hypothesis?: string
  conclusion?: string
  memoryId?: number
  todoTaskKey?: string
  createdAt: string
  updatedAt: string
}

export interface MemoryThreadClip {
  id: number
  threadId: number
  sourceKind: string
  ref?: string
  excerpt: string
  note?: string
  createdAt: string
}

export interface MemoryThreadDetail extends MemoryThread {
  clips: MemoryThreadClip[]
}

export interface MemoryThreadSearchResult {
  items: MemoryThread[]
  total: number
  page: number
  pageSize: number
}

export interface OpenMemoryThreadRequest {
  title: string
  subjectKey?: string
  workspacePath?: string
  hypothesis?: string
}

export interface AddMemoryThreadClipRequest {
  threadId: number
  sourceKind: string
  excerpt: string
  ref?: string
  note?: string
}

export interface SettleMemoryThreadRequest {
  threadId: number
  conclusion: string
  writeToMemory?: boolean
}