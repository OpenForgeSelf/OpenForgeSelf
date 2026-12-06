import { describe, expect, it } from 'vitest'
import { parseProjectOptions, projectBoundRoot, isProjectBound, normalizeProjectRoot, parseHostProjectsResponse, noSessionProjectDetail } from './session.logic'

/**
 * 项目面板（右侧「项目」）下拉逻辑（纯函数，单测锁定）：
 * ① parseProjectOptions：从后端 detail.projects 解析项目清单（camelCase/大写兼容、过滤空 root）；
 * ② projectBoundRoot：从 detail.context.cwd 读当前绑定根（未绑定为空）；
 * ③ isProjectBound：cwd 命中登记清单才算绑定——终端嵌入会话的自动工作目录
 *    不在清单内 → 未绑定，下拉保持可选（例如终端侧栏 cwd=/terminal/workspace
 *    被误判已绑定，下拉锁死看不到项目）。
 * ④ 联动语义：已绑定 → 锁定下拉（不可再改）；未绑定（新会话）→ 可选。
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

  it('normalizeProjectRoot：去尾分隔符 + 小写（与宿主归一同语义）', () => {
    expect(normalizeProjectRoot('/workspace/proj/SampleRepo/')).toBe(normalizeProjectRoot('/workspace/proj/samplerepo'))
    expect(normalizeProjectRoot('/proj/')).toBe('/proj')
    expect(normalizeProjectRoot('  /WORK/X  ')).toBe('/work/x')
  })

  it('isProjectBound：cwd 命中清单 → 已绑定（尾分隔符/大小写差异容忍）', () => {
    const detail = {
      context: { cwd: '/workspace/proj/SampleRepo/' },
      projects: [{ root: '/workspace/proj/SampleRepo', name: 'SampleRepo' }],
    }
    expect(isProjectBound(detail)).toBe(true)
    // 大小写不同也命中
    expect(isProjectBound({ context: { cwd: '/workspace/proj/samplerepo' }, projects: [{ root: '/WORKSPACE/PROJ/SampleRepo' }] })).toBe(true)
  })

  it('isProjectBound：终端自动 cwd 不在清单 → 未绑定（下拉保持可选）', () => {
    const terminalDetail = {
      context: { cwd: '/terminal/workspace', objectType: 'terminal-session' },
      projects: [
        { root: '/workspace/OpenForgeSelf', name: 'OpenForgeSelf' },
        { root: '/workspace/agent-test', name: 'agent-test' },
      ],
    }
    expect(isProjectBound(terminalDetail)).toBe(false)
  })

  it('isProjectBound：无 cwd / 无清单 → 未绑定', () => {
    expect(isProjectBound({ context: {}, projects: [{ root: '/a' }] })).toBe(false)
    expect(isProjectBound({ context: { cwd: '/a' } })).toBe(false)
    expect(isProjectBound(null)).toBe(false)
  })
})

/**
 * 无会话状态的项目面板（2026-12-06 实测：新会话未发消息时打开项目面板，
 * 网络面板零请求、下拉空白——loadWorkspace 在 !activeId 早退）。
 * 修复后：无会话改走宿主共享清单 GET /api/projects（裸 {success,total,projects}）。
 */
describe('无会话项目面板（parseHostProjectsResponse / noSessionProjectDetail）', () => {
  it('解析宿主共享清单：裸 {success,total,projects} 响应取 projects', () => {
    const raw = {
      success: true,
      total: 2,
      projects: [
        { id: 1, root: '/workspace/A', name: 'A' },
        { id: 2, root: '/workspace/B', name: 'B' },
      ],
    }
    const opts = parseHostProjectsResponse(raw)
    expect(opts).toHaveLength(2)
    expect(opts[0]).toEqual({ root: '/workspace/A', name: 'A', id: 1, type: '', description: '' })
  })

  it('解析宿主共享清单：数组直返 / 大写字段兼容 / 空根过滤', () => {
    expect(parseHostProjectsResponse([{ Root: '/x', Name: 'X' }])).toEqual([
      { root: '/x', name: 'X', id: undefined, type: '', description: '' },
    ])
    expect(
      parseHostProjectsResponse({ projects: [{ root: '', name: '空' }, { root: '/y' }] })
    ).toHaveLength(1)
  })

  it('解析宿主共享清单：null / 非对象 / 缺 projects → 空清单', () => {
    expect(parseHostProjectsResponse(null)).toHaveLength(0)
    expect(parseHostProjectsResponse(undefined)).toHaveLength(0)
    expect(parseHostProjectsResponse('nope')).toHaveLength(0)
    expect(parseHostProjectsResponse({ success: true })).toHaveLength(0)
  })

  it('noSessionProjectDetail：成功与失败两种形状（失败要可见，空下拉 ≠ 没项目）', () => {
    const ok = noSessionProjectDetail([{ root: '/a', name: 'A', id: undefined, type: '', description: '' }], false)
    expect(ok).toEqual({ panel: 'project', projects: [{ root: '/a', name: 'A', id: undefined, type: '', description: '' }], projectsLoadFailed: false })
    const failed = noSessionProjectDetail([], true)
    expect(failed.projectsLoadFailed).toBe(true)
    expect(failed.projects).toEqual([])
    // 失败形状同样能被 parseProjectOptions 解析出空清单（面板空态可渲染）
    expect(parseProjectOptions(failed)).toHaveLength(0)
  })

  it('无会话 detail 不含 context → isProjectBound 恒 false（下拉保持可选）', () => {
    const detail = noSessionProjectDetail([{ root: '/workspace/A', name: 'A', id: undefined, type: '', description: '' }], false)
    expect(isProjectBound(detail)).toBe(false)
  })
})
