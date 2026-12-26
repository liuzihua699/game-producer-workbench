/* Offline UI test data used only by tests/browser.cjs --sample. */
const now = Date.now()
const sample = { id: 'test-a', key: 'T', name: '测试项目' }
const tasks = Array.from({ length: 42 }, (_, index) => {
  const id = 'T-' + String(index + 1).padStart(3, '0')
  const state = [
    'active',
    'active',
    'active',
    'blocked',
    'review',
    'done',
    'queued',
    'cancelled',
  ][index % 8]
  const agent = [
    'test_one',
    'test_two',
    'test_three',
    'test_four',
    'test_five',
    'test_six',
    'test_seven',
  ][index % 7]
  const owner = ['制作', '设计', '创作', '检验'][index % 4]
  const updated = now - index * 60000
  const stages = ['制作', '确认', '交付'].map((title, i) => ({
    title,
    role: owner,
    id: 's' + i,
    note: '工序内容',
    at: updated,
    state:
      state === 'done'
        ? 'done'
        : state === 'queued'
          ? 'queued'
          : i === 0
            ? 'done'
            : i === 2
              ? 'skipped'
              : state === 'blocked'
                ? 'blocked'
                : 'active',
  }))
  return {
    id,
    title: '核对内容 ' + (index + 1),
    state,
    owner,
    reviewer: '',
    goal: '测试工序',
    changes: '',
    risk: '',
    reason: '',
    verdict: '',
    milestone: '',
    updated,
    history: [{ action: 'new', at: updated - 500, note: '' }],
    reports: [
      {
        agent,
        role: owner,
        text: '对照记录，核实工作进展。',
        at: updated,
        phase: state === 'done' ? 'done' : 'working',
      },
    ],
    assigned: [{ agent, role: owner, part: '主责', report: '' }],
    stages,
    events: stages.map(({ id, title, role, at, note }) => ({
      id,
      title,
      role,
      at,
      note,
      action: 'start',
    })),
    accept: ['逐项复核'],
  }
})
module.exports = {
  projects: [sample],
  data: {
    id: sample.id,
    version: '1.0',
    round: '工作安排',
    roundState: '进行中',
    tasks,
    warnings: [],
  },
}
