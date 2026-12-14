/**
 * 会话标题自动派生（首条用户输入的前 20 个字）—— AIAgent 插件（/ai-agent 页面）。
 *
 * 与 Plugins/AIAgent/Services/SessionTitleHelper.cs 规则保持一致——两端须同步修改。
 * 纯函数、无框架依赖：前端接入点为 AiAgentView.vue 首条发送链路
 * （composer / composerContext 编排之后、创建运行提交之前）；
 * 后端为最终权威（AgentFacadeController / AgentFacadeService 首条消息落库处）。
 */

export const SESSION_TITLE_MAX_LENGTH = 20;
/** 与现有"新会话"默认标题一致（前端字面量；后端为 SessionTitleHelper.DefaultTitle，两端同步） */
export const SESSION_TITLE_DEFAULT = '新会话';

/**
 * 从首条输入派生标题。
 * 规则：trim 首尾空白 → 连续空白（含换行/制表）折叠为单个空格 → 按码点截取前 20 字（中文=1字）→ 结果再 trim 尾部。
 * @returns 可用标题字符串；输入为空/纯空白时返回 null（表示"保持默认标题"）。
 */
export function deriveSessionTitle(input: unknown): string | null {
  if (typeof input !== 'string') return null;
  const normalized = input.trim().replace(/\s+/g, ' ');
  if (normalized.length === 0) return null;
  const codePoints = Array.from(normalized);
  const bound =
    codePoints.length <= SESSION_TITLE_MAX_LENGTH
      ? normalized
      : codePoints.slice(0, SESSION_TITLE_MAX_LENGTH).join('');
  const title = bound.trim();
  return title.length > 0 ? title : null;
}

/**
 * 计算最终要保存的标题（仅"首条输入"语义）。
 * - 会话标题为默认值（"新会话"/空白/空）→ 返回由首条输入派生的标题；
 * - 用户已自定义标题 → 返回 null（表示不改写）；
 * - 非首条消息不应调用本函数。
 */
export function resolveSessionTitleFallback(
  original: string | null | undefined,
  firstInput: unknown,
): string | null {
  if (typeof original !== 'string' || original.trim().length === 0) {
    return deriveSessionTitle(firstInput);
  }
  if (original.trim() === SESSION_TITLE_DEFAULT) {
    return deriveSessionTitle(firstInput);
  }
  return null; // 用户自定义标题，永不覆盖
}
