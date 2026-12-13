import { afterEach, describe, expect, it, vi } from 'vitest'
import { apiErrorCode, apiGet, ApiError, isUnauthorizedError } from './http'

/**
 * HTTP 错误契约守卫（S7 · P1-3 / P1-6）。
 *
 * 缺陷事实（Plugins/Sems/docs/review-2026-12-05.md：P1-3）：
 * http.ts 抛 `请求失败(401): 未知错误` —— 用户既不知道是令牌问题，也没有下一步动作。
 * 修法：401 走专门指引；错误体若带业务码则一并带出（前端暂按文案兜底，等后端契约稳定再按码分流）。
 */
describe('http 错误契约（http.ts）', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
  })

  it('401 → 专门的令牌指引，不再退化成「未知错误」', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => new Response('', { status: 401 })))

    const err = await apiGet('/api/projects/1/git/branches').catch((e: unknown) => e)

    expect(err).toBeInstanceOf(ApiError)
    expect((err as ApiError).status).toBe(401)
    expect((err as ApiError).message).toContain('未通过身份验证')
    expect((err as ApiError).message).toContain('检查 API 令牌')
    expect((err as ApiError).message, '不得退化成「未知错误」').not.toContain('未知错误')
    expect(isUnauthorizedError(err)).toBe(true)
  })

  it('401 带服务端原文时：指引在前、原文附后', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => new Response(
      JSON.stringify({ message: '令牌已失效' }),
      { status: 401, headers: { 'content-type': 'application/json' } },
    )))

    const err = await apiGet('/api/x').catch((e: unknown) => e)
    const msg = (err as ApiError).message

    expect(msg).toContain('请求失败(401)')
    expect(msg).toContain('未通过身份验证')
    expect(msg).toContain('令牌已失效')
  })

  it('非 401 保持原有文案格式（其它视图的文案匹配不受影响）', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => new Response(
      JSON.stringify({ message: '分支已存在' }),
      { status: 409, headers: { 'content-type': 'application/json' } },
    )))

    const err = await apiGet('/api/x').catch((e: unknown) => e)

    expect((err as ApiError).message).toBe('请求失败(409): 分支已存在')
    expect((err as ApiError).status).toBe(409)
  })

  it('错误体带业务错误码时一并带出（拿不到时按文案兜底 → undefined）', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => new Response(
      JSON.stringify({ code: 'BRANCH_NAME_INVALID', message: '分支名非法' }),
      { status: 400, headers: { 'content-type': 'application/json' } },
    )))

    const err = await apiGet('/api/x').catch((e: unknown) => e)

    expect(apiErrorCode(err)).toBe('BRANCH_NAME_INVALID')
    expect((err as ApiError).message).toContain('分支名非法')

    vi.stubGlobal('fetch', vi.fn(async () => new Response(
      JSON.stringify({ message: 'boom' }),
      { status: 500, headers: { 'content-type': 'application/json' } },
    )))
    const noCode = await apiGet('/api/x').catch((e: unknown) => e)
    expect(apiErrorCode(noCode), '后端没给码时返回 undefined（前端按文案兜底）').toBeUndefined()
  })

  it('isUnauthorizedError：ApiError 精确判定，普通 Error 退化为文案匹配', () => {
    expect(isUnauthorizedError(new ApiError('x', 401))).toBe(true)
    expect(isUnauthorizedError(new Error('请求失败(401): 令牌无效'))).toBe(true)
    expect(isUnauthorizedError(new Error('请求失败(500): boom'))).toBe(false)
    expect(isUnauthorizedError(null)).toBe(false)
  })
})
