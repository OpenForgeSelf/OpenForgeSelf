import { describe, expect, it } from 'vitest'
import { brandGlyph, brandIconUrl } from './runtimeBrand'

describe('brandIconUrl', () => {
  it('把 Kimi 的白填充换成当前文字色，浅底上才看得见', () => {
    const url = brandIconUrl('kimi', '#112233')
    expect(url).toBeTruthy()
    const svg = decodeURIComponent(url!.slice('data:image/svg+xml,'.length))
    expect(svg).toContain('fill="#112233"')
    expect(svg).not.toContain('fill="#fff"')
    expect(svg).toContain('fill="#1783FF"')
  })

  it('彩色图标的白色镂空必须保留', () => {
    const url = brandIconUrl('morph', '#112233')
    const svg = decodeURIComponent(url!.slice('data:image/svg+xml,'.length))
    expect(svg).toContain('stroke="white"')
  })

  it('Antigravity 浅色彩标改用当前文字色字形，不渲染淡彩 SVG', () => {
    expect(brandIconUrl('antigravity', '#112233')).toBeNull()
    expect(brandGlyph('antigravity', 'Antigravity')).toBe('A')
  })
})
