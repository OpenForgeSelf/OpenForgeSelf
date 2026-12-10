import { describe, expect, it } from 'vitest'
import { sessionLinkTarget, todoIdFromSearch } from './deepLink'

describe('todoIdFromSearch', () => {
  it('主参数 id 打开这一条待办', () => {
    expect(todoIdFromSearch('?id=12')).toBe(12)
  })

  it('旧名 todoId 仍能打开', () => {
    expect(todoIdFromSearch('?todoId=12')).toBe(12)
  })

  it('缺参或非正整数时不打开', () => {
    expect(todoIdFromSearch('')).toBe(0)
    expect(todoIdFromSearch('?todoId=0')).toBe(0)
  })
})

describe('sessionLinkTarget', () => {
  it('builtin 下发（run:{id}）直达 AIAgent 执行记录面板', () => {
    expect(sessionLinkTarget('builtin', 'run:42')).toBe('/ai-agent?planId=42')
  })

  it('即使引擎缺标，run: 前缀仍按 builtin 处理（旧数据兜底）', () => {
    expect(sessionLinkTarget(undefined, 'run:7')).toBe('/ai-agent?planId=7')
  })

  it('外部 GUID TaskKey 返回 null：由调用方经 by-key 换数字 id 后跳 AgentHub', () => {
    expect(sessionLinkTarget('agenthub', 'a1b2c3d4e5f67890a1b2c3d4e5f67890')).toBeNull()
  })

  it('未下发（无标识）不产生跳转目标', () => {
    expect(sessionLinkTarget('builtin', undefined)).toBeNull()
    expect(sessionLinkTarget('agenthub', '')).toBeNull()
  })
})
