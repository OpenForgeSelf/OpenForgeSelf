import { describe, expect, it } from 'vitest'
import { buildTerminalAssistantContextNote } from './terminalAssistantContextNote'

describe('buildTerminalAssistantContextNote', () => {
  it('包含 sessionId 并声明不要 st_list_sessions', () => {
    const note = buildTerminalAssistantContextNote({
      id: 'p-ssh-9',
      title: 'jump-01',
      kind: 'ssh',
      user: 'ops',
      host: '10.9.1.4',
      port: 22,
      cwd: 'proj-home',
      permissionMode: 'AskWrite',
    })
    expect(note).toContain('sessionId=p-ssh-9')
    expect(note).toContain('id=p-ssh-9')
    expect(note).toContain('不要调用 st_list_sessions')
    expect(note).toContain('ops@10.9.1.4:22')
  })
})