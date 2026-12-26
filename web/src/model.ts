export const versionLabel = (value = '') => (/^\d/.test(value) ? 'v' + value : value)

export type Project = { id: string; key: string; name: string }
export type State = 'queued' | 'active' | 'done' | 'review' | 'cancelled' | 'blocked'
export type Stage = {
  optional?: boolean
  id: string
  title: string
  role: string
  state: 'queued' | 'active' | 'blocked' | 'done' | 'skipped'
  note: string
  at: number
}
export type Phase = 'working' | 'done' | 'review' | 'paused' | 'waiting'
export type Report = { role: string; agent: string; phase: Phase; at: number; text: string }
export type History = { action: string; note: string; at: number }
export type StageChange = History & { id: string; title: string; role: string }
export type RawTask = {
  id: string
  title: string
  state: State
  owner: string
  reviewer: string
  goal: string
  changes: string
  risk: string
  reason: string
  verdict: string
  milestone: string
  updated: number
  history: History[]
  reports: Report[]
  assigned: { role: string; agent: string; part: string; report: string }[]
  stages: Stage[]
  events: StageChange[]
  accept: string[]
  submission?: { files: number; at: number }
}
export type RoleProfile = {
  id: string
  name: string
  group: string
  mission: string
  deliverables: string
  review: string
  aliases: string[]
}
export type Iteration = {
  id: string
  version: string
  title: string
  state: string
  goal: string
  outcome: string
  at: number
  tasks: string[]
  archived: boolean
}
export type ProjectNote = {
  id: string
  kind: string
  title: string
  state: string
  text: string
  area?: string
  source?: string
  body?: string
  reason?: string
  before?: string
  after?: string
  iteration: string
  archived: boolean
  at: number
  tasks: string[]
  links: string[]
}
export type TaskLink = { from: string; to: string; kind: 'requires' | 'parent' }
export type Snapshot = {
  notes?: ProjectNote[]
  links?: TaskLink[]
  id: string
  version: string
  round: string
  roundState: string
  tasks: RawTask[]
  warnings: string[]
  roles?: RoleProfile[]
  iterations?: Iteration[]
}
export type Packet = { projects: Project[]; data?: Snapshot; error?: string; id?: string }
export type Task = RawTask & {
  step?: Stage
  completed: number
  total: number
  progress: number
  live: boolean
  detail: string
  previous: number
  stuck: boolean
  search: string
}
export type Row = {
  task: Task
  report?: Report
  contributors: Report[]
  role: string
  roles: string[]
  at: number
  label: string
  note: string
  focus?: Stage
  prior: boolean
}
export type Member = {
  profile?: RoleProfile
  key: string
  name: string
  agent: string
  rows: Row[]
  open: Row[]
  latest: number
}
export type Filter = State | 'all' | 'attention' | 'steps' | 'stuck' | 'valid'
export type Page = 'home' | 'tasks' | 'team' | 'activity' | 'graph'
export type Route = {
  page: Page
  update?: string
  filter?: Filter
  member?: string
  byRole?: boolean
  job?: string
}
export type Navigate = (to: Route) => void
export type TaskTab = 'details' | 'outputs' | 'steps' | 'reports'
export type OutputFilter = { kind: string; medium?: string; query?: string }
export type Show = (id: string, tab?: TaskTab, filter?: OutputFilter) => void
export const states: Record<State, string> = {
  active: '进行中',
  review: '待复核',
  blocked: '已暂停',
  queued: '未开始',
  done: '已完成',
  cancelled: '已取消',
}
// The board's "blocked" task is an intentional pause. A blocked live
// stage is a separate intervention, including when the task is in review.
export function taskTone(t: Pick<Task, 'state' | 'stuck'>) {
  return t.state === 'blocked' ? 'suspended' : t.stuck ? 'blocked' : t.state
}

export function progressState(t: Task, s: Stage) {
  if ((s.state === 'active' || s.state === 'blocked') && t.state === 'blocked')
    return 'suspended'
  if (s.state === 'blocked' && (!t.stuck || s.at < t.previous)) return 'paused'
  return s.state
}

export const phaseTone: Record<Phase, string> = {
  working: 'active',
  review: 'review',
  waiting: 'queued',
  paused: 'suspended',
  done: 'done',
}

export const phases: Record<Phase, string> = {
  working: '处理中',
  review: '复核中',
  waiting: '等待中',
  paused: '已暂停',
  done: '分工完成',
}
export const stageState: Record<ReturnType<typeof progressState>, string> = {
  suspended: '已暂停',
  paused: '曾暂停',
  active: '进行中',
  blocked: '受阻',
  queued: '未开始',
  done: '已完成',
  skipped: '已跳过',
}
export const historyLabels: Record<string, string> = {
  new: '创建任务',
  create: '创建任务',
  start: '开始任务',
  block: '暂停任务',
  resume: '恢复任务',
  approve: '复核通过',
  review: '提交复核',
  cancel: '取消任务',
  rework: '退回修改',
  done: '完成任务',
  submit: '提交复核',
  reject: '退回修改',
}
export const eventLabels: Record<string, string> = {
  start: '开始',
  done: '完成',
  block: '受阻',
  resume: '恢复',
  skip: '跳过',
  assign: '改派',
  rework: '返工',
  reserve: '已登记预占',
  settle: '更新结算记录',
}
export function searchMatch(terms: string, value: string) {
  const text = value.toLowerCase()
  return terms
    .trim()
    .toLowerCase()
    .split(/\s+/)
    .every((term) => text.includes(term))
}
export function inFilter(t: Task, filter: Filter = 'all') {
  switch (filter) {
    case 'all':
      return true
    case 'valid':
      return t.state !== 'cancelled'
    case 'steps':
      return t.state !== 'cancelled' && t.total > 0
    case 'attention':
      return t.stuck || t.state === 'review'
    case 'stuck':
      return t.stuck
    default:
      return t.state === filter
  }
}

function enrich(t: RawTask): Task {
  const scope = t.stages.filter((s) => s.state !== 'skipped')
  const completed = scope.filter((s) => s.state === 'done').length
  const total = scope.length
  const live = t.state === 'review' || t.state === 'active'
  const previous =
    t.history.findLast((h) => h.action === 'resume' || h.action === 'rework')?.at ?? 0
  const step =
    t.state === 'done' || t.state === 'cancelled'
      ? undefined
      : (scope.find((s) => s.state === 'blocked') ??
        scope.find((s) => s.state === 'active') ??
        scope.find((s) => s.state !== 'done' && s.state !== 'blocked'))
  // A later restart can retire an earlier blocker. Keep its exact state in the step
  // ledger, but don't revive an old pause as a new request for intervention.
  const stuck =
    t.state === 'blocked' || (live && step?.state === 'blocked' && step.at >= previous)
  const report = t.reports.find((r) => r.at >= previous)
  let detail = t.goal
  if (t.state === 'done') detail = t.changes || t.verdict || t.goal
  else if (t.state === 'review') detail = t.changes || report?.text || t.goal
  else if (t.state === 'cancelled' || t.state === 'blocked')
    detail = t.reason || step?.note || t.goal
  else if (step?.state === 'blocked')
    detail = stuck ? '受阻 · ' + step.title : report?.text || '已恢复 · 等待工序更新'
  else if (step && step.state === 'active') detail = step.title
  else if (report?.text) detail = report.text
  else if (step) detail = '下一步 · ' + step.title
  const search = [
    t.id,
    t.title,
    t.owner,
    t.reviewer,
    t.milestone,
    t.goal,
    t.changes,
    t.reason,
    t.risk,
    detail,
    ...t.reports.flatMap((r) => [r.agent, r.role, r.text]),
    ...t.assigned.flatMap((a) => [a.agent, a.role, a.report]),
    ...t.accept,
    ...t.stages.flatMap((s) => [s.title, s.role, s.note]),
  ]
    .join(' ')
    .toLowerCase()
  return {
    ...t,
    total,
    completed,
    step,
    progress: total ? completed / total : -1,
    live,
    previous,
    stuck,
    detail,
    search,
  }
}

// A role and a named agent are different entities. Each task appears once per member.
// Historical reports stay accessible, but do not become new assignments after a restart.
export function groupMembers(
  tasks: Task[],
  byRole = false,
  roster: RoleProfile[] = []
): Member[] {
  const groups = new Map<string, Map<string, Row>>()
  const profiles = new Map(roster.map((role) => ['r:' + role.name, role]))
  for (const key of profiles.keys()) groups.set(key, new Map())
  for (const task of tasks) {
    if (task.state === 'cancelled') continue
    const add = (agent: string, role: string, label: string, note: string, report?: Report) => {
      const name = byRole ? role : agent
      if (!name) return
      const key = (byRole ? 'r:' : 'a:') + name
      let entries = groups.get(key)
      if (!entries) {
        entries = new Map()
        groups.set(key, entries)
      }
      const prior = entries.get(task.id)
      const roles = Array.from(new Set([...(prior?.roles ?? []), role].filter(Boolean)))
      const contributors = prior?.contributors ?? []
      if (byRole && report && !contributors.some((r) => r.agent === report.agent))
        contributors.push(report)
      if (prior && (!report || (prior.report && prior.report.at >= report.at))) {
        prior.roles = roles
        if (label === '主责') prior.label = label
        if (note && !prior.note) prior.note = note
        return
      }
      const focus = byRole && role === task.step?.role ? task.step : undefined
      const at = Math.max(report?.at ?? 0, focus?.at ?? 0)
      entries.set(task.id, {
        task,
        role: role || agent,
        roles,
        report,
        contributors,
        label: prior?.label ?? label,
        at,
        focus,
        note: note || prior?.note || '',
        prior: !!report && report.at < task.previous,
      })
    }
    for (const a of task.assigned) add(a.agent, a.role, a.part, a.report)
    for (const r of task.reports)
      add(r.agent, r.role, r.role === task.owner ? '主责' : '协作', '', r)
  }
  const members: Member[] = []
  for (const [key, entries] of groups) {
    const rows = Array.from(entries.values()).sort(
      (a, b) => b.at - a.at || b.task.updated - a.task.updated
    )
    const open = rows.filter((r) => {
      if (!r.task.live) return false
      if (
        byRole &&
        (r.label === '主责' ||
          r.focus?.state === 'active' ||
          (r.task.state === 'review' && r.label === '复核'))
      )
        return true
      if (byRole && r.report)
        return r.contributors.some(
          (a) => a.at >= r.task.previous && a.phase !== 'done' && a.phase !== 'paused'
        )
      if (r.report) return !r.prior && r.report.phase !== 'done' && r.report.phase !== 'paused'
      return !byRole || !!r.note
    })
    const latest = (open[0] ?? rows[0])?.at ?? 0
    const name = key.slice(2)
    members.push({
      key,
      profile: profiles.get(key),
      agent: byRole ? '' : name,
      name,
      rows,
      open,
      latest,
    })
  }
  return members.sort(
    (a, b) =>
      Number(!!b.open.length) - Number(!!a.open.length) ||
      b.latest - a.latest ||
      a.name.localeCompare(b.name, 'zh-CN')
  )
}
export function derive(data: Snapshot) {
  const tasks = data.tasks
    .map(enrich)
    .sort((a, b) => b.updated - a.updated || a.id.localeCompare(b.id))
  const valid = tasks.filter((t) => inFilter(t, 'valid'))
  const open = valid.filter((t) => t.live)
  const stats = {
    total: valid.length,
    done: valid.filter((t) => t.state === 'done').length,
    active: valid.filter((t) => t.state === 'active').length,
    review: valid.filter((t) => t.state === 'review').length,
    stuck: valid.filter((t) => t.stuck).length,
    blocked: valid.filter((t) => taskTone(t) === 'blocked').length,
    suspended: valid.filter((t) => t.state === 'blocked').length,
    attention: valid.filter((t) => inFilter(t, 'attention')).length,
    cancelled: tasks.length - valid.length,
    steps: valid.reduce((x, t) => x + t.total, 0),
    stepped: valid.filter((t) => t.total > 0).length,
    complete: valid.reduce((x, t) => x + t.completed, 0),
  }
  const members = groupMembers(tasks),
    roles = groupMembers(tasks, true, data.roles)
  return { snapshot: data, tasks, valid, open, stats, members, roles }
}
export type Model = ReturnType<typeof derive>
export const percent = (done: number, total: number) =>
  total ? Math.round((done / total) * 1000) / 10 : 0

export function stamp(at: number, full = false) {
  if (!at) return '暂无记录'
  const d = new Date(at)
  const digit = (n: number) => String(n).padStart(2, '0')
  return (
    (full ? d.getFullYear() + '-' : '') +
    digit(d.getMonth() + 1) +
    '-' +
    digit(d.getDate()) +
    ' ' +
    digit(d.getHours()) +
    ':' +
    digit(d.getMinutes())
  )
}
export function timeSince(at: number, now = Date.now()) {
  if (!at) return '暂无回报'
  const m = Math.floor((now - at) / 60000)
  if (m < 0) return stamp(at)
  if (!m) return '刚刚'
  if (m < 60) return m + ' 分钟前'
  if (m < 1440) return Math.floor(m / 60) + ' 小时前'
  if (m < 10080) return Math.floor(m / 1440) + ' 天前'
  return stamp(at).split(' ')[0]
}
