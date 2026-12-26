import type { Member, Model, Stage, State, Task } from '@/model'
import type { Asset, Index } from '../library/data'

export type Mode = 'roles' | 'tasks'
export type Picked =
  | { type: 'project' }
  | { type: 'notes' }
  | { type: 'note'; id: string }
  | { type: 'role'; key: string }
  | { type: 'bucket'; state: State }
  | { type: 'task'; id: string }
  | { type: 'step'; id: string; step: string }
  | { type: 'files'; id: string; step?: string; kind?: string; file?: string }
  | { type: 'shared'; id: string; other: string }
export type Area =
  | { type: 'tree' }
  | { type: 'map'; weak: boolean }
  | { type: 'task' | 'flow' | 'note'; id: string }
export const noteKinds: Record<string, string> = {
  decision: '决定',
  discussion: '讨论',
  proposal: '提案',
  memory: '项目记忆',
  change: '变更',
}
export const statusOrder: State[] = [
  'active',
  'review',
  'blocked',
  'queued',
  'done',
  'cancelled',
]
export const bucketFor = (t: Task) => (t.stuck ? 'blocked' : t.state)
export const currentStep = (t: Task) =>
  t.step ?? t.stages.findLast((s) => s.state !== 'skipped') ?? t.stages.at(-1)
export const roleKey = (name: string) => 'r:' + name
export const muted = (t: Task) => t.state === 'cancelled'
export function affectedStages(t: Task) {
  if (!t.stuck) return []
  const point = t.step ? t.stages.indexOf(t.step) : -1
  return t.stages.slice(point + 1).filter((s) => s.state === 'queued')
}

function scopeRole(r: Member, ids: Set<string>): Member {
  const rows = r.rows.filter((row) => ids.has(row.task.id))
  const open = r.open.filter((row) => ids.has(row.task.id))
  return { ...r, rows, open, latest: (open[0] ?? rows[0])?.at ?? 0 }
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

export function network(model: Model, round: string, index?: Index) {
  const rounds = model.snapshot.iterations ?? []
  const iteration = rounds.find((r) => r.id === round)
  const ids = iteration ? new Set(iteration.tasks) : undefined
  const all = new Set(rounds.flatMap((r) => r.tasks))
  const tasks = model.tasks
    .filter((t) => (round === 'none' ? !all.has(t.id) : !ids || ids.has(t.id)))
    .sort((a, b) => a.id.localeCompare(b.id, 'en', { numeric: true }))
  const byId = new Map(tasks.map((t) => [t.id, t]))
  const known = new Set(byId.keys())
  const rank = new Map(model.snapshot.roles?.map((r, i) => [r.name, i]))
  const roles = model.roles
    .map((r) => scopeRole(r, known))
    .sort((a, b) => {
      return (
        Number(!!b.open.length) - Number(!!a.open.length) ||
        (rank.get(a.name) ?? 999) - (rank.get(b.name) ?? 999) ||
        a.name.localeCompare(b.name, 'zh')
      )
    })
  const byRole = new Map(roles.map((r) => [r.key, r]))
  const buckets = statusOrder
    .map((state) => ({ state, tasks: tasks.filter((t) => bucketFor(t) === state) }))
    .filter((b) => b.tasks.length)
  const notes = (model.snapshot.notes ?? []).filter(
    (n) => !round || n.iteration === round || n.tasks.some((id) => known.has(id))
  )
  const byNote = new Map(notes.map((n) => [n.id, n]))
  const mentionsByTask = new Map(
    tasks.map((t) => [t.id, mentions([t.goal, ...t.accept].join(' '), known)])
  )
  const mentionedBy = new Map<string, string[]>()
  for (const [id, refs] of mentionsByTask)
    for (const other of refs) {
      if (!mentionedBy.has(other)) mentionedBy.set(other, [])
      mentionedBy.get(other)!.push(id)
    }
  const noteIds = new Set(byNote.keys())
  const attachedNotes = new Map(
    tasks.map((t) => {
      const refs = mentions([t.goal, ...t.accept].join(' '), noteIds)
      return [t.id, notes.filter((n) => n.tasks.includes(t.id) || refs.has(n.id))]
    })
  )
  const links = (model.snapshot.links ?? []).filter(
    (l) => known.has(l.from) && known.has(l.to) && l.from !== l.to
  )
  const graph = new Map<string, Set<string>>()
  for (const l of links)
    if (l.kind === 'requires') {
      if (!graph.has(l.from)) graph.set(l.from, new Set())
      graph.get(l.from)!.add(l.to)
    }
  return {
    tasks,
    rounds,
    iteration,
    roles,
    buckets,
    byRole,
    byId,
    notes,
    byNote,
    attachedNotes,
    mentionsByTask,
    mentionedBy,
    links,
    graph,
    index,
    hasUnassigned: model.tasks.some((t) => !all.has(t.id)),
  }
}
export type Network = ReturnType<typeof network>

// Walk only declared prerequisite edges. Parent/child, mentions and shared files
// don't transmit a blocker. Iterative traversal also handles cyclic imports.
export function downstream(net: Network, id: string) {
  const seen = new Set([id])
  const queue = [id]
  for (let i = 0; i < queue.length; i++)
    for (const target of net.graph.get(queue[i]) ?? []) {
      if (seen.has(target)) continue
      seen.add(target)
      const task = net.byId.get(target)
      if (task && !muted(task) && task.state !== 'done') queue.push(target)
    }
  return queue.slice(1).map((k) => net.byId.get(k)!)
}
export type Relation = {
  other: Task
  kind: 'requires' | 'parent' | 'use' | 'share' | 'mention'
  side: 'left' | 'right'
  label: string
  files: Asset[]
}
export function relations(net: Network, id: string) {
  const grouped = new Map<string, Relation>()
  function add(
    other: string,
    kind: Relation['kind'],
    side: Relation['side'],
    label: string,
    a?: Asset
  ) {
    const task = net.byId.get(other)
    if (!task || other === id) return
    const key = JSON.stringify([other, kind, side])
    if (!grouped.has(key)) grouped.set(key, { other: task, kind, side, label, files: [] })
    if (a) grouped.get(key)!.files.push(a)
  }
  for (const link of net.links) {
    if (link.to === id)
      add(link.from, link.kind, 'left', link.kind === 'parent' ? '父任务' : '前置任务')
    if (link.from === id)
      add(link.to, link.kind, 'right', link.kind === 'parent' ? '子任务' : '后续任务')
  }
  const files = net.index?.linked.get(id)?.files ?? []
  for (const a of files) {
    if (a.historical || a.tasks.length < 2) continue
    const sources = new Set(
      a.origins
        .filter((o) => o.source === 'submission' || o.source === 'media')
        .map((o) => o.task)
    )
    const involved = new Set(
      a.origins.filter((o) => o.source === 'stage' || sources.has(o.task)).map((o) => o.task)
    )
    if (!involved.has(id)) continue
    for (const other of involved) {
      if (!sources.has(id) && sources.has(other)) add(other, 'use', 'left', '引用自', a)
      else if (sources.has(id) && !sources.has(other)) add(other, 'use', 'right', '被引用', a)
      else add(other, 'share', 'right', '共用文件', a)
    }
  }
  for (const other of net.mentionsByTask.get(id) ?? [])
    add(other, 'mention', 'left', '目标提及')
  for (const other of net.mentionedBy.get(id) ?? []) add(other, 'mention', 'right', '被提及')
  return [...grouped.values()]
}
export function selectedFiles(
  net: Network,
  pick: Extract<Picked, { type: 'files' | 'shared' }>
) {
  const data = net.index?.linked.get(pick.id)
  if (!data) return []
  if (pick.type === 'shared')
    return [
      ...new Set(
        relations(net, pick.id)
          .filter((r) => r.other.id === pick.other)
          .flatMap((r) => r.files)
      ),
    ]
  if (pick.step) return data.steps.get(pick.step) ?? []
  if (pick.file) return data.files.filter((a) => a.id === pick.file)
  return pick.kind ? data.outputs.filter((a) => a.kind === pick.kind) : data.outputs
}
export { progressState as stageState } from '../../model.ts'
export function headRole(net: Network) {
  return (
    net.roles.find((r) => r.open.length >= 2 && r.open.length <= 5) ??
    net.roles.find((r) => r.open.length) ??
    net.roles[0]
  )
}
export function initial(net: Network, mode: Mode): Picked {
  const role = headRole(net)
  const group = net.buckets[0]
  if (mode === 'roles' && role) return { type: 'role', key: role.key }
  if (mode === 'tasks' && group) return { type: 'bucket', state: group.state }
  return { type: 'project' }
}
export function stableKey(pick: Picked) {
  switch (pick.type) {
    case 'role':
      return 'role/' + pick.key
    case 'bucket':
      return 'bucket/' + pick.state
    case 'task':
    case 'note':
      return pick.type + '/' + pick.id
    case 'step':
      return 'step/' + pick.id + '/' + pick.step
    case 'files':
      return (
        'files/' +
        pick.id +
        '/' +
        (pick.kind ?? '') +
        '/' +
        (pick.step ?? '') +
        '/' +
        (pick.file ?? '')
      )
    case 'shared':
      return 'shared/' + pick.id + '/' + pick.other
    default:
      return pick.type
  }
}
