import { readFileSync } from 'node:fs'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'
import { describe, expect, it } from 'vitest'

/**
 * 智能体助手页对话列布局契约。
 * 消息列与底部输入框同宽（--aa-content-width），宽屏居中不超过 720px；page / panel 共用 token。
 */
const cssPath = join(dirname(fileURLToPath(import.meta.url)), 'assistant.css')
const plain = readFileSync(cssPath, 'utf8').replace(/\/\*[\s\S]*?\*\//g, '')

function bodies(exactSelector: string): string[] {
  return [...plain.matchAll(/([^{}]+)\{([^{}]*)\}/g)]
    .filter((match) => match[1].split(',').some((part) => part.trim() === exactSelector))
    .map((match) => match[2])
}

function decl(body: string, prop: string): string | undefined {
  const matched = body.match(new RegExp(`(?:^|;)\\s*${prop}\\s*:\\s*([^;]+)`))
  return matched?.[1].trim()
}

describe('assistant transcript column', () => {
  it('starts messages at the top for both short threads and an open rail', () => {
    expect(plain).not.toMatch(/margin-top:\s*auto/)
    expect(plain).not.toMatch(/\.aa-stage\.has-rail/)
  })

  it('shares 720px capped width between transcript and composer', () => {
    const col = bodies('.aa-col')
    expect(col).toHaveLength(1)
    expect(decl(col[0], 'width')).toBe('min(720px, 100%)')
    expect(decl(col[0], 'margin-inline')).toBe('auto')

    const dock = bodies('.aa-dock-inner')
    expect(dock).toHaveLength(1)
    expect(decl(dock[0], 'width')).toBe('min(720px, 100%)')
    expect(decl(dock[0], 'margin')).toBe('0 auto')

    const thread = bodies('.aa-thread')
    expect(thread.join('\n')).toMatch(/align-items:\s*center/)
  })

  it('keeps the empty stage vertically centered', () => {
    const empty = bodies('.aa-stage.is-empty')
    expect(empty.join('\n')).toMatch(/justify-content:\s*center/)
  })
})