import { describe, expect, it } from 'vitest'
import { buildConversationBlocks, previewText, renderMarkdownLite } from './friendlyStream'
import type { SessionRecordDto, TaskEventDto } from './http'

function evt(seq: number, type: string, payload: string, timestamp = ''): TaskEventDto {
  return { seq, type, payload, payloadJson: payload, timestamp }
}

describe('buildConversationBlocks', () => {
  it('把连续文本分片合并成一段（增量直接拼接）', () => {
    const blocks = buildConversationBlocks([
      evt(1, 'Text', JSON.stringify({ kind: 'text_delta', text: '你好' })),
      evt(2, 'Text', JSON.stringify({ kind: 'text_delta', text: '，世界' })),
      evt(3, 'Text', JSON.stringify({ kind: 'text_delta', text: '！' })),
    ])
    expect(blocks).toHaveLength(1)
    expect(blocks[0].kind).toBe('text')
    expect(blocks[0].text).toBe('你好，世界！')
    expect(blocks[0].count).toBe(3)
  })

  it('完整文本事件之间用空行分隔', () => {
    const blocks = buildConversationBlocks([
      evt(1, 'Text', JSON.stringify({ kind: 'message', text: '第一段' })),
      evt(2, 'Text', JSON.stringify({ kind: 'message', text: '第二段' })),
    ])
    expect(blocks).toHaveLength(1)
    expect(blocks[0].text).toBe('第一段\n\n第二段')
  })

  it('跳过元信息事件', () => {
    const blocks = buildConversationBlocks([
      evt(1, 'Meta', JSON.stringify({ seq: 1 })),
      evt(2, 'Text', JSON.stringify({ kind: 'text_delta', text: '有内容' })),
    ])
    expect(blocks).toHaveLength(1)
    expect(blocks[0].text).toBe('有内容')
  })

  it('思考事件按隐私口径不产生可读块', () => {
    const blocks = buildConversationBlocks([
      evt(1, 'Thought', JSON.stringify({ kind: 'reasoning', text: '先看目录' })),
      evt(2, 'Text', JSON.stringify({ kind: 'text_delta', text: '结论' })),
    ])
    expect(blocks).toHaveLength(1)
    expect(blocks[0].kind).toBe('text')
    expect(blocks[0].text).toBe('结论')
  })

  it('工具调用取一行摘要，工具结果超长时截断并保留原文', () => {
    const long = 'x'.repeat(300)
    const call = buildConversationBlocks([
      evt(1, 'ToolCall', JSON.stringify({ tool: 'shell', text: long })),
    ])
    expect(call[0].kind).toBe('tool')
    expect(call[0].label).toBe('工具调用')
    expect(call[0].text).toBe('shell')
    expect(call[0].detail).toContain(long)

    const result = buildConversationBlocks([
      evt(2, 'ToolResult', JSON.stringify({ text: long })),
    ])
    expect(result[0].kind).toBe('tool')
    expect(result[0].label).toBe('工具结果')
    expect(result[0].text.endsWith('…')).toBe(true)
    expect(result[0].text.length).toBeLessThanOrEqual(181)
  })

  it('同一次工具调用的开始/输入/结束合并成一行，保留工具名与命令', () => {
    const blocks = buildConversationBlocks([
      evt(1, 'ToolCall', JSON.stringify({ event: { kind: 'tool_call_started', callId: 'c1', tool: 'Bash', input: '{}' } })),
      evt(2, 'ToolCall', JSON.stringify({ event: { kind: 'tool_call_input', callId: 'c1', input: '{"command":"pwd"}' } })),
      evt(3, 'ToolCall', JSON.stringify({ event: { kind: 'tool_call_input', callId: 'c1', input: '{"command":"pwd","description":"查看目录"}' } })),
      evt(4, 'ToolResult', JSON.stringify({
        event: {
          kind: 'tool_call_ended',
          callId: 'c1',
          content: [{ type: 'other', value: { type: 'text', text: 'Exited with code 0. Final output:\n\n/root' } }],
        },
      })),
    ])
    expect(blocks).toHaveLength(1)
    expect(blocks[0].kind).toBe('tool')
    expect(blocks[0].text).toBe('Bash · pwd · 退出码 0')
  })

  it('不同 callId 的工具调用各占一行', () => {
    const blocks = buildConversationBlocks([
      evt(1, 'ToolCall', JSON.stringify({ event: { kind: 'tool_call_started', callId: 'a', tool: 'Read', input: '{"path":"a.ts"}' } })),
      evt(2, 'ToolCall', JSON.stringify({ event: { kind: 'tool_call_started', callId: 'b', tool: 'Grep', input: '{"pattern":"foo"}' } })),
    ])
    expect(blocks).toHaveLength(2)
    expect(blocks[0].text).toBe('Read · a.ts')
    expect(blocks[1].text).toBe('Grep · foo')
  })

  it('工具行只保留退出码状态，长输出与乱码不进摘要', () => {
    const long = 'z'.repeat(300)
    const blocks = buildConversationBlocks([
      evt(1, 'ToolCall', JSON.stringify({ event: { kind: 'tool_call_started', callId: 'c9', tool: 'Bash', input: '{"command":"ls"}' } })),
      evt(2, 'ToolResult', JSON.stringify({
        event: {
          kind: 'tool_call_ended',
          callId: 'c9',
          content: [{ type: 'other', value: { type: 'text', text: long } }],
        },
      })),
    ])
    expect(blocks).toHaveLength(1)
    expect(blocks[0].text).toBe('Bash · ls')
    expect(blocks[0].detail).toContain(long)
  })

  it('超长命令摘要截断成一行', () => {
    const cmd = 'a'.repeat(300)
    const blocks = buildConversationBlocks([
      evt(1, 'ToolCall', JSON.stringify({ event: { kind: 'tool_call_started', callId: 'c1', tool: 'Bash', input: JSON.stringify({ command: cmd }) } })),
    ])
    expect(blocks[0].text.length).toBeLessThanOrEqual(91)
    expect(blocks[0].text.endsWith('…')).toBe(true)
  })

  it('退出事件解析退出码，坏载荷记为未知', () => {
    const ok = buildConversationBlocks([evt(1, 'Exit', JSON.stringify({ exitCode: 0 }))])
    expect(ok[0].kind).toBe('exit')
    expect(ok[0].code).toBe(0)

    const bad = buildConversationBlocks([evt(2, 'Exit', 'not-json')])
    expect(bad[0].kind).toBe('exit')
    expect(bad[0].code).toBeNull()
  })

  it('按序号去重（流式重连补历史不会渲染两次）', () => {
    const payload = JSON.stringify({ kind: 'text_delta', text: '一次' })
    const blocks = buildConversationBlocks([
      evt(5, 'Text', payload),
      evt(5, 'Text', payload),
    ])
    expect(blocks).toHaveLength(1)
    expect(blocks[0].text).toBe('一次')
  })

  it('会话记录按 agentHubSequence 合并，未知类型落为一行提示', () => {
    const records: SessionRecordDto[] = [
      { agentHubSequence: 1, type: 'Text', payloadJson: JSON.stringify({ kind: 'text_delta', text: '会话回复' }) },
      { agentHubSequence: 2, type: 'session.open', payloadJson: JSON.stringify({ runtimeId: 'claude' }) },
    ]
    const blocks = buildConversationBlocks(records)
    expect(blocks[0].kind).toBe('text')
    expect(blocks[0].text).toBe('会话回复')
    expect(blocks.some((b) => b.kind === 'note' && b.text.includes('claude'))).toBe(true)
  })

  it('无法读出正文的载荷不产生空块', () => {
    const blocks = buildConversationBlocks([
      evt(1, 'Text', '   '),
      evt(2, 'Output', ''),
    ])
    expect(blocks).toHaveLength(0)
  })
})

describe('renderMarkdownLite', () => {
  it('先转义 HTML，再渲染粗体/行内代码/标题/列表', () => {
    const out = renderMarkdownLite('**重点** 与 `code`\n## 标题\n- 一项')
    expect(out).toContain('<strong>重点</strong>')
    expect(out).toContain('<code class="ok-md__code-inline">code</code>')
    expect(out).toContain('<span class="ok-md__h">标题</span>')
    expect(out).toContain('• 一项')
  })

  it('代码块原样保留并转义尖括号', () => {
    const out = renderMarkdownLite('看这段：\n```json\n{"a": "<b>"}\n```\n结束')
    expect(out).toContain('<pre class="ok-md__code">{&quot;a&quot;: &quot;&lt;b&gt;&quot;}</pre>')
    expect(out).not.toContain('<b>')
  })

  it('拒绝注入脚本标签', () => {
    const out = renderMarkdownLite('<img src=x onerror=alert(1)>')
    expect(out).toBe('&lt;img src=x onerror=alert(1)&gt;')
  })

  it('中英文之间补空格，行内代码内容保持原样', () => {
    expect(renderMarkdownLite('这个shell 里跑.NET构建')).toBe('这个 shell 里跑 .NET 构建')
    expect(renderMarkdownLite('运行`a目录b`命令')).toContain('<code class="ok-md__code-inline">a目录b</code>')
  })

  it('粗体包住行内代码时整体加粗，代码里的星号不被改写', () => {
    const out = renderMarkdownLite('看清楚：**`ForgeSelf.Api/`**（后端）与 `a ** b ** c`')
    expect(out).toContain('<strong><code class="ok-md__code-inline">ForgeSelf.Api/</code></strong>')
    expect(out).toContain('<code class="ok-md__code-inline">a ** b ** c</code>')
  })

  it('列表摘要去掉 Markdown 标记并压成一行', () => {
    expect(previewText('### 标题\n- **要点** `code`')).toBe('标题 要点 code')
    expect(previewText('**全部失败**，详见 `dotnet build`')).toBe('全部失败，详见 dotnet build')
  })
})
