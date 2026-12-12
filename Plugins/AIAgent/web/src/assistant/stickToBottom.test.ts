import { describe, expect, it } from 'vitest'
import {
  BOTTOM_TOLERANCE,
  SCROLL_DIRECTION_DEADZONE,
  createStickController,
  initialStickState,
  isNearBottom,
  reduceStick,
  type StickState,
} from './stickToBottom'

/** 造一组滚动几何：位于底部附近（距底 gap ≤ 容差）。 */
const atBottom = (gap = 0) => ({ scrollTop: 1000 - 400 - gap, clientHeight: 400, scrollHeight: 1000 })

/** 造一组滚动几何：用户上滚离底（距底 gap > 容差）。 */
const offBottom = (gap = 300) => ({ scrollTop: 1000 - 400 - gap, clientHeight: 400, scrollHeight: 1000 })

/** 纯函数便捷驱动：从初始状态起按事件序列 reduce，返回最终状态。 */
const drive = (events: Parameters<typeof reduceStick>[1][]): StickState => {
  let s = initialStickState()
  for (const e of events) {
    const d = reduceStick(s, e)
    s = { sticky: d.sticky, lastScrollTop: e.type === 'user-scroll' ? e.metrics.scrollTop : s.lastScrollTop }
  }
  return s
}

describe('isNearBottom', () => {
  it('正好在底部为真', () => {
    expect(isNearBottom({ scrollTop: 600, clientHeight: 400, scrollHeight: 1000 })).toBe(true)
  })

  it('距底在容差内为真', () => {
    expect(isNearBottom({ scrollTop: 600 - 30, clientHeight: 400, scrollHeight: 1000 }, 48)).toBe(true)
  })

  it('距底超过容差为假', () => {
    expect(isNearBottom({ scrollTop: 600 - 49, clientHeight: 400, scrollHeight: 1000 }, 48)).toBe(false)
  })

  it('默认容差常量为 48px', () => {
    expect(BOTTOM_TOLERANCE).toBe(48)
  })
})

describe('reduceStick（验收口径 ①—④）', () => {
  it('口径①②：贴底时流式 chunk 到达 → 跟随，且不误停（sticky 维持 true）', () => {
    const s = initialStickState()
    const d = reduceStick(s, { type: 'chunk' })
    expect(d.scrollToBottom).toBe(true)
    expect(d.sticky).toBe(true)
  })

  it('口径③：用户上滚离底 → 停跟，期间新 chunk 不强制滚底', () => {
    const s = drive([
      { type: 'user-scroll', metrics: atBottom() },
      { type: 'user-scroll', metrics: offBottom() },
    ])
    expect(s.sticky).toBe(false)
    const d = reduceStick(s, { type: 'chunk' })
    expect(d.scrollToBottom).toBe(false)
    expect(d.sticky).toBe(false)
  })

  it('口径④：用户滚回底部 → 恢复跟随，后续 chunk 继续滚', () => {
    const s = drive([
      { type: 'user-scroll', metrics: offBottom() },
      { type: 'user-scroll', metrics: atBottom(10) },
    ])
    expect(s.sticky).toBe(true)
    const d = reduceStick(s, { type: 'chunk' })
    expect(d.scrollToBottom).toBe(true)
  })

  it('发送消息 → force 强制滚底，无视当前 sticky 并恢复跟随', () => {
    const s: StickState = { sticky: false, lastScrollTop: 100 }
    const d = reduceStick(s, { type: 'force' })
    expect(d.scrollToBottom).toBe(true)
    expect(d.sticky).toBe(true)
  })
})

describe('方向感知（反「事件时刻再量测」竞态）', () => {
  it('用户跳回底部瞬间 chunk 又撑大内容（事件时刻 gap 超容差）→ 不得误判为阅读（sticky 不清）', () => {
    // 复现实机竞态：scrollTop 从 0 跳到 2749（向下大幅移动），但事件派发时内容
    // 又增长了 255px，位置比对 gap=255>48 会误清 sticky → 永久停跟。
    // 方向感知下「向下移动」不清 sticky（也未贴底 → 维持现状 false），
    // 用户继续滚到贴底即恢复，不会因一次并发增长被永久卡死。
    const s = drive([
      { type: 'user-scroll', metrics: atBottom() }, // 基准：贴底
      { type: 'user-scroll', metrics: offBottom() }, // 上滚 → 停跟
      { type: 'user-scroll', metrics: { scrollTop: 2749, clientHeight: 583, scrollHeight: 3587 } }, // 跳回底部但事件时刻 gap=255
    ])
    // 未贴底 → 维持 false；但状态是「可恢复」的：下一次贴底事件立即恢复
    expect(s.sticky).toBe(false)
    // 内容稳定后的事件：仍在同一几何（scrollHeight=3587）里贴底 → 恢复
    const back = reduceStick(s, { type: 'user-scroll', metrics: { scrollTop: 3004, clientHeight: 583, scrollHeight: 3587 } })
    expect(back.sticky).toBe(true)
  })

  it('贴底跟随中程序滚动回声（scrollTop 只增不减）不得自我打断', () => {
    const s = drive([
      { type: 'user-scroll', metrics: atBottom() },
      // 程序跟随把 scrollTop 滚到新底部（向下移动）→ sticky 保持 true
      { type: 'user-scroll', metrics: { scrollTop: 1500, clientHeight: 400, scrollHeight: 1900 } },
    ])
    expect(s.sticky).toBe(true)
  })

  it('向上滚动哪怕仍贴近底部（小幅上滚）也是阅读意图 → 停跟', () => {
    const s = drive([
      { type: 'user-scroll', metrics: atBottom() },
      { type: 'user-scroll', metrics: atBottom(10) }, // 上滚 10px，仍在容差内
    ])
    expect(s.sticky).toBe(false)
  })

  it('方向死区内的亚像素抖动（≤1px）不算上滚', () => {
    const s = drive([
      { type: 'user-scroll', metrics: atBottom() },
      { type: 'user-scroll', metrics: { ...atBottom(), scrollTop: atBottom().scrollTop - SCROLL_DIRECTION_DEADZONE } },
    ])
    expect(s.sticky).toBe(true)
  })

  it('首个滚动事件无方向基准：按位置判定（离底 → 停跟）', () => {
    const s = drive([{ type: 'user-scroll', metrics: offBottom() }])
    expect(s.sticky).toBe(false)
  })

  it('首个滚动事件无方向基准：按位置判定（贴底 → 跟随）', () => {
    const s = drive([{ type: 'user-scroll', metrics: atBottom() }])
    expect(s.sticky).toBe(true)
  })
})

describe('反模式：内容增长导致的「被动离底」不得触发停跟', () => {
  it('chunk 事件不做位置比对：贴底跟随期间连续 chunk（即使几何上已被动离底）始终跟随', () => {
    // 经典死锁复现路径：若在 chunk 到达时用「增长后的 scrollHeight」做 isNearBottom，
    // 第一次 append 就会把被动离底误判为用户阅读 → 永久停跟。
    // 本状态机 chunk 事件不携带几何，sticky 只由 user-scroll/force 改写 → 不可能走进该分支。
    let s = initialStickState()
    for (let i = 0; i < 5; i++) {
      const d = reduceStick(s, { type: 'chunk' })
      expect(d.scrollToBottom).toBe(true)
      s = { sticky: d.sticky, lastScrollTop: s.lastScrollTop }
    }
  })

  it('被动离底期间用户没有任何滚动（无 user-scroll 事件）→ sticky 不会被清掉', () => {
    let s = initialStickState()
    // 模拟：chunk 追加三轮，期间 scrollHeight 被动增长，但用户从未滚动（无 user-scroll 事件）
    s = { sticky: reduceStick(s, { type: 'chunk' }).sticky, lastScrollTop: null }
    s = { sticky: reduceStick(s, { type: 'chunk' }).sticky, lastScrollTop: null }
    expect(s.sticky).toBe(true)
  })

  it('用户真实上滚（user-scroll 事件）仍是唯一停跟入口', () => {
    const s = drive([
      { type: 'user-scroll', metrics: atBottom() },
      { type: 'user-scroll', metrics: offBottom() },
    ])
    expect(s.sticky).toBe(false)
  })
})

describe('createStickController（接线层）', () => {
  it('onChunk 在 sticky 时触发注入的滚动动作', () => {
    let scrolled = 0
    const c = createStickController(
      () => atBottom(),
      () => {
        scrolled++
      }
    )
    c.onChunk()
    expect(scrolled).toBe(1)
    expect(c.sticky).toBe(true)
  })

  it('用户上滚后 onChunk 不滚；滚回底部后恢复', () => {
    let scrolled = 0
    let metrics = offBottom()
    const c = createStickController(
      () => metrics,
      () => {
        scrolled++
      }
    )
    c.onUserScroll()
    expect(c.sticky).toBe(false)
    c.onChunk()
    expect(scrolled).toBe(0)
    // 用户滚回底部
    metrics = atBottom(5)
    c.onUserScroll()
    expect(c.sticky).toBe(true)
    c.onChunk()
    expect(scrolled).toBe(1)
  })

  it('贴底跟随中连续 chunk（内容被动增长、程序回声滚动）→ 始终跟随不误停', () => {
    let scrolled = 0
    // 模拟流式：每轮 scrollHeight 增长 200（被动离底源），控制器滚动动作把
    // scrollTop 拉回新底部；user-scroll 事件采样到的是「程序回声」位置（向下移动）。
    let sh = 1000
    let scrollTop = 600 // 初始贴底（600+400=1000）
    const c = createStickController(
      () => ({ scrollTop, clientHeight: 400, scrollHeight: sh }),
      () => {
        scrolled++
        sh += 200 // 滚到底后下一轮内容又增长
        scrollTop = sh - 400
      }
    )
    for (let i = 0; i < 6; i++) {
      c.onChunk()
      c.onUserScroll() // 程序滚动的 scroll 回声
      c.onChunk()
    }
    expect(scrolled).toBeGreaterThan(0)
    expect(c.sticky).toBe(true)
  })

  it('跳回底部的 scroll 事件因并发 chunk 增长测得离底 → 不误清后续跟随可恢复', () => {
    let scrolled = 0
    // 场景：停跟中（用户在顶部），用户一次跳到旧底部（scrollTop 大幅增加），
    // 但事件派发时内容已增长（gap 超容差）。方向感知下 sticky 维持 false、
    // 不会被「误恢复」；随后用户真正贴底的事件恢复跟随。
    let metrics = offBottom()
    const c = createStickController(
      () => metrics,
      () => {
        scrolled++
      }
    )
    c.onUserScroll() // 基准
    metrics = offBottom(400) // 上滚
    c.onUserScroll()
    expect(c.sticky).toBe(false)
    // 跳回底部但事件时刻 gap=255（内容又增长了）
    metrics = { scrollTop: 2749, clientHeight: 583, scrollHeight: 3587 }
    c.onUserScroll()
    expect(c.sticky).toBe(false)
    c.onChunk()
    expect(scrolled).toBe(0)
    // 真正贴底（同一几何、内容稳定后的事件）→ 恢复
    metrics = { scrollTop: 3004, clientHeight: 583, scrollHeight: 3587 }
    c.onUserScroll()
    expect(c.sticky).toBe(true)
    c.onChunk()
    expect(scrolled).toBe(1)
  })

  it('force 无视 sticky 强制滚动并恢复跟随', () => {
    let scrolled = 0
    const c = createStickController(
      () => offBottom(),
      () => {
        scrolled++
      }
    )
    c.onUserScroll()
    c.onChunk()
    expect(scrolled).toBe(0)
    c.force()
    expect(scrolled).toBe(1)
    expect(c.sticky).toBe(true)
    c.onChunk()
    expect(scrolled).toBe(2)
  })

  it('几何不可得（未挂载）时 onUserScroll 不动状态', () => {
    let scrolled = 0
    const c = createStickController(
      () => null,
      () => {
        scrolled++
      }
    )
    c.onUserScroll()
    expect(c.sticky).toBe(true)
    c.onChunk()
    expect(scrolled).toBe(1)
  })
})
