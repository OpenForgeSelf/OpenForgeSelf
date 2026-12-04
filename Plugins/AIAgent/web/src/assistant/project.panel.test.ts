import { describe, expect, it } from 'vitest'
import { parseProjectOptions, projectBoundRoot } from './session.logic'

/**
 * 项目面板（右侧「项目」）下拉逻辑（纯函数，单测锁定）：
 * ① parseProjectOptions：从后端 detail.projects 解析项目清单（camelCase/大写兼容、过滤空 root）；
 * ② projectBoundRoot：从 detail.context.cwd 读当前绑定根（未绑定为空）；
 * ③ 联动语义：已绑定 → 锁定下拉（不可再改）；未绑定（新会话）→ 可选。
 */
describe('项目面板下拉（parseProjectOptions / projectBoundRoot）', () => {
  it('解析项目清单：camelCase 字段，过滤空 root', () => {
    const opts = parseProjectOptions({
      projects: [
        { root: '/a', name: 'A' },
        { root: '/b', name: 'B' },
        { root: '', name: '空' }, // 无 root 应被过滤
      ],
    })
    expect(opts).toHaveLength(2)
    expect(opts[0]).toEqual({ root: '/a', name: 'A', id: undefined, type: '', description: '' })
    expect(opts[1].root).toBe('/b')
  })

  it('解析项目清单：大写字段兼容（后端 PascalCase 序列化场景）', () => {
    const opts = parseProjectOptions({
      projects: [{ Root: '/x', Name: 'X' }],
    })
    expect(opts).toHaveLength(1)
    expect(opts[0]).toEqual({ root: '/x', name: 'X', id: undefined, type: '', description: '' })
  })

  it('无 detail 或 projects 非数组 → 空清单', () => {
    expect(parseProjectOptions(null)).toHaveLength(0)
    expect(parseProjectOptions({})).toHaveLength(0)
    expect(parseProjectOptions({ projects: 'not-array' })).toHaveLength(0)
  })

  it('projectBoundRoot：读 detail.context.cwd（camelCase 优先，兼容 Cwd）', () => {
    expect(projectBoundRoot({ context: { cwd: '/proj' } })).toBe('/proj')
    expect(projectBoundRoot({ context: { Cwd: '/proj' } })).toBe('/proj')
    expect(projectBoundRoot({ context: {} })).toBe('')
    expect(projectBoundRoot(null)).toBe('')
    expect(projectBoundRoot({})).toBe('')
  })

  it('联动：已绑定 → 非空 root（锁定）；未绑定 → 空（新会话可选）', () => {
    const bound = projectBoundRoot({ context: { cwd: '/proj' } })
    expect(bound).not.toBe('')
    const unbound = projectBoundRoot({ context: {} })
    expect(unbound).toBe('')
  })
})
