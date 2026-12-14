import { describe, expect, it } from 'vitest'
import {
  deriveSessionTitle,
  resolveSessionTitleFallback,
  SESSION_TITLE_DEFAULT,
  SESSION_TITLE_MAX_LENGTH,
} from './sessionTitle'

describe('deriveSessionTitle', () => {
  it('超过 20 字时截取前 20 字', () => {
    const input = '帮我写一个带重试的异步请求封装函数，要求支持超时与取消，并给出测试'
    const title = deriveSessionTitle(input)!
    expect(title).toBe(Array.from(input).slice(0, 20).join(''))
    expect(Array.from(title).length).toBe(SESSION_TITLE_MAX_LENGTH)
  })

  it('连续空白与换行折叠为单个空格，并 trim 首尾', () => {
    expect(deriveSessionTitle('  你好，\n\n  世界\t！ ')).toBe('你好， 世界 ！')
  })

  it('不足 20 字时保持原文（折叠空白后）', () => {
    expect(deriveSessionTitle('修复登录按钮焦点')).toBe('修复登录按钮焦点')
  })

  it('按码点计数：表情（代理对）不会被截成半字符', () => {
    const title = deriveSessionTitle('🚀'.repeat(25))!
    expect(Array.from(title).length).toBe(20)
    expect(title).toBe('🚀'.repeat(20))
  })

  it('空输入返回 null（表示保持默认标题）', () => {
    expect(deriveSessionTitle('')).toBeNull()
    expect(deriveSessionTitle('   \n\t ')).toBeNull()
    expect(deriveSessionTitle(null)).toBeNull()
    expect(deriveSessionTitle(undefined)).toBeNull()
    expect(deriveSessionTitle(123)).toBeNull()
  })
})

describe('resolveSessionTitleFallback', () => {
  it('标题为默认值时用首条输入覆盖', () => {
    expect(resolveSessionTitleFallback(SESSION_TITLE_DEFAULT, '帮我看一下部署日志')).toBe('帮我看一下部署日志')
  })

  it('标题为空时同样覆盖', () => {
    expect(resolveSessionTitleFallback('', '帮我看一下部署日志')).toBe('帮我看一下部署日志')
  })

  it('用户已自定义标题则永不覆盖', () => {
    expect(resolveSessionTitleFallback('我的重构讨论', '帮我看一下部署日志')).toBeNull()
  })

  it('首条输入为空时不产生标题', () => {
    expect(resolveSessionTitleFallback(SESSION_TITLE_DEFAULT, '   ')).toBeNull()
  })
})
