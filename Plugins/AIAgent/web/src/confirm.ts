/**
 * 确认对话框（Element Plus MessageBox，经宿主 exposeSharedDeps 共享实例）。
 * 宿主已全局加载 message-box 样式；本插件入口不重复 import EP 全量样式，避免盖掉主题令牌。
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

/** 适配 sessionArchive 等注入型 confirm(sessionId, title?) */
export async function confirmDialog(
  message: string,
  title: string,
  options?: Pick<ConfirmOptions, 'confirmText' | 'cancelText' | 'danger'>,
): Promise<boolean> {
  return confirmAction({ message, title, ...options })
}

export interface PromptOptions {
  title?: string
  message: string
  confirmText?: string
  cancelText?: string
  inputPattern?: RegExp
  inputErrorMessage?: string
}

/** 弹出输入框；取消返回 null */
export async function promptAction(options: PromptOptions): Promise<string | null> {
  try {
    const { value } = await ElMessageBox.prompt(options.message, options.title ?? '请输入', {
      confirmButtonText: options.confirmText ?? '确认',
      cancelButtonText: options.cancelText ?? '取消',
      inputPattern: options.inputPattern,
      inputErrorMessage: options.inputErrorMessage,
    })
    const text = value?.trim()
    return text ? text : null
  } catch {
    return null
  }
}

export interface PromptTextareaOptions {
  title?: string
  message: string
  placeholder?: string
  confirmText?: string
  cancelText?: string
}

/** 多行输入（Run 补位等）；取消返回 null */
export async function promptTextarea(options: PromptTextareaOptions): Promise<string | null> {
  try {
    const { value } = await ElMessageBox.prompt(options.message, options.title ?? '请输入', {
      inputType: 'textarea',
      inputPlaceholder: options.placeholder,
      confirmButtonText: options.confirmText ?? '确认',
      cancelButtonText: options.cancelText ?? '取消',
      inputValidator: (v: string) => (v && v.trim() ? true : '内容不能为空'),
    })
    const text = value?.trim()
    return text ? text : null
  } catch {
    return null
  }
}