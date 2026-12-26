import { searchMatch, type Model, type ProjectNote, type Task } from '../../model.ts'
import { mentions, noteKinds, recordState } from '../../records.ts'

function noteText(note: ProjectNote) {
  return [
    note.id,
    noteKinds[note.kind],
    recordState(note),
    note.title,
    note.area,
    note.source,
    note.body,
    note.reason,
    note.before,
    note.after,
    note.text,
  ].join(' ')
}

// A decision and a linked memory can repeat the same instruction verbatim.
// Keep the memory searchable and readable without showing two identical updates.
function groupNotes(notes: ProjectNote[]) {
  const byId = new Map(notes.map((n) => [n.id, n]))
  const groups = new Map<string, ProjectNote[]>()
  for (const note of notes) {
    let main = note
    if (note.kind === 'memory' && note.body?.trim()) {
      const decisions = note.links
        .map((id) => byId.get(id))
        .filter(
          (d) =>
            d?.kind === 'decision' &&
            d.iteration === note.iteration &&
            d.archived === note.archived &&
            d.body === note.body
        )
      if (decisions.length === 1) main = decisions[0]!
    }
    if (!groups.has(main.id)) groups.set(main.id, [main])
    if (note !== main) groups.get(main.id)!.push(note)
  }
  return [...groups.values()]
}

export function buildFeed(model: Model) {
  const notes = model.snapshot.notes ?? []
  const rounds = new Map(model.snapshot.iterations?.map((r) => [r.id, r]))
  const tasks = new Map(model.tasks.map((t) => [t.id, t]))
  const known = new Set(notes.map((n) => n.id))
  const attached = new Map(notes.map((n) => [n.id, new Set(n.tasks)]))
  for (const t of model.tasks) {
    for (const id of mentions([t.goal, ...t.accept].join(' '), known))
      attached.get(id)!.add(t.id)
  }

  const groups = groupNotes(notes)
  const primary = new Map<string, string>()
  for (const group of groups) for (const n of group) primary.set(n.id, group[0].id)
  const related = new Map(groups.map(([n]) => [n.id, new Set<string>()]))
  for (const note of notes) {
    const id = primary.get(note.id)!
    for (const link of note.links) {
      const target = primary.get(link)
      if (!target || target === id) continue
      related.get(id)!.add(target)
      related.get(target)!.add(id)
    }
  }

  return groups
    .map((group) => {
      const note = group[0]
      const ids = new Set(group.flatMap((n) => [...attached.get(n.id)!]))
      const jobs = [...ids]
        .map((id) => tasks.get(id))
        .filter((t): t is Task => !!t)
        .sort((a, b) => b.updated - a.updated)
      const round = rounds.get(note.iteration)
      const search = [
        ...group.map(noteText),
        round?.title,
        round?.version,
        ...jobs.flatMap((t) => [t.title, t.owner, t.reason]),
      ].join(' ')
      return {
        note,
        group,
        jobs,
        round,
        search,
        related: related.get(note.id)!,
        at: Math.max(...group.map((n) => n.at)),
      }
    })
    .sort((a, b) => b.at - a.at || a.note.title.localeCompare(b.note.title, 'zh-CN'))
}

export type Update = ReturnType<typeof buildFeed>[number]

// Other tasks in the same iteration may include a replacement for a returned
// task. The iteration alone does not prove those tasks implement this request.
export function otherJobs(item: Update, tasks: Task[]) {
  if (!item.round) return []
  const ids = new Set(item.round.tasks)
  for (const job of item.jobs) ids.delete(job.id)
  return tasks.filter((t) => ids.has(t.id))
}

export function matchesUpdate(item: Update, query: string) {
  return searchMatch(query, item.search)
}

export function updateTone(state: string) {
  if (['已批准', '已采纳', '已解决', '已决定', '已完成', '已执行', '有效'].includes(state))
    return 'done'
  if (['进行中', '执行中', '生效中'].includes(state)) return 'active'
  if (['待确认', '待决定', '待处理', '待讨论'].includes(state)) return 'review'
  if (['已驳回', '已退回'].includes(state)) return 'blocked'
  if (state === '已暂停') return 'suspended'
  return 'muted'
}
