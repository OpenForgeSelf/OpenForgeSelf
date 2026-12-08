/**
 * 项目下拉选项映射的纯函数单测。
 * 三处项目选择（新建抽屉 / 项目过滤 / 详情关联）共用 toProjectOptions，
 * 这里锁死「id/name/root/taskCount 映射」与「名称缺失回退短路径」口径，
 * 避免改成 Element Plus 下拉后各处的 value/label 对不齐导致关联错项目。
 */
import { describe, expect, it } from 'vitest'
import { projectOptionLabel, toProjectOptions } from './actions'
import type { TodoProject } from './types'

function project(patch: Partial<TodoProject> = {}): TodoProject {
  return {
    id: 1,
    root: '/d/work/openforge',
    key: 'openforge',
    name: '铸己匣',
    type: 'git',
    description: '',
    tags: [],
    source: 'host',
    pathExists: true,
    isGitRepo: true,
    taskCount: 3,
    openTaskCount: 2,
    lastActiveAt: '',
    ...patch
  }
}

describe('toProjectOptions', () => {
  it('空档案列表返回空选项（交给界面走空态引导）', () => {
    expect(toProjectOptions([])).toEqual([])
  })

  it('按档案 id 作 value、任务数作 count，名称优先', () => {
    const options = toProjectOptions([
      project({ id: 7, name: '铸己匣', root: '/d/work/openforge', taskCount: 5 }),
      project({ id: 9, name: '另一个', root: '/d/work/other', taskCount: 0 })
    ])
    expect(options).toEqual([
      { value: 7, label: '铸己匣', root: '/d/work/openforge', count: 5 },
      { value: 9, label: '另一个', root: '/d/work/other', count: 0 }
    ])
  })

  it('名称缺失时回退短路径，避免空 label', () => {
    const [option] = toProjectOptions([project({ id: 3, name: '', root: '/d/work/no-name' })])
    expect(option.label).toBe('/d/work/no-name')
    expect(option.value).toBe(3)
  })

  it('保留原始 root 供选项第二行展示（同名项目可区分）', () => {
    const options = toProjectOptions([
      project({ id: 1, name: '同名', root: '/a/proj' }),
      project({ id: 2, name: '同名', root: '/b/proj' })
    ])
    expect(options.map(o => o.root)).toEqual(['/a/proj', '/b/proj'])
    expect(new Set(options.map(o => o.value)).size).toBe(2)
  })
})

describe('projectOptionLabel', () => {
  it('展示为「名称 · 短路径（N 任务）」，三处口径一致', () => {
    const label = projectOptionLabel({ value: 1, label: '铸己匣', root: '/d/work/openforge', count: 5 })
    expect(label).toBe('铸己匣 · /d/work/openforge（5 任务）')
  })

  it('超长路径截断仍以省略号开头，不撑破下拉', () => {
    const label = projectOptionLabel({ value: 1, label: '项目', root: '/a/' + 'x'.repeat(80), count: 0 })
    expect(label.startsWith('项目 · …')).toBe(true)
    expect(label.length).toBeLessThan(60)
  })
})
