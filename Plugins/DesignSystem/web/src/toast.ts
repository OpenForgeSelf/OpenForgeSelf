/**
 * Toast 通知（Element Plus Message，经宿主共享桥）。
 */

import { ElMessage } from 'element-plus'

export type ToastType =
  | 'success'
  | 'error'
  | 'info'
  | 'warning'

/**
 * 弹出一条 toast。
 * @param message 提示文本
 * @param type 类型（影响配色与语义）
 * @param duration 自动关闭毫秒数；<=0 表示常驻
 */
export function showToast(message: string, type: ToastType = 'info', duration = 3200): void {
  ElMessage({
    message,
    type,
    duration: duration <= 0 ? 0 : duration,
    showClose: duration <= 0,
  })
}