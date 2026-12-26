import { strict as assert } from 'node:assert'
import {
  versionLabel,
  derive,
  taskTone,
  progressState,
  inFilter,
  percent,
  timeSince,
  searchMatch,
} from '../web/src/model.ts'
import { indexLibrary, filterFiles, fileQuery } from '../web/src/features/library/data.ts'

const task = (id, state = 'active', data = {}) => ({
  id,
  title: '任务 ' + id,
  state,
  owner: '主责甲',
  reviewer: '',
  goal: '解决目标',
  changes: '',
  risk: '',
  reason: '',
  verdict: '',
  milestone: '',
  updated: 1,
  history: [],
  reports: [],
  assigned: [],
  stages: [],
  events: [],
  accept: [],
  ...data,
})
const flow = (state, at = 20) => ({
  id: 'step',
  title: '检查',
  role: '复核乙',
  state,
  at,
  note: '内容',
})
const event = (agent, at, phase = 'working', role = '团队') => ({
  agent,
  at,
  phase,
  role,
  text: '回报 ' + at,
})
const data = {
  id: 'a',
  version: '',
  round: '',
  roundState: '',
  warnings: [],
  tasks: [
    task('AAA', 'active', {
      reports: [event('dev', 34), event('dev', 32, 'working', '编程')],
      stages: [flow('done'), flow('skipped'), flow('active')],
    }),
    task('BBB', 'review', { reports: [event('dev', 44, 'review'), event('other', 41)] }),
    task('CCC', 'active', {
      reports: [event('dev', 54), event('dev', 53)],
      stages: [flow('blocked')],
    }),
    task('DDD', 'cancelled', { stages: [flow('active')], reports: [event('cancelled', 33)] }),
    task('EEE', 'done', { stages: [flow('done')], reports: [event('closed', 30, 'done')] }),
    task('FFF', 'blocked', { stages: [flow('blocked')] }),
    task('GGG', 'active', {
      stages: [flow('blocked')],
      history: [{ action: 'resume', at: 25 }],
      reports: [event('prior', 22)],
    }),
    task('HHH', 'queued', {
      assigned: [{ agent: 'reserved', role: '主责甲', part: '主责', report: '准备中' }],
    }),
    task('III', 'active', {
      reports: [event('', 50)],
      assigned: [{ role: '支援', agent: '', part: '参与', report: '' }],
    }),
    task('JJJ', 'review', { stages: [flow('blocked')], reports: [event('done', 30, 'done')] }),
  ],
}
assert.equal(versionLabel('0.6.0'), 'v0.6.0')
assert.equal(versionLabel('v2'), 'v2')
assert.equal(versionLabel('Spring V2'), 'Spring V2')
assert.equal(versionLabel(), '')
const result = derive(data)
const sample = (id) => result.tasks.find((t) => t.id === id)
assert.equal(taskTone(sample('CCC')), 'blocked')
assert.equal(taskTone(sample('FFF')), 'suspended')
assert.equal(taskTone(sample('GGG')), 'active')
assert.equal(progressState(sample('GGG'), sample('GGG').step), 'paused')
assert.equal(progressState(sample('FFF'), sample('FFF').step), 'suspended')
assert.equal(taskTone(sample('JJJ')), 'blocked')
assert.deepEqual(result.stats, {
  total: 9,
  active: 4,
  done: 1,
  review: 2,
  stuck: 3,
  blocked: 2,
  suspended: 1,
  attention: 4,
  stepped: 6,
  steps: 7,
  complete: 2,
  cancelled: 1,
})
assert.deepEqual(
  result.members.find((m) => m.name === 'dev').rows.map((r) => r.task.id),
  ['CCC', 'BBB', 'AAA']
)
assert.equal(result.members.find((m) => m.name === 'dev').open.length, 3)
assert.ok(!result.members.some((m) => m.name === '' || m.name === 'cancelled'))
assert.deepEqual(
  result.roles
    .find((m) => m.name === '团队')
    .rows.map((r) => r.task.id)
    .sort(),
  ['AAA', 'BBB', 'CCC', 'EEE', 'GGG', 'III', 'JJJ']
)
assert.equal(result.roles.find((m) => m.name === '支援').open.length, 0)
assert.equal(result.roles.find((m) => m.name === '编程').rows.length, 1)
assert.equal(result.members.find((m) => m.name === 'prior').rows.length, 1)
for (const name of ['closed', 'done', 'prior', 'reserved'])
  assert.equal(result.members.find((m) => m.name === name).open.length, 0)
const byId = (id) => result.tasks.find((t) => t.id === id)
assert.equal(byId('GGG').stuck, false)
assert.equal(byId('GGG').step.state, 'blocked')
assert.ok(!byId('GGG').detail.includes('回报'))
assert.ok(inFilter(byId('CCC'), 'stuck') && inFilter(byId('CCC'), 'active'))
assert.equal(result.tasks.filter((t) => inFilter(t, 'attention')).length, 4)
assert.equal(result.tasks.filter((t) => inFilter(t, 'valid')).length, 9)
assert.ok(searchMatch('dEv 回报 32 aaa', byId('AAA').search))
assert.ok(!searchMatch('dev 回报 xxx', byId('AAA').search))
assert.equal(percent(2, 3), 66.7)
assert.equal(percent(0, 0), 0)
assert.equal(timeSince(1, 1000), '刚刚')
assert.equal(timeSince(1, 60001), '1 分钟前')
assert.equal(derive({ ...data, tasks: [] }).stats.total, 0)
const example = derive({
  ...data,
  roles: [
    { name: '待命', mission: '演出' },
    { name: '团队', mission: '分工' },
  ],
  iterations: [
    { id: 'A', tasks: ['AAA'] },
    { id: 'B', tasks: ['BBB'] },
  ],
  tasks: [
    task('AAA', 'active', {
      reports: [event('one', 62, 'done'), event('two', 60), event('two', 58)],
    }),
    task('BBB', 'done'),
  ],
})
const pendingRole = example.roles.find((r) => r.name === '待命')
assert.equal(pendingRole.profile.mission, '演出')
assert.equal(pendingRole.open.length, 0)
const jointRole = example.roles.find((r) => r.name === '团队')
assert.equal(jointRole.open.length, 1)
assert.deepEqual(
  jointRole.rows[0].contributors.map((r) => r.agent),
  ['one', 'two']
)
const file = (id, tasks, kind, extra = {}) => ({
  id,
  tasks,
  kind,
  origins: tasks.map((task) => ({ task, source: 'stage', stage: '原画', step: 'art', at: 1 })),
  title: id,
  label: '',
  ...extra,
})
const files = [
  file('candidate', ['AAA'], '原画'),
  file('selected', ['AAA', 'BBB'], '原画', {
    label: '正式选稿',
    origins: [
      { task: 'AAA', source: 'submission' },
      { task: 'AAA', source: 'stage', step: 'art' },
      { task: 'BBB', source: 'stage', step: 'guide' },
    ],
  }),
  file('draft', [], '原画'),
  file('movie', ['BBB'], '视频'),
  file('source', ['BBB'], '模型', { preview: 'model' }),
  file('old', ['AAA'], '场景', { historical: true }),
  ...Array.from({ length: 1000 }, (_, i) => file('still-' + i, ['BBB'], '实机')),
]
const linked = indexLibrary(files, example)
const first = linked.linked.get('AAA'),
  second = linked.linked.get('BBB')
assert.equal(first.outputs[0].id, 'selected')
assert.deepEqual(
  first.submission.map((x) => x.id),
  ['selected']
)
assert.equal(first.steps.get('art').length, 3)
assert.equal(first.history[0].id, 'old')
assert.equal(second.reference[0].id, 'selected')
assert.equal(second.steps.get('guide')[0].id, 'selected')
assert.equal(filterFiles(second.outputs, { kind: '原画' }).length, 0)
assert.equal(filterFiles(first.outputs, { kind: '原画' }).length, 2)
assert.equal(second.outputs.length, 1002)
assert.equal(linked.loose[0].id, 'draft')
assert.equal(linked.loose.length, 1)
assert.ok(second.outputs.slice(0, 4).some((x) => x.id === 'movie'))
assert.equal(linked.rounds.filter((r) => r.tasks.includes('BBB'))[0].id, 'B')
assert.deepEqual(
  filterFiles(first.outputs, { kind: '原画', query: 'selected' }).map((x) => x.id),
  ['selected']
)
assert.equal(fileQuery({ search: 'aaa 构图' }, 'AAA 构图 卡面'), '卡面')
assert.equal(filterFiles(first.outputs, { kind: '原画', medium: '三视图' }).length, 0)
console.log(
  'Passed model checks for multi-job agents, roles, task deliverables, shared art, work files and versions'
)
