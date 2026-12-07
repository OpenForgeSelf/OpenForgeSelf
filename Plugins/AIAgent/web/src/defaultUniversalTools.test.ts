import { describe, expect, it } from 'vitest'
import {
  DEFAULT_UNIVERSAL_TOOLS,
  isDefaultUniversalTool,
  mergeToolSelectOptions,
} from './defaultUniversalTools'

describe('DEFAULT_UNIVERSAL_TOOLS', () => {
  it('三件套齐全且不含命令执行', () => {
    expect([...DEFAULT_UNIVERSAL_TOOLS]).toEqual(['universal_tool', 'list_tools', 'search_tools'])
    expect(DEFAULT_UNIVERSAL_TOOLS).not.toContain('run_terminal_command')
  })

  it('按名识别三件套（忽略大小写）', () => {
    expect(isDefaultUniversalTool('universal_tool')).toBe(true)
    expect(isDefaultUniversalTool('List_Tools')).toBe(true)
    expect(isDefaultUniversalTool('run_terminal_command')).toBe(false)
    expect(isDefaultUniversalTool('')).toBe(false)
  })

  it('合并下拉时保留已保存但不在候选里的工具，避免保存写丢', () => {
    const merged = mergeToolSelectOptions(
      [{ name: 'list_files' }, { name: 'write_file' }],
      ['script_run', 'universal_tool', 'list_tools', 'search_tools'],
    )
    const names = merged.map((t) => t.name)
    expect(names).toEqual([
      'list_files',
      'write_file',
      'script_run',
      'universal_tool',
      'list_tools',
      'search_tools',
    ])
  })
})
