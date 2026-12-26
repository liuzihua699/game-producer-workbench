import { taskTone } from '../../model.ts'
import type { Member, ProjectNote, State, Task } from '@/model'
import { graphlib, layout as position } from '@dagrejs/dagre'
import type { Asset } from '../library/data'
import {
  currentStep,
  muted,
  noteKinds,
  relations,
  roleKey,
  stableKey,
  stageState,
  type Area,
  type Mode,
  type Network,
  type Picked,
  type Relation,
} from './network.ts'

export type IconName =
  | 'project'
  | 'role'
  | 'task'
  | 'bucket'
  | 'step'
  | 'files'
  | 'note'
  | 'notes'
export type Item = {
  id: string
  pick: Picked
  icon: IconName
  title: string
  meta: string
  status?: string
  badge?: string
  cover?: Asset
  info?: string
  x: number
  y: number
  w: number
  h: number
  expand?: boolean
  action?: 'flow' | 'relations' | 'record' | 'role'
  accent?: boolean
  ordinal?: number
}
export type LineType =
  | 'branch'
  | 'order'
  | 'role'
  | 'output'
  | 'mention'
  | 'use'
  | 'share'
  | 'parent'
  | 'requires'
export type Line = {
  source: string
  target: string
  type: LineType
  vertical?: boolean
  label?: string
  hot?: boolean
  via?: { x: number; y: number }[]
}
export type Diagram = {
  items: Item[]
  lines: Line[]
  start: string
  width: number
  map?: boolean
}
const diagram = (): Diagram => ({ items: [], lines: [], start: 'project', width: 0 })
function add(
  d: Diagram,
  icon: IconName,
  pick: Picked,
  title: string,
  meta: string,
  x: number,
  y: number,
  w: number,
  h: number,
  opts: Partial<Item> = {}
) {
  const node = { id: stableKey(pick), icon, pick, title, meta, x, y, w, h, ...opts }
  d.items.push(node)
  d.width = Math.max(d.width, x + w)
  return node
}
function connect(d: Diagram, a: Item, b: Item, type: LineType, opts: Partial<Line> = {}) {
  d.lines.push({ source: a.id, target: b.id, type, ...opts })
}
function task(d: Diagram, t: Task, x: number, y: number, opts: Partial<Item> = {}) {
  return add(d, 'task', { type: 'task', id: t.id }, t.title, t.id, x, y, 244, 92, {
    status: taskTone(t),
    info: t.detail,
    action: 'relations',
    ...opts,
  })
}
function role(d: Diagram, m: Member, x: number, y: number, opts: Partial<Item> = {}) {
  return add(
    d,
    'role',
    { type: 'role', key: m.key },
    m.name,
    m.open.length ? m.open.length + ' 项在办' : m.rows.length ? '暂无在办' : '暂无任务',
    x,
    y,
    180,
    74,
    { info: m.profile?.mission, ...opts }
  )
}
function note(d: Diagram, n: ProjectNote, x: number, y: number, opts: Partial<Item> = {}) {
  return add(
    d,
    'note',
    { type: 'note', id: n.id },
    n.title,
    noteKinds[n.kind] + ' · ' + n.id,
    x,
    y,
    208,
    86,
    { info: n.text, action: 'record', ...opts }
  )
}
const stateLabel: Record<State, string> = {
  active: '进行中',
  review: '待复核',
  blocked: '受阻与暂停',
  queued: '未开始',
  done: '已完成',
  cancelled: '已取消',
}
export function overview(net: Network, mode: Mode, open: Set<string>, project: string) {
  const d = diagram()
  const root = add(
    d,
    'project',
    { type: 'project' },
    net.iteration?.title || project,
    mode === 'roles' ? net.roles.length + ' 个岗位' : net.tasks.length + ' 项任务',
    0,
    0,
    158,
    86
  )
  // Collapsed rows have their own column. Only two expanded branches need
  // separate space for their leaves, so a busy role never hides its neighbours.
  let top = 0,
    leafTop = 0
  function group(pick: Picked, all: Task[], active: Task[], member?: Member) {
    const key = stableKey(pick)
    const expanded = open.has(key)
    const rest = member ? all.filter((t) => !active.includes(t)) : []
    const showRest = open.has(key + '/more')
    const visible = expanded ? active : []
    const hasMore = expanded && !!rest.length
    const n = visible.length + (hasMore ? 1 : 0) + (hasMore && showRest ? rest.length : 0)
    const offset = Math.max(0, Math.min(3, n - 1)) * 55
    const y = n ? Math.max(top, leafTop + offset) : top
    const opts = { expand: all.length ? expanded : undefined, accent: expanded }
    const state = pick.type === 'bucket' ? pick.state : undefined
    const tone =
      state === 'blocked' && all.length && all.every((t) => t.state === 'blocked')
        ? 'suspended'
        : state
    const branch = member
      ? role(d, member, 218, y, opts)
      : add(
          d,
          'bucket',
          pick,
          stateLabel[(pick as { state: State }).state],
          all.length + ' 项任务',
          218,
          y,
          180,
          74,
          { status: tone, ...opts }
        )
    if (d.items.length === 2) root.y = Math.max(108, branch.y + 38)
    connect(d, root, branch, 'branch', { hot: expanded })
    let cursor = y - offset
    function child(t: Task, extra = false) {
      const a = net.index?.linked.get(t.id)?.outputs[0]
      const last = task(d, t, 466, cursor, { id: key + '/' + t.id, cover: a })
      connect(d, branch, last, extra ? 'mention' : 'branch', { hot: !extra })
      cursor += 110
    }
    for (const t of visible) child(t)
    if (hasMore) {
      const extra = add(
        d,
        'bucket',
        pick,
        '其他参与记录',
        rest.length + ' 项',
        466,
        cursor,
        244,
        58,
        { id: key + '/more', expand: showRest }
      )
      connect(d, branch, extra, 'mention')
      cursor += 78
      if (showRest) for (const t of rest) child(t, true)
    }
    if (n) leafTop = cursor
    top = y + 94
  }
  if (mode === 'roles') {
    for (const m of net.roles)
      group(
        { type: 'role', key: m.key },
        m.rows.map((r) => r.task),
        m.open.map((r) => r.task),
        m
      )
  } else
    for (const b of net.buckets) group({ type: 'bucket', state: b.state }, b.tasks, b.tasks)
  if (net.notes.length) {
    if (open.has('notes')) top = Math.max(top, leafTop)
    const n = add(
      d,
      'notes',
      { type: 'notes' },
      '项目记录',
      net.notes.length + ' 条记录',
      218,
      top,
      180,
      74,
      { expand: open.has('notes') }
    )
    connect(d, root, n, 'mention')
    if (open.has('notes'))
      for (const [i, r] of net.notes.entries()) {
        const doc = note(d, r, 466, top + i * 104, { w: 244 })
        connect(d, n, doc, 'mention')
      }
  }
  return d
}
type Place = (y: number) => Item
type Branch = { place: Place; type: LineType }
function fork(d: Diagram, center: Item, left: Branch[], right: Branch[]) {
  // The anchor stays near the first screen even on branches with hundreds of leaves.
  const middle = Math.min(2, Math.max(left.length, right.length, 1) - 1) * 54 + 48
  center.y = middle - center.h / 2
  d.start = center.id
  function wire(branches: Branch[], before: boolean) {
    const top = Math.max(0, middle - 48 - 54 * (branches.length - 1))
    branches.forEach(({ place, type }, i) => {
      const node = place(top + i * 108)
      if (before) connect(d, node, center, type)
      else connect(d, center, node, type)
    })
  }
  wire(left, true)
  wire(right, false)
}
function localTask(net: Network, t: Task) {
  const d = diagram()
  const files = net.index?.linked.get(t.id)
  const center = task(d, t, 266, 0, {
    w: 230,
    h: 104,
    accent: true,
    action: undefined,
    cover: files?.outputs[0],
  })
  const left: Branch[] = [],
    right: Branch[] = []
  function addRelation(r: Relation) {
    const before = r.side === 'left'
    const title = r.label + (r.files.length ? ' · ' + r.files.length + ' 份' : '')
    const opts: Partial<Item> = {
      id: r.kind + '/' + r.side + '/' + r.other.id,
      w: 208,
      meta: r.other.id,
      info: r.other.title,
      badge: title,
      cover: r.files[0],
    }
    const a = before ? left : right
    a.push({ type: r.kind, place: (y) => task(d, r.other, before ? 0 : 554, y, opts) })
  }
  const links = relations(net, t.id)
  const strong = links.filter((r) => r.kind === 'requires' || r.kind === 'parent')
  for (const r of strong) addRelation(r)
  const assignment = (name: string, part: string) => {
    const m = net.byRole.get(roleKey(name))
    if (!m) return
    left.push({
      type: 'role',
      place: (y) => role(d, m, 0, y + 10, { meta: part, w: 208, action: 'role' }),
    })
  }
  assignment(t.owner, '主责')
  if (t.reviewer !== t.owner) assignment(t.reviewer, '复核')
  const step = currentStep(t)
  if (step)
    right.push({
      type: 'order',
      place: (y) =>
        add(
          d,
          'step',
          { type: 'step', id: t.id, step: step.id },
          step.title,
          '工序 ' + t.completed + '/' + t.total,
          554,
          y,
          208,
          92,
          { status: stageState(t, step), action: 'flow', info: step.note }
        ),
    })
  const groups = new Map<string, Asset[]>()
  for (const a of files?.outputs ?? []) {
    if (!groups.has(a.kind)) groups.set(a.kind, [])
    groups.get(a.kind)!.push(a)
  }
  for (const [kind, list] of groups)
    right.push({
      type: 'output',
      place: (y) =>
        add(
          d,
          'files',
          { type: 'files', id: t.id, kind },
          kind + ' · ' + list.length + ' 份',
          '任务产物',
          554,
          y + 6,
          208,
          80,
          { cover: list[0], info: list[0].title }
        ),
    })
  if (!groups.size && t.changes)
    right.push({
      type: 'output',
      place: (y) =>
        add(
          d,
          'files',
          { type: 'files', id: t.id },
          '交付说明',
          t.state === 'done' ? '已完成' : '任务产物',
          554,
          y + 6,
          208,
          80
        ),
    })
  for (const r of links) if (r.kind === 'use') addRelation(r)
  for (const m of net.roles) {
    if (m.name === t.owner || m.name === t.reviewer) continue
    const row = m.rows.find((r) => r.task.id === t.id)
    if (row)
      assignment(m.name, row.focus?.state === 'active' ? '当前工序' : row.label || '参与岗位')
  }
  for (const r of links) if (r.kind === 'share' || r.kind === 'mention') addRelation(r)
  for (const n of (net.attachedNotes.get(t.id) ?? [])
    .slice()
    .sort(
      (a, b) => Number(b.kind === 'decision') - Number(a.kind === 'decision') || b.at - a.at
    ))
    left.push({ type: 'mention', place: (y) => note(d, n, 0, y) })
  fork(d, center, left, right)
  return d
}
function localRecord(net: Network, n: ProjectNote) {
  const d = diagram()
  const doc = note(d, n, 266, 0, { w: 230, h: 96, accent: true, action: undefined })
  const left: Branch[] = [],
    right: Branch[] = []
  for (const other of net.notes) {
    if (other.id === n.id) continue
    if (n.links.includes(other.id))
      left.push({ type: 'mention', place: (y) => note(d, other, 0, y, { badge: '关联记录' }) })
    else if (other.links.includes(n.id))
      right.push({
        type: 'mention',
        place: (y) => note(d, other, 554, y, { badge: '提及此记录' }),
      })
  }
  for (const t of net.tasks)
    if (net.attachedNotes.get(t.id)?.some((a) => a.id === n.id))
      right.push({ type: 'mention', place: (y) => task(d, t, 554, y, { w: 208 }) })
  fork(d, doc, left, right)
  return d
}
function chain(net: Network, t: Task) {
  const d = diagram()
  let previous: Item | undefined
  const active = currentStep(t)
  d.start = active ? stableKey({ type: 'step', id: t.id, step: active.id }) : 'project'
  const files = net.index?.linked.get(t.id)
  t.stages.forEach((s, i) => {
    const y = i * 138
    const state = stageState(t, s)
    const node = add(
      d,
      'step',
      { type: 'step', id: t.id, step: s.id },
      s.title,
      '工序 ' + (i + 1) + (s.optional ? ' · 可选' : ''),
      230,
      y,
      260,
      92,
      { status: state, ordinal: i + 1, accent: active === s, info: s.note }
    )
    if (previous) {
      const last = t.stages[i - 1]
      const handoff = last.role && s.role && last.role !== s.role
      connect(d, previous, node, 'order', {
        vertical: true,
        hot: !muted(t) && ['done', 'skipped'].includes(last.state),
        label: handoff ? '交接' : undefined,
      })
    }
    previous = node
    const owner = net.byRole.get(roleKey(s.role))
    if (owner)
      connect(
        d,
        role(d, owner, 0, y + 9, { id: 'owner/' + s.id, meta: '负责岗位', action: 'role' }),
        node,
        'role'
      )
    const items = files?.steps.get(s.id)
    if (items?.length) {
      const kinds = Array.from(new Set(items.map((a) => a.kind)))
      const file = add(
        d,
        'files',
        { type: 'files', id: t.id, step: s.id },
        kinds.join(' · '),
        items.length + ' 份关联文件',
        548,
        y + 6,
        202,
        80,
        { cover: items[0] }
      )
      connect(d, node, file, 'output')
    }
  })
  return d
}
export function layout(
  net: Network,
  area: Area,
  mode: Mode,
  expanded: Set<string>,
  project: string
) {
  if (area.type === 'map' && net.tasks.length) return topology(net, area.weak)
  else if (area.type === 'map') return overview(net, mode, expanded, project)
  else if (area.type === 'note') {
    const n = net.byNote.get(area.id)
    if (n) return localRecord(net, n)
  } else if (area.type !== 'tree') {
    const t = net.byId.get(area.id)
    if (t) return area.type === 'flow' && t.stages.length ? chain(net, t) : localTask(net, t)
  }
  return overview(net, mode, expanded, project)
}

// Each task appears once on the project-wide map. Undirected evidence is opt-in.
// If several kinds apply to one pair, retain the strongest direction on the map.
// The individual task view always lists the separate pieces of evidence.
function topology(net: Network, weak: boolean): Diagram {
  const d = diagram()
  d.map = true
  const w = 218,
    h = 88
  const rank = { requires: 6, parent: 5, use: 4, share: 2, mention: 1 }
  type Arc = { source: string; target: string; type: Relation['kind'] }
  const arcs = new Map<string, Arc>()
  const score = new Map<string, number>()
  for (const t of net.tasks)
    for (const r of relations(net, t.id)) {
      if (r.side !== 'right') continue
      const type = r.kind
      const both = type === 'share' || type === 'mention'
      if (both && !weak) continue
      const source = t.id,
        target = r.other.id
      const key = JSON.stringify([source, target].sort())
      const earlier = arcs.get(key)
      if (!earlier || rank[type] > rank[earlier.type]) arcs.set(key, { source, target, type })
      else if (!both && earlier.type === type && earlier.source !== source)
        arcs.set(key + '|back', { source, target, type })
    }
  const g = new graphlib.Graph()
  g.setGraph({ rankdir: 'LR', ranksep: 74, nodesep: 32, edgesep: 14, ranker: 'tight-tree' })
  const linked = new Set<string>()
  for (const a of arcs.values()) {
    linked.add(a.source)
    linked.add(a.target)
    for (const id of [a.source, a.target]) score.set(id, (score.get(id) ?? 0) + rank[a.type])
  }
  const taskNode = (t: Task, x: number, y: number) =>
    task(d, t, x, y, { w, h, cover: net.index?.linked.get(t.id)?.outputs[0] })
  // Internal graph labels use a prefix even for unusual IDs such as "constructor".
  for (const t of net.tasks)
    if (linked.has(t.id)) g.setNode('task/' + t.id, { width: w, height: h })
  for (const a of arcs.values())
    g.setEdge('task/' + a.source, 'task/' + a.target, { weight: rank[a.type] })
  let bottom = 0
  if (g.nodeCount()) {
    position(g)
    for (const t of net.tasks)
      if (linked.has(t.id)) {
        const n = g.node('task/' + t.id)
        const node = taskNode(t, n.x - w / 2, n.y - h / 2)
        bottom = Math.max(bottom, node.y + h + 90)
      }
    for (const a of arcs.values()) {
      const source = 'task/' + a.source,
        target = 'task/' + a.target
      const via = g.edge(source, target).points.slice(1, -1)
      d.lines.push({ source, target, type: a.type, via })
    }
  }
  // Unlinked tasks remain individually accessible without inventing links to a hub.
  net.tasks
    .filter((t) => !linked.has(t.id))
    .forEach((t, i) => taskNode(t, (i % 3) * (w + 35), bottom + Math.floor(i / 3) * (h + 28)))
  // Prefer a well-connected task with visible neighbours on the first screen.
  for (const link of arcs.values()) {
    const a = g.node('task/' + link.source),
      b = g.node('task/' + link.target)
    if (Math.abs(a.x - b.x) > w + 84 || Math.abs(a.y - b.y) > 310) continue
    for (const id of [link.source, link.target])
      score.set(id, (score.get(id) ?? 0) + rank[link.type] * 3)
  }
  const seed = net.tasks
    .slice()
    .sort((a, b) => (score.get(b.id) ?? 0) - (score.get(a.id) ?? 0))[0]
  d.start = 'task/' + seed.id
  return d
}
