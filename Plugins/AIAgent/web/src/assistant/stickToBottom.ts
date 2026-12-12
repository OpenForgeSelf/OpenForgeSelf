/**
 * 智能体会话「贴底跟随」（stick-to-bottom）滚动状态机。
 *
 * 纯函数、零 DOM 依赖，供 AgentThread.vue 等滚动容器组件接线，可被 vitest 直接单测。
 *
 * 设计要点（反经典死锁）：
 * - 流式 chunk append 会撑大 scrollHeight，使滚动条「被动离底」——若在内容增长后
 *   用位置比对（scrollTop + clientHeight vs scrollHeight）判定「用户是否在阅读」，
 *   会把被动离底误判为用户上滚，一次误判后永久停跟。
 * - 因此 sticky（跟随意图）只由「滚动方向 + 是否贴底」改写（user-scroll 事件），
 *   外加 force（发送消息 / 挂载等「明确要贴底」的意图，无视 sticky）：
 *   ① 上滚（scrollTop 较上次事件减小）= 阅读意图 → sticky=false；
 *   ② 贴底（isNearBottom）= 跟随意图 → sticky=true；
 *   ③ 向下滚但尚未贴底 / 位置未变 → sticky 保持不变。
 *   采用方向感知而非纯位置比对的原因：流式期间「跳回底部」的 scroll 事件在派发时，
 *   chunk 可能已再次撑大 scrollHeight，事件时刻的位置比对会误判为「用户在阅读」，
 *   一次误判后无后续滚动事件 → 永久停跟（dev-stack 实机实测复现）。方向判定不受
 *   并发增长影响：内容增长从不产生 scroll 事件、也不减小 scrollTop；程序跟随滚动
 *   的 scrollTop 只增不减，天然不会走进停跟分支。
 * - chunk 事件（流式内容到达、DOM patch 前的 watch 钩子）只读 sticky 决定是否跟随，
 *   不做位置比对：贴底跟随期间无论 scrollHeight 涨成什么样都继续跟。
 */

/** 一次滚动几何采样（来自滚动容器的只读属性）。 */
export interface ScrollMetrics {
  scrollTop: number
  clientHeight: number
  scrollHeight: number
}

/** 底部判定容差（px）：吸收亚像素误差与 smooth 滚动收尾残差。 */
export const BOTTOM_TOLERANCE = 48

/** 方向判定死区（px）：小于该值的 scrollTop 变化视为未动（吸收亚像素抖动）。 */
export const SCROLL_DIRECTION_DEADZONE = 1

/** 是否贴近底部：scrollTop + clientHeight >= scrollHeight - 容差。 */
export function isNearBottom(m: ScrollMetrics, tolerance: number = BOTTOM_TOLERANCE): boolean {
  return m.scrollTop + m.clientHeight >= m.scrollHeight - tolerance
}

/** 状态机状态：sticky=true 表示用户表达了跟随意图（在底部或已滚回底部）。 */
export interface StickState {
  sticky: boolean
  /** 上次 user-scroll 事件看到的 scrollTop（方向判定基准；null=尚无基准）。 */
  lastScrollTop: number | null
}

/** 初始状态：贴底跟随（新会话从底部开始）。 */
export function initialStickState(): StickState {
  return { sticky: true, lastScrollTop: null }
}

export type StickEvent =
  /** 滚动条移动：上滚 → 停跟；贴底 → 恢复跟随；向下未贴底 → 保持现状（ChatGPT/Claude 同款）。 */
  | { type: 'user-scroll'; metrics: ScrollMetrics }
  /** 流式 chunk 到达（DOM 更新前）：只信 sticky，不做位置比对（见文件头注释）。 */
  | { type: 'chunk' }
  /** 强制贴底意图（发送消息、挂载定位）：无视 sticky，并恢复跟随。 */
  | { type: 'force' }

export interface StickDecision {
  /** 事件后的 sticky 状态。 */
  sticky: boolean
  /** 是否应在 DOM patch 后滚动到底部。 */
  scrollToBottom: boolean
}

/** 状态机纯函数：给定当前状态与事件，返回新状态与是否滚动。 */
export function reduceStick(
  state: StickState,
  event: StickEvent,
  tolerance: number = BOTTOM_TOLERANCE
): StickDecision {
  switch (event.type) {
    case 'user-scroll': {
      // 方向感知（见文件头注释）：只有上滚才停跟；贴底才恢复；
      // 向下未贴底/未动保持现状——并发 chunk 增长或程序滚动回声都不可能误清 sticky。
      const prev = state.lastScrollTop
      if (prev == null) {
        // 无方向基准（挂载后首个滚动事件）：退化为位置判定，与旧实现同语义。
        return { sticky: isNearBottom(event.metrics, tolerance), scrollToBottom: false }
      }
      const moved = event.metrics.scrollTop - prev
      if (moved < -SCROLL_DIRECTION_DEADZONE) {
        return { sticky: false, scrollToBottom: false }
      }
      return {
        sticky: isNearBottom(event.metrics, tolerance) ? true : state.sticky,
        scrollToBottom: false,
      }
    }
    case 'chunk':
      // 关键：不携带、不比对滚动几何。sticky=true 时内容增长导致的被动离底
      // 依然继续跟随；sticky=false（用户在看历史）时本 chunk 不滚。
      return { sticky: state.sticky, scrollToBottom: state.sticky }
    case 'force':
      return { sticky: true, scrollToBottom: true }
  }
}

/**
 * 控制器：把纯状态机接到宿主组件提供的几何采样与滚动动作上。
 * getMetrics / scrollToBottom 由组件注入（组件负责真实 DOM），控制器自身保持可测。
 * 控制器内部维护 lastScrollTop（方向判定基准），宿主无需关心。
 */
export interface StickController {
  /** 当前 sticky 状态（只读）。 */
  readonly sticky: boolean
  /** 滚动条移动时调用（模板 @scroll）。 */
  onUserScroll(): void
  /** 流式 chunk 到达时调用（DOM patch 前的 watch 钩子）。 */
  onChunk(): void
  /** 强制贴底（发送消息、挂载定位）。 */
  force(): void
  /** 重置为初始跟随状态（切换会话等场景）。 */
  reset(): void
}

export function createStickController(
  getMetrics: () => ScrollMetrics | null,
  scrollToBottom: () => void
): StickController {
  let state = initialStickState()
  const apply = (decision: StickDecision) => {
    state = { sticky: decision.sticky, lastScrollTop: state.lastScrollTop }
    if (decision.scrollToBottom) scrollToBottom()
  }
  return {
    get sticky() {
      return state.sticky
    },
    onUserScroll() {
      const m = getMetrics()
      // 拿不到几何（容器未挂载）不动状态，避免把未知当成离底。
      if (!m) return
      const decision = reduceStick(state, { type: 'user-scroll', metrics: m })
      state = { sticky: decision.sticky, lastScrollTop: m.scrollTop }
    },
    onChunk() {
      apply(reduceStick(state, { type: 'chunk' }))
    },
    force() {
      apply(reduceStick(state, { type: 'force' }))
    },
    reset() {
      state = initialStickState()
    },
  }
}
