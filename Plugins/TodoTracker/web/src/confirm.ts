/**
 * 确认对话框（Element Plus MessageBox，经宿主 exposeSharedDeps 共享实例）。
 */

import { ElMessageBox } from 'element-plus'

export interface ConfirmOptions {
  title?: string
  /** 纯文本提示（不解析 HTML，避免注入） */
  message: string
  /** 补充说明（与 message 分两段展示） */
  detail?: string
  confirmText?: string
  cancelText?: string
  /** 是否为危险操作（确认按钮渲染为红色） */
  danger?: boolean
}

/** 弹出确认框，返回用户选择（true=确认） */
export async function confirmAction(options: ConfirmOptions): Promise<boolean> {
  const body = options.detail ? `${options.message}\n\n${options.detail}` : options.message
  try {
    await ElMessageBox.confirm(body, options.title ?? '确认操作', {
      confirmButtonText: options.confirmText ?? '确认',
      cancelButtonText: options.cancelText ?? '取消',
      type: options.danger ? 'warning' : 'info',
      confirmButtonClass: options.danger ? 'el-button--danger' : undefined,
      distinguishCancelAndClose: true,
    })
    return true
  } catch {
    return false
  }
}

/** 流转到「阻塞」时收集原因；取消或空输入返回 null */
export async function promptBlockReason(): Promise<string | null> {
  try {
    const { value } = await ElMessageBox.prompt('请填写阻塞原因（缺什么、要谁处理）', '阻塞原因', {
      confirmButtonText: '确认',
      cancelButtonText: '取消',
      inputPattern: /\S+/,
      inputErrorMessage: '阻塞原因不能为空',
    })
    const text = value?.trim()
    return text ? text : null
  } catch {
    return null
  }
}