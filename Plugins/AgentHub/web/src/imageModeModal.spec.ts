import { readFileSync } from 'node:fs'
import { describe, expect, it } from 'vitest'

const view = readFileSync(new URL('./AgentHubView.vue', import.meta.url), 'utf8')

describe('图片模式弹窗', () => {
  it('登记弹窗不再沿用被置透明的页面底色', () => {
    const rule = view.slice(view.indexOf('.app-layout.has-bg-image .ok-ep-dialog.el-dialog {'))
    expect(rule.startsWith('.app-layout.has-bg-image .ok-ep-dialog.el-dialog {')).toBe(true)
    const block = rule.slice(0, rule.indexOf('}'))
    expect(block).toContain('var(--glass-strong-bg)')
    expect(block).toContain('var(--el-box-shadow-dark)')
    expect(block).not.toContain('var(--el-bg-color)')
    expect(block).toContain('--el-fill-color-blank:')
    expect(block).toContain('--el-border-color-lighter:')
  })

  it('登记表单在图片模式下不再套一层主色描边', () => {
    expect(view).toContain('.app-layout.has-bg-image .ok-ep-dialog--form .ok-formbox')
    const rule = view.slice(view.indexOf('.app-layout.has-bg-image .ok-ep-dialog--form .ok-formbox {'))
    const block = rule.slice(0, rule.indexOf('}'))
    expect(block).toContain('border: 0')
  })
})