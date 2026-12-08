/**
 * Toast 通知（Element Plus Message，经宿主共享桥）。
 */

import { ElMessage } from 'element-plus'

export type ToastType = 'success' | 'error' | 'info' | 'warning'

/**
 * 弹出一条 toast。
 * @param message 提示文本
 * @param type 类型（影响配色与语义）
 * @param duration 自动关闭毫秒数；<=0 表示常驻
 */
export function showToast(message: string, type: ToastType = 'info', duration?: number): void {
  const text = message || '（空提示）'
  const ms = duration ?? (type === 'error' ? 6000 : 3200)
  ElMessage({
    message: text,
    type,
    duration: ms <= 0 ? 0 : ms,
    showClose: ms <= 0,
  })
}

/** 失败提示的统一出口：把后端 reason 原文端出来，用户才知道下一步改什么。 */
export function showFailure(action: string, error: unknown): void {
  const message = error instanceof Error ? error.message : String(error)
  console.warn(`[todo-tracker] ${action} 失败:`, error)
  showToast(`${action}失败：${message}`, 'error')
}