import { strict as assert } from 'node:assert'
import { readFileSync } from 'node:fs'
import { derive } from '../web/src/model.ts'
import { indexLibrary } from '../web/src/features/library/data.ts'
import {
  network,
  relations,
  downstream,
  selectedFiles,
  affectedStages,
  initial,
  mentions,
  stableKey,
} from '../web/src/features/graph/network.ts'
import { layout } from '../web/src/features/graph/layouts.ts'
import sample from './sample.cjs'

let diagrams = 0
function check(net, area, mode = 'roles', keys = []) {
  const d = layout(net, area, mode, new Set(keys), '测试项目')
  const ids = new Set(d.items.map((n) => n.id))
  assert.equal(ids.size, d.items.length, 'each node in a layout has a separate ID')
  assert.ok(ids.has(d.start))
  const positions = d.items.slice().sort((a, b) => a.y - b.y)
  for (const [i, n] of positions.entries()) {
    assert.ok(
      Number.isFinite(n.x) && Number.isFinite(n.y) && n.w > 0 && n.h > 0 && n.x + n.w <= d.width
    )
    for (let j = i + 1; j < positions.length && positions[j].y < n.y + n.h; j++) {
      const o = positions[j]
      assert.ok(n.x + n.w <= o.x || o.x + o.w <= n.x, 'overlap ' + n.id + ' and ' + o.id)
    }
  }
  for (const e of d.lines) {
    assert.ok(ids.has(e.source) && ids.has(e.target) && e.source !== e.target)
    assert.ok(!e.via || e.via.every((p) => Number.isFinite(p.x) && Number.isFinite(p.y)))
  }
  diagrams++
  return d
}
function verify(net) {
  const tree = { type: 'tree' }
  for (const mode of ['roles', 'tasks']) {
    check(net, tree, mode, [stableKey(initial(net, mode))])
    const base = check(net, tree, mode)
    const keys = base.items.filter((n) => n.expand != null).map((n) => n.id)
    const expanded = check(net, tree, mode, keys.concat(keys.map((k) => k + '/more')))
    if (mode === 'tasks')
      assert.equal(expanded.items.filter((n) => n.icon === 'task').length, net.tasks.length)
  }
  for (const t of net.tasks) {
    check(net, { type: 'task', id: t.id })
    if (t.stages.length) check(net, { type: 'flow', id: t.id })
  }
  for (const n of net.notes) check(net, { type: 'note', id: n.id })
  for (const weak of [false, true]) {
    const map = check(net, { type: 'map', weak }, 'tasks')
    assert.deepEqual(
      new Set(map.items.filter((n) => n.icon === 'task').map((n) => n.pick.id)),
      new Set(net.byId.keys())
    )
  }
}
const tasks = structuredClone(sample.data.tasks.slice(0, 11))
const ids = tasks.map((t) => t.id)
const [a, b, c, d, e, f, g, h, i, j, k] = ids
for (const [n, t] of tasks.entries()) {
  t.state =
    n < 3 ? 'active' : n === 3 ? 'blocked' : n === 5 ? 'done' : n === 7 ? 'cancelled' : 'queued'
  t.owner = n < 3 ? '概念设计' : '制作'
  t.assigned = [{ role: t.owner, part: '主责', agent: 'crew', report: '' }]
  t.reports = []
  t.goal = ''
  t.reviewer = ''
  t.stages = []
}
const stage = (id, role, state, optional = false) => ({
  id,
  title: id,
  role,
  state,
  optional,
  note: '记录',
  at: 5,
})
tasks[3].stages = [
  stage('plan', '制作', 'done'),
  stage('make', '模型', 'blocked'),
  stage('qc', '核验', 'queued', true),
  stage('pack', '交付', 'queued'),
]
tasks[3].assigned.push({ role: '模型', part: '参与', agent: '' })
tasks[3].reviewer = '核验'
tasks[0].goal = '参照 DEC-1 与 T-002、003。外部 OTHER-001，文件 abcT-009.png。'
tasks[0].assigned.push({ role: '概念设计', part: '协作', agent: 'second' })
const role = (name) => ({
  name,
  id: name,
  mission: '职责',
  group: '组',
  review: '',
  deliverables: '',
  aliases: [],
})
const link = (from, to, kind = 'requires') => ({ from, to, kind })
const snapshot = {
  ...sample.data,
  tasks,
  roles: ['概念设计', '制作', '模型', '核验', '交付', '待命'].map(role),
  links: [
    link(d, e),
    link(e, g),
    link(g, d),
    link(e, f),
    link(f, k),
    link(g, h),
    link(h, i),
    link(a, d, 'parent'),
    link(a, a),
    link(b, 'UNKNOWN'),
  ],
  notes: [
    {
      id: 'DEC-1',
      kind: 'decision',
      state: 'approved',
      title: '正式决定',
      tasks: [d],
      links: ['DIS-1'],
    },
    { id: 'DIS-1', kind: 'discussion', title: '提案', tasks: [], links: [] },
  ],
  iterations: [
    { id: 'V1', tasks: [a, b, c, d] },
    { id: 'V2', tasks: [e, f, g] },
  ],
}
const origin = (task, source = 'stage', step = '') => ({ task, source, step, stage: step })
function art(id, origins, historical = false) {
  return {
    id,
    kind: '原画',
    medium: '角色立绘',
    label: '正式选稿',
    title: id,
    historical,
    origins,
    tasks: origins.map((o) => o.task),
  }
}
const approved = art('approved', [
  origin(a, 'submission'),
  origin(d, 'stage', 'plan'),
  origin(d, 'stage', 'make'),
])
const shared = art('shared', [origin(e), origin(i)])
const historical = art('former', [origin(a, 'submission'), origin(k)], true)
const media = art('media', [origin(c, 'media'), origin(j)])
const model = derive(snapshot)
const index = indexLibrary([approved, shared, historical, media, art('loose', [])], model)
const net = network(model, '', index)
assert.equal(net.byRole.get('r:概念设计').open.length, 3)
assert.equal(net.byRole.get('r:待命').rows.length, 0)
assert.deepEqual(initial(net, 'roles'), { type: 'role', key: 'r:概念设计' })
const root = check(net, { type: 'tree' }, 'roles', ['role/r:概念设计'])
assert.deepEqual(
  new Set(root.items.filter((n) => n.icon === 'task').map((n) => n.pick.id)),
  new Set([a, b, c])
)
const local = check(net, { type: 'task', id: d })
assert.ok(
  local.lines.some(
    (r) => r.type === 'parent' && r.source.endsWith(a) && r.target === 'task/' + d
  )
)
assert.ok(
  local.lines.some(
    (r) => r.type === 'requires' && r.source === 'task/' + d && r.target.endsWith(e)
  )
)
assert.ok(
  local.lines.some(
    (r) => r.type === 'requires' && r.source.endsWith(g) && r.target === 'task/' + d
  )
)
assert.ok(
  local.lines.some((r) => r.type === 'use' && r.source.endsWith(a) && r.target === 'task/' + d)
)
assert.deepEqual([...mentions(tasks[0].goal, new Set(ids))], [b, c])
assert.deepEqual(
  net.attachedNotes.get(a).map((n) => n.id),
  ['DEC-1']
)
assert.ok(
  relations(net, a).some(
    (r) => r.kind === 'use' && r.side === 'right' && r.other.id === d && r.files.length === 1
  )
)
assert.ok(relations(net, i).some((r) => r.kind === 'share' && r.other.id === e))
assert.ok(
  relations(net, j).some((r) => r.kind === 'use' && r.side === 'left' && r.other.id === c)
)
assert.ok(!relations(net, a).some((r) => r.other.id === k))
assert.ok(!relations(net, d).some((r) => r.other.id === d))
assert.deepEqual(
  downstream(net, d).map((t) => t.id),
  [e, g]
)
assert.deepEqual(downstream(net, a), [])
assert.deepEqual(
  affectedStages(net.byId.get(d)).map((s) => s.id),
  ['qc', 'pack']
)
assert.deepEqual(selectedFiles(net, { type: 'files', id: d }), [])
assert.deepEqual(selectedFiles(net, { type: 'files', id: d, step: 'make' }), [approved])
assert.deepEqual(selectedFiles(net, { type: 'shared', id: a, other: d }), [approved])
assert.deepEqual(selectedFiles(net, { type: 'files', id: a, kind: '原画' }), [approved])
assert.deepEqual(index.linked.get(a).history, [historical])
assert.deepEqual(selectedFiles(net, { type: 'files', id: a, file: 'approved' }), [approved])
const chain = check(net, { type: 'flow', id: d })
assert.equal(chain.lines.filter((l) => l.vertical && l.label === '交接').length, 3)
assert.equal(chain.items.find((n) => n.id === chain.start).status, 'suspended')
assert.ok(chain.items.some((n) => n.meta.includes('可选')))
const strong = check(net, { type: 'map', weak: false })
assert.ok(!strong.lines.some((l) => l.type === 'share' || l.type === 'mention'))
assert.deepEqual(
  strong.lines.filter((l) => l.type === 'use').map((r) => [r.source, r.target]),
  [['task/' + c, 'task/' + j]]
)
assert.deepEqual(
  strong.lines
    .filter((l) => l.source === 'task/' + a && l.target === 'task/' + d)
    .map((l) => l.type),
  ['parent']
)
const all = check(net, { type: 'map', weak: true })
assert.equal(all.lines.filter((l) => l.type === 'share').length, 1)
assert.equal(all.lines.filter((l) => l.type === 'mention').length, 2)
assert.deepEqual(
  network(model, 'V2', index).tasks.map((t) => t.id),
  [e, f, g]
)
assert.deepEqual(
  network(model, 'none', index).tasks.map((t) => t.id),
  [h, i, j, k]
)
assert.ok(!relations(network(model, 'V1', index), d).some((r) => [g, e].includes(r.other.id)))
for (const round of ['', 'V1', 'V2', 'none']) verify(network(model, round, index))
verify(network(derive({ ...sample.data, tasks: [] }), ''))
verify(network(derive(sample.data), ''))
if (process.argv[2]) {
  const user = JSON.parse(readFileSync(process.argv[2], 'utf8')).data
  const real = derive(user)
  verify(network(real, ''))
  for (const it of user.iterations ?? []) verify(network(real, it.id))
}
console.log(
  'PASS graph models, scope, real handoffs, optional steps, cycles, provenance,',
  diagrams,
  'layouts'
)
