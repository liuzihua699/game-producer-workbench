import type { ProjectNote } from './model.ts'

export const noteKinds: Record<string, string> = {
  decision: '决定',
  discussion: '讨论',
  proposal: '提案',
  memory: '项目记忆',
  change: '变更',
}

export function recordState(n: ProjectNote) {
  const known: Record<string, string> = {
    approved: '已批准',
    accepted: '已采纳',
    active: '生效中',
    open: '进行中',
    closed: '已关闭',
    decided: '已决定',
    rejected: '已驳回',
    resolved: '已解决',
    recorded: '已记录',
    done: '已完成',
    proposed: '待决定',
    draft: '草稿',
    superseded: '已替换',
    implemented: '已执行',
    pending: '待处理',
    archived: '已归档',
  }
  return n.archived ? '已归档' : known[n.state] || n.state
}

// Match complete identifiers mentioned in the task brief, including compact lists
// such as ABC-013、014. A mention alone never means that one blocks the other.
export function mentions(text: string, known: Set<string>) {
  const found = new Set<string>()
  for (const hit of text.matchAll(
    /(?<![A-Za-z0-9_-])([A-Za-z0-9_-]+-)(\d+)((?:[、，,]\s*\d+)*)(?![A-Za-z0-9_-])/g
  )) {
    for (const n of (hit[2] + hit[3]).split(/[、，,]\s*/)) {
      const id = hit[1] + n
      if (known.has(id)) found.add(id)
    }
  }
  return found
}
