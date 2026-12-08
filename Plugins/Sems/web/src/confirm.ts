/**
 * 确认对话框（Element Plus MessageBox，经宿主 exposeSharedDeps 共享实例）。
 */

import { ElMessageBox } from 'element-plus'

export interface ConfirmOptions {
  title?: string
  /** 纯文本提示（不解析 HTML，避免注入） */
  message: string
  confirmText?: string
  cancelText?: string
  /** 是否为危险操作（确认按钮渲染为红色） */
  danger?: boolean
}

/** 弹出确认框，返回用户选择（true=确认） */
export async function confirmAction(options: ConfirmOptions): Promise<boolean> {
  try {
    await ElMessageBox.confirm(options.message, options.title ?? '确认操作', {
      confirmButtonText: options.confirmText ?? '确认',
      cancelButtonText: options.cancelText ?? '取消',
      type: options.danger ? 'warning' : 'info',
      confirmButtonClass: options.danger ? 'el-button--danger sems-confirm-danger' : undefined,
      distinguishCancelAndClose: true,
    })
    return true
  } catch {
    return false
  }
}

/** 适配 confirmOps.runWithConfirm 的 ConfirmFn 形状 */
export async function confirmDialog(
  message: string,
  title: string,
  options?: Pick<ConfirmOptions, 'confirmText' | 'cancelText' | 'danger'>,
): Promise<boolean> {
  return confirmAction({ message, title, ...options })
}