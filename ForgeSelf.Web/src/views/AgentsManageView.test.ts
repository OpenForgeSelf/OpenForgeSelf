import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest'
import { mount, flushPromises } from '@vue/test-utils'
import { nextTick } from 'vue'
import { createPinia, setActivePinia } from 'pinia'
import AgentsManageView from '@/views/AgentsManageView.vue'
import type { AgentDefinition } from '@/types/agent'
import { AgentType } from '@/types/agent'

const pushMock = vi.fn()
const openPageMock = vi.fn()

vi.mock('vue-router', () => ({
  useRouter: () => ({ push: pushMock }),
  useRoute: () => ({ path: '/agents', query: {} }),
}))

vi.mock('@/composables/useOpenPage', () => ({
  useOpenPage: () => ({ openPage: openPageMock }),
}))

vi.mock('@/services/agentApi', () => ({
  agentApi: {
    getAllAgents: vi.fn(),
    createAgent: vi.fn(),
    updateAgent: vi.fn(),
  },
}))

import { agentApi } from '@/services/agentApi'

function makeAgent(partial: Partial<AgentDefinition> = {}): AgentDefinition {
  return {
    id: 'agent.writer',
    name: '写作者',
    type: AgentType.Writer,
    description: '负责撰写',
    version: '1.0',
    author: 'system',
    icon: '',
    capabilities: [],
    tools: [],
    personality: {
      name: '写作者',
      creativity: 0.5,
      analytical: 0.5,
      empathy: 0.5,
      confidence: 0.5,
      formality: 0.5,
      toneStyle: '',
      communicationStyle: '',
      strengths: [],
      limitations: [],
      systemPromptAddon: '',
    },
    systemPrompt: '你是写作者',
    isBuiltin: true,
    isEnabled: true,
    createdAt: '2026-01-01T00:00:00Z',
    updatedAt: '2026-01-01T00:00:00Z',
    ...partial,
  }
}

function mountView() {
  return mount(AgentsManageView, {
    attachTo: document.body,
    global: { stubs: { Teleport: true, transition: false } },
  })
}

describe('AgentsManageView /agents 创建、配置、对话', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    vi.clearAllMocks()
    pushMock.mockReset()
    openPageMock.mockReset()
    vi.mocked(agentApi.getAllAgents).mockResolvedValue([makeAgent()])
  })

  afterEach(() => {
    document.body.innerHTML = ''
  })

  it('配置打开弹层且完整可见；空名称时保存禁用、不弹「不能为空」、不发请求', async () => {
    const wrapper = mountView()
    await flushPromises()

    const configBtn = wrapper.findAll('.btn-config').find((b) => b.text().includes('配置'))
    expect(configBtn).toBeTruthy()
    await configBtn!.trigger('click')
    await nextTick()

    const dialog = document.querySelector('.agent-manage-dialog')
    expect(dialog).toBeTruthy()
    expect(dialog?.textContent).toContain('配置 Agent：写作者')

    const nameInput = wrapper.find('#agent-manage-name')
    expect((nameInput.element as HTMLInputElement).value).toBe('写作者')
    await nameInput.setValue('   ')
    await nextTick()

    const saveBtn = wrapper.find('.btn-save')
    expect((saveBtn.element as HTMLButtonElement).disabled).toBe(true)
    expect(wrapper.text()).not.toContain('不能为空')
    expect(document.body.textContent).not.toContain('不能为空')

    await saveBtn.trigger('click')
    await flushPromises()
    expect(agentApi.updateAgent).not.toHaveBeenCalled()
    expect(agentApi.createAgent).not.toHaveBeenCalled()
    wrapper.unmount()
  })

  it('创建 Agent 打开空表单；名称有效时才发 POST', async () => {
    vi.mocked(agentApi.createAgent).mockResolvedValue(makeAgent({ id: 'custom.1', name: '新助手', isBuiltin: false }))
    vi.mocked(agentApi.getAllAgents)
      .mockResolvedValueOnce([makeAgent()])
      .mockResolvedValueOnce([makeAgent(), makeAgent({ id: 'custom.1', name: '新助手', isBuiltin: false })])

    const wrapper = mountView()
    await flushPromises()

    await wrapper.find('.btn-create').trigger('click')
    await nextTick()

    const saveBtn = wrapper.find('.btn-save')
    expect((saveBtn.element as HTMLButtonElement).disabled).toBe(true)

    await wrapper.find('#agent-manage-name').setValue('新助手')
    await nextTick()
    expect((wrapper.find('.btn-save').element as HTMLButtonElement).disabled).toBe(false)

    await wrapper.find('.btn-save').trigger('click')
    await flushPromises()
    expect(agentApi.createAgent).toHaveBeenCalledTimes(1)
    const payload = vi.mocked(agentApi.createAgent).mock.calls[0][0]
    expect(payload.name).toBe('新助手')
    wrapper.unmount()
  })

  it('对话跳到 /ai-agent 并带上对应 Agent', async () => {
    const wrapper = mountView()
    await flushPromises()

    const chatBtn = wrapper.findAll('.btn-chat').find((b) => b.text().includes('对话'))
    expect(chatBtn).toBeTruthy()
    await chatBtn!.trigger('click')
    expect(openPageMock).toHaveBeenCalledWith(
      { path: '/ai-agent', query: { agent: 'agent.writer' } },
      '写作者',
    )
    wrapper.unmount()
  })
})
