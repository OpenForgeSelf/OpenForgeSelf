import { describe, expect, it } from 'vitest'
import { mount } from '@vue/test-utils'
import AgentWorkspace from './AgentWorkspace.vue'
import { defaultCatalog } from './session.logic'

/**
 * 目录面板上的项目选择：清单直接列在「项目」这一行下面，点一行即选。
 * 点项目名不再进入项目子页。
 */
function mountCatalog(detail: Record<string, unknown> | null) {
  return mount(AgentWorkspace, {
    props: {
      panel: 'catalog',
      catalog: defaultCatalog(),
      plan: null,
      detail: null,
      projectDetail: detail,
      kind: 'new',
      revising: false,
      status: 'idle',
    },
  })
}

describe('目录面板直接选择项目', () => {
  it('列出项目，点击即选，不打开项目子页', async () => {
    const w = mountCatalog({
      projects: [
        { root: '/work/alpha', name: 'Alpha' },
        { root: '/work/beta', name: 'Beta' },
      ],
    })
    const picks = w.findAll('[data-testid="project-pick"]')
    expect(picks).toHaveLength(2)
    expect(picks[0].text()).toContain('Alpha')
    expect(picks[0].text()).toContain('/work/alpha')
    await picks[0].trigger('click')
    expect(w.emitted('selectProject')?.[0]).toEqual(['/work/alpha'])
    expect(w.emitted('open')).toBeFalsy()
  })

  it('其它面板仍要点进去', async () => {
    const w = mountCatalog({ projects: [{ root: '/a', name: 'A' }] })
    const plan = w.findAll('button.aa-panel-item').find((b) => b.text().includes('计划'))
    expect(plan).toBeTruthy()
    await plan!.trigger('click')
    expect(w.emitted('open')?.[0]).toEqual(['plan'])
  })

  it('已绑定后不能再改选', async () => {
    const w = mountCatalog({
      context: { cwd: '/work/alpha' },
      projects: [
        { root: '/work/alpha', name: 'Alpha' },
        { root: '/work/beta', name: 'Beta' },
      ],
    })
    const picks = w.findAll('[data-testid="project-pick"]')
    expect(picks[0].attributes('aria-pressed')).toBe('true')
    expect(picks[1].attributes('disabled')).toBeDefined()
    await picks[1].trigger('click')
    expect(w.emitted('selectProject')).toBeFalsy()
    expect(w.text()).toContain('已选择项目，本会话不可再改')
  })
})
