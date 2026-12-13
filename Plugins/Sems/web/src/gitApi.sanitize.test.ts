/**
 * 展示前脱敏（S10 安全缺陷）：远端 URL 内嵌凭据 / 本机绝对路径不得显示到界面。
 * 规则与后端 GitErrorSanitizer 同口径（前端兜一层，不假设后端一定已脱敏）。
 */
import { afterEach, describe, expect, it, vi } from 'vitest'
import { sanitizeGitMessage, getGitStatus, pushGitRemote } from './gitApi'
import { apiGet, apiPost } from './http'

vi.mock('./http', () => ({ apiGet: vi.fn(), apiPost: vi.fn() }))

afterEach(() => {
  vi.mocked(apiGet).mockReset()
  vi.mocked(apiPost).mockReset()
})

describe('sanitizeGitMessage', () => {
  it('URL 内嵌凭据：userinfo 整段遮掉（不只遮密码），host 保留', () => {
    const out = sanitizeGitMessage(
      "fatal: unable to access 'https://demo-user:demo-token-placeholder@github.com/org/repo.git/': 403")
    expect(out).not.toContain('demo-token-placeholder')
    expect(out).not.toContain('demo-user')
    expect(out).not.toContain('demo-user:')
    expect(out).toContain('://***@github.com/org/repo.git/')
  })

  it('本机绝对路径 → 占位符（不泄漏盘符与用户名）', () => {
    const winSample = ['C:', 'Users', 'somebody', 'project', '.git', 'refs', 'heads', 'main'].join('\\')
    const win = sanitizeGitMessage(`error: cannot lock ref '${winSample}'`)
    expect(win).not.toContain('somebody')
    expect(win).not.toContain(['C:', 'Users'].join('\\'))
    expect(win).toContain('<项目根>')

    const posixSample = ['/', 'home', '/somebody/project/.git'].join('')
    const posix = sanitizeGitMessage(`warning: could not open directory '${posixSample}'`)
    expect(posix).not.toContain('somebody')
    expect(posix).toContain('<项目根>')
  })

  it('普通信息不被误伤（内容仍可读）', () => {
    const text = 'fatal: The current branch main has no upstream branch.'
    expect(sanitizeGitMessage(text)).toBe(text)
    expect(sanitizeGitMessage('remote: https://github.com/org/repo.git')).toBe('remote: https://github.com/org/repo.git')
  })

  it('退出码等后端文案原样保留', () => {
    const text = 'git fetch 执行失败（退出码 128）：fatal: something brand new'
    expect(sanitizeGitMessage(text)).toBe(text)
  })

  it('幂等：脱敏后再脱敏结果不变', () => {
    const once = sanitizeGitMessage('https://demo-user:demo-token-placeholder@github.com/org/repo.git')
    expect(sanitizeGitMessage(once)).toBe(once)
  })
})

describe('界面只展示脱敏后的分类文案', () => {
  it('push 失败：后端 message 含凭据 → 抛出的错误不含凭据', async () => {
    vi.mocked(apiPost).mockResolvedValue({
      success: false,
      message: "git push 执行失败（退出码 128）：fatal: unable to access 'https://demo-user:demo-token-placeholder@github.com/org/repo.git/'",
    })
    await expect(pushGitRemote(1)).rejects.toThrow('://***@github.com/org/repo.git/')
    await expect(pushGitRemote(1)).rejects.not.toThrow('demo-token-placeholder')
  })

  it('状态不可用：reason 不含本机绝对路径', async () => {
    const winDir = ['C:', 'Users', 'somebody', 'project'].join('\\')
    vi.mocked(apiGet).mockResolvedValue({
      success: false,
      message: `项目目录不可达：${winDir}`,
    })
    const r = await getGitStatus(1)
    expect(r.available).toBe(false)
    expect(r.reason).not.toContain('somebody')
    expect(r.reason).toContain('<项目根>')
  })
})
