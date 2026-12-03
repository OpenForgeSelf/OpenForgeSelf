import { describe, expect, it } from 'vitest'
import { parseServerFrame, resizeFrame, retryDelayMs, shouldAutoRetry, wsUrl, PTY_AUTO_RETRIES } from './ptyProtocol'

describe('ptyProtocol.parseServerFrame', () => {
  it('解析 ready 帧（含尺寸）', () => {
    expect(parseServerFrame('{"type":"ready","cols":120,"rows":30}')).toEqual({ type: 'ready', cols: 120, rows: 30 })
  })

  it('解析 exit 帧（含退出码；缺 code 视为 null）', () => {
    expect(parseServerFrame('{"type":"exit","code":0}')).toEqual({ type: 'exit', code: 0 })
    expect(parseServerFrame('{"type":"exit","code":-1073741510}')).toEqual({ type: 'exit', code: -1073741510 })
    expect(parseServerFrame('{"type":"exit"}')).toEqual({ type: 'exit', code: null })
  })

  it('非 JSON / 未知类型 / 非对象一律容忍为 null', () => {
    expect(parseServerFrame('')).toBeNull()
    expect(parseServerFrame('not json')).toBeNull()
    expect(parseServerFrame('[1,2]')).toBeNull()
    expect(parseServerFrame('"str"')).toBeNull()
    expect(parseServerFrame('{"type":"unknown"}')).toBeNull()
    expect(parseServerFrame('{"nope":1}')).toBeNull()
  })

  it('ready 帧缺尺寸或尺寸非法归零（组件侧据此决定是否补发 resize）', () => {
    expect(parseServerFrame('{"type":"ready"}')).toEqual({ type: 'ready', cols: 0, rows: 0 })
    expect(parseServerFrame('{"type":"ready","cols":-5,"rows":"x"}')).toEqual({ type: 'ready', cols: 0, rows: 0 })
  })
})

describe('ptyProtocol.resizeFrame', () => {
  it('生成后端 HandleControl 认得的 resize 控制帧', () => {
    expect(JSON.parse(resizeFrame(100, 30))).toEqual({ type: 'resize', cols: 100, rows: 30 })
  })

  it('非正数与小数被钳制为 ≥1 的整数（后端 0 值会被直接忽略）', () => {
    expect(JSON.parse(resizeFrame(0, -3))).toEqual({ type: 'resize', cols: 1, rows: 1 })
    expect(JSON.parse(resizeFrame(80.7, 24.2))).toEqual({ type: 'resize', cols: 80, rows: 24 })
  })
})

describe('ptyProtocol.wsUrl', () => {
  it('http → ws、https → wss（混合内容防护）', () => {
    expect(wsUrl('/api/x?ticket=t1', 'http:', 'localhost:5173')).toBe('ws://localhost:5173/api/x?ticket=t1')
    expect(wsUrl('/api/x?ticket=t1', 'https:', 'example.com')).toBe('wss://example.com/api/x?ticket=t1')
  })

  it('缺前导斜杠的路径自动补齐', () => {
    expect(wsUrl('api/x', 'http:', 'h')).toBe('ws://h/api/x')
  })
})

describe('ptyProtocol 重连策略', () => {
  it('ticket 一次性，自动重试有限次', () => {
    expect(PTY_AUTO_RETRIES).toBeGreaterThan(0)
    expect(shouldAutoRetry(0)).toBe(true)
    expect(shouldAutoRetry(PTY_AUTO_RETRIES - 1)).toBe(true)
    expect(shouldAutoRetry(PTY_AUTO_RETRIES)).toBe(false)
  })

  it('退避递增且有上限', () => {
    expect(retryDelayMs(1)).toBe(500)
    expect(retryDelayMs(2)).toBe(1000)
    expect(retryDelayMs(3)).toBe(2000)
    expect(retryDelayMs(10)).toBe(8000)
    expect(retryDelayMs(0)).toBe(0)
  })
})
