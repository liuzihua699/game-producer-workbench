import { useMemo, useState } from 'react'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Tabs, TabsList, TabsTrigger } from '@/components/ui/tabs'
import { Blank, PageTitle } from '@/components/progress'
import {
  eventLabels,
  historyLabels,
  phases,
  phaseTone,
  searchMatch,
  stamp,
  type Show,
  type Task,
} from '@/model'

const actionTone: Record<string, string> = {
  start: 'active',
  resume: 'active',
  approve: 'done',
  done: 'done',
  review: 'review',
  submit: 'review',
  rework: 'review',
  reject: 'review',
}
type Log = {
  tone: string
  at: number
  type: '任务' | '工序' | '回报'
  task: Task
  action: string
  actor: string
  note: string
}
function timeline(tasks: Task[]) {
  const log: Log[] = []
  for (const task of tasks) {
    for (const h of task.history)
      log.push({
        task,
        type: '任务',
        at: h.at,
        tone: h.action === 'block' ? 'suspended' : (actionTone[h.action] ?? 'muted'),
        action: historyLabels[h.action] ?? h.action,
        actor: '',
        note: h.note,
      })
    for (const s of task.events)
      log.push({
        task,
        type: '工序',
        at: s.at,
        tone: s.action === 'block' ? 'blocked' : (actionTone[s.action] ?? 'muted'),
        action: (eventLabels[s.action] ?? s.action) + ' · ' + s.title,
        actor: s.role,
        note: s.note,
      })
    for (const r of task.reports)
      log.push({
        task,
        type: '回报',
        at: r.at,
        tone: phaseTone[r.phase],
        action: phases[r.phase] ?? '进度回报',
        actor: [r.agent, r.role].filter(Boolean).join(' · '),
        note: r.text,
      })
  }
  return log.sort((a, b) => b.at - a.at)
}

export function Activity({ tasks, show }: { tasks: Task[]; show: Show }) {
  const [search, setSearch] = useState('')
  const [filter, setFilter] = useState('全部')
  const [limit, setLimit] = useState(40)
  const logs = useMemo(() => timeline(tasks), [tasks])
  const items = useMemo(
    () =>
      logs.filter(
        (l) =>
          (filter === '全部' || l.type === filter) &&
          (!search ||
            searchMatch(
              search,
              [l.task.id, l.task.title, l.actor, l.task.owner, l.action, l.note].join(' ')
            ))
      ),
    [logs, search, filter]
  )
  return (
    <>
      <PageTitle title='进度记录' />
      <div className='mb-5 flex flex-wrap items-center justify-between gap-3'>
        <Tabs
          value={filter}
          onValueChange={(v) => {
            setFilter(v)
            setLimit(40)
          }}
        >
          <TabsList aria-label='记录类型'>
            {['全部', '回报', '工序', '任务'].map((tab) => (
              <TabsTrigger className='px-4' key={tab} value={tab}>
                {tab}
              </TabsTrigger>
            ))}
          </TabsList>
        </Tabs>
        <Input
          className='w-full @xl/content:w-64'
          type='search'
          placeholder='搜索成员、任务或内容'
          aria-label='搜索进度记录'
          value={search}
          onChange={(e) => {
            setSearch(e.target.value)
            setLimit(40)
          }}
        />
      </div>
      <div className='divide-y rounded-lg border'>
        {items.slice(0, limit).map((log, i) => (
          <button
            key={log.task.id + '-' + log.at + '-' + i}
            onClick={() => show(log.task.id)}
            className='flex w-full flex-col gap-2 px-5 py-5 text-start hover:bg-muted/60 @2xl/content:flex-row @2xl/content:gap-6'
          >
            <div className='flex items-center gap-3 text-sm text-muted-foreground @2xl/content:w-24 @2xl/content:shrink-0 @2xl/content:flex-col @2xl/content:items-start @2xl/content:gap-1.5'>
              <time className='text-[13px] leading-6 tabular-nums' title={stamp(log.at, true)}>
                {stamp(log.at)}
              </time>
              <span>{log.type}</span>
            </div>
            <div className='min-w-0 flex-1 space-y-1.5'>
              <div className='flex flex-wrap items-baseline gap-x-3'>
                <h2 className='text-[15px] leading-6 font-semibold wrap-anywhere'>
                  {log.task.title}
                </h2>
                <span className='text-[13px] text-muted-foreground'>{log.task.id}</span>
              </div>
              <div className='text-sm leading-5 wrap-anywhere text-muted-foreground'>
                {log.actor && log.actor + ' · '}
                <span className='status-ink font-medium' data-tone={log.tone}>
                  {log.action}
                </span>
              </div>
              {log.note && (
                <p className='text-[15px] leading-7 whitespace-pre-wrap wrap-anywhere'>
                  {log.note}
                </p>
              )}
            </div>
          </button>
        ))}
        {!items.length && <Blank>没有符合条件的记录</Blank>}
      </div>
      {items.length > limit && (
        <div className='flex justify-center p-6'>
          <Button variant='outline' onClick={() => setLimit((n) => n + 40)}>
            加载更多
          </Button>
        </div>
      )}
    </>
  )
}
