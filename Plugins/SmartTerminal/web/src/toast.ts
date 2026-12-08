/**
 * Toast 通知（Element Plus Message，经宿主 exposeSharedDeps 共享实例）。
 */

import { nextTick } from 'vue'
import { ElMessage } from 'element-plus'

export type ToastType = 'success' | 'error' | 'info' | 'warning'

const TOAST_TYPES = new Set<ToastType>(['success', 'error', 'info', 'warning'])

/**
 * 弹出一条 toast。
 * @param message 提示文本
 * @param typeOrTestId 消息类型，或 E2E 用 data-testid（如 st-restored）
 * @param duration 自动关闭毫秒数；<=0 表示常驻
 */
export function showToast(message: string, typeOrTestId?: ToastType | string, duration = 3200): void {
  let type: ToastType = 'info'
  let testId: string | undefined
  if (typeOrTestId) {
    if (TOAST_TYPES.has(typeOrTestId as ToastType)) {
      type = typeOrTestId as ToastType
    } else {
      testId = typeOrTestId
    }
  }
  const text = message || '（空提示）'
  ElMessage({
    message: text,
    type,
    duration: duration <= 0 ? 0 : duration,
    showClose: duration <= 0,
  })
  if (testId) {
    void nextTick(() => {
      const nodes = document.querySelectorAll('.el-message')
      const el = nodes[nodes.length - 1] as HTMLElement | undefined
      el?.setAttribute('data-testid', testId)
    })
  }
}