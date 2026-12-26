import { useEffect, useMemo, useRef, useState } from 'react'
import { ArrowLeft, ArrowUpRight, ChevronRight, Search } from 'lucide-react'
import { Blank, TaskStatus } from '@/components/progress'
import { Button } from '@/components/ui/button'
import { cn } from '@/lib/utils'
import { stamp, type Model, type ProjectNote, type Show, type Task } from '@/model'
import { noteKinds, recordState } from '@/records'
import { buildFeed, matchesUpdate, otherJobs, updateTone, type Update } from './feed'

function NoteState({ note }: { note: ProjectNote }) {
  const state = recordState(note)
  return (
    state && (
      <span
        className='status-ink text-sm font-medium wrap-anywhere'
        data-tone={updateTone(state)}
      >
        {state}
      </span>
    )
  )
}

function TaskGroup({ title, jobs, show }: { title: string; jobs: Task[]; show: Show }) {
  const [more, setMore] = useState(false)
  if (!jobs.length) return null
  return (
    <section className='space-y-2' aria-label={title}>
      <h3 className='text-sm font-medium text-muted-foreground'>{title}</h3>
      <div className='divide-y rounded-lg border'>
        {(more ? jobs : jobs.slice(0, 3)).map((job) => (
          <div key={job.id} className='p-4 hover:bg-muted/40'>
            <button
              className='group block w-full text-start'
              onClick={() => show(job.id)}
              data-update-task={job.id}
              aria-label={job.title}
            >
              <span className='flex flex-wrap items-center gap-x-3 gap-y-1'>
                <span className='flex min-w-40 flex-1 items-center gap-1.5 text-[15px] font-semibold wrap-anywhere group-hover:underline'>
                  {job.title}
                  <ArrowUpRight className='size-4 shrink-0 text-muted-foreground' />
                </span>
                <TaskStatus task={job} />
              </span>
              {job.detail && (
                <span
                  className='mt-1.5 line-clamp-2 text-sm leading-6 wrap-anywhere'
                  title={job.detail}
                >
                  {job.detail}
                </span>
              )}
            </button>
            <div className='mt-2 flex flex-wrap items-center gap-x-3 gap-y-1 text-[13px] text-muted-foreground'>
              <span>{job.owner}</span>
              <time title={stamp(job.updated, true)}>{stamp(job.updated)}</time>
              <div className='ms-auto flex gap-4 text-sm font-medium text-[var(--focus-ink)]'>
                {job.stages.length > 0 && (
                  <button className='hover:underline' onClick={() => show(job.id, 'steps')}>
                    工序
                  </button>
                )}
                <button className='hover:underline' onClick={() => show(job.id, 'outputs')}>
                  成果
                </button>
              </div>
            </div>
          </div>
        ))}
      </div>
      {jobs.length > 3 && (
        <Button variant='ghost' size='sm' onClick={() => setMore(!more)}>
          {more ? '收起任务' : '查看全部 ' + jobs.length + ' 项任务'}
        </Button>
      )}
    </section>
  )
}

function Content({ item }: { item: Update }) {
  const { note, group } = item
  const lead =
    (note.kind === 'discussion' && note.body) ||
    note.reason ||
    note.after ||
    note.body ||
    note.text ||
    note.source ||
    ''
  const brief = lead.length > 110 ? lead.slice(0, 110) + '…' : lead
  const seen = new Set([brief])
  const fields: [string, string][] = []
  function add(label: string, value?: string) {
    if (!value || seen.has(value)) return
    seen.add(value)
    fields.push([label, value])
  }
  for (const n of group) {
    if (n !== note)
      add([noteKinds[n.kind], recordState(n)].filter(Boolean).join(' · '), n.title)
    add('来源', n.source)
    add('内容', n.body)
    add('原因', n.reason)
    add('调整前', n.before)
    add('调整后', n.after)
    add(n.body && n.text !== n.body ? '结论' : '内容', n.text)
  }
  return (
    <div className='space-y-3'>
      <div className='flex flex-wrap items-center gap-x-3 gap-y-1 text-sm text-muted-foreground'>
        <span>{[noteKinds[note.kind], note.area].filter(Boolean).join(' · ')}</span>
        <NoteState note={note} />
        <time className='ms-auto text-[13px] tabular-nums'>{stamp(item.at, true)}</time>
      </div>
      <h2 className='text-xl leading-8 font-semibold wrap-anywhere'>{note.title}</h2>
      {brief && (
        <p className='text-[15px] leading-7 whitespace-pre-wrap wrap-anywhere text-foreground/85'>
          {brief}
        </p>
      )}
      {!!fields.length && (
        <details className='text-sm'>
          <summary className='w-fit cursor-pointer font-medium text-[var(--focus-ink)]'>
            完整记录
          </summary>
          <dl className='mt-3 space-y-3 border-s-2 ps-4'>
            {fields.map(([label, value]) => (
              <div key={value}>
                <dt className='mb-1 text-muted-foreground'>{label}</dt>
                <dd className='text-[15px] leading-7 whitespace-pre-wrap wrap-anywhere'>
                  {value}
                </dd>
              </div>
            ))}
          </dl>
        </details>
      )}
    </div>
  )
}

type Props = { model: Model; initial?: string; show: Show }
export function TeamUpdates({ model, initial, show }: Props) {
  const feed = useMemo(() => buildFeed(model), [model])
  const [search, setSearch] = useState('')
  const [key, setKey] = useState(initial)
  const [reading, setReading] = useState(!!initial)
  const list = useRef<HTMLDivElement>(null)
  const matches = useMemo(
    () => (search.trim() ? feed.filter((u) => matchesUpdate(u, search)) : feed),
    [feed, search]
  )
  const selected = matches.find((u) => u.note.id === key) ?? matches[0]
  const related = selected ? feed.filter((u) => selected.related.has(u.note.id)) : []
  const others = selected ? otherJobs(selected, model.tasks) : []
  useEffect(() => {
    list.current?.querySelector('[aria-pressed=true]')?.scrollIntoView({ block: 'nearest' })
  }, [selected?.note.id, reading])
  function select(id: string) {
    setKey(id)
    setReading(true)
  }

  if (!feed.length)
    return <Blank>还没有登记讨论、决定或变更。任务和工序更新可在「进度记录」查看。</Blank>
  return (
    <section aria-label='团队动态' className='flex h-[calc(100svh-176px)] min-h-80 gap-6'>
      <div
        className={cn(
          'flex w-full min-w-0 flex-col gap-3 @3xl/content:w-[35%] @3xl/content:max-w-[396px] @3xl/content:shrink-0',
          selected && reading && '@max-3xl/content:hidden'
        )}
      >
        <label className='flex h-10 shrink-0 items-center gap-2 rounded-md border px-3 focus-within:ring-1 focus-within:ring-ring'>
          <Search size={16} className='shrink-0 text-muted-foreground' />
          <input
            type='search'
            aria-label='搜索团队动态'
            placeholder='搜索问题、决定或任务'
            className='min-w-0 flex-1 bg-transparent text-sm outline-none'
            value={search}
            onChange={(e) => {
              setSearch(e.target.value)
              setKey(undefined)
              setReading(false)
            }}
          />
        </label>
        <div ref={list} className='min-h-0 overflow-y-auto overscroll-contain pe-1'>
          {matches.map((u) => (
            <button
              key={u.note.id}
              data-update={u.note.id}
              aria-pressed={selected === u}
              onClick={() => select(u.note.id)}
              className={cn(
                'mb-1 flex w-full flex-col gap-2 rounded-lg border-s-[3px] border-transparent px-4 py-3.5 text-start hover:bg-muted/60',
                selected === u &&
                  '@3xl/content:border-s-[var(--focus-ink)] @3xl/content:bg-[var(--focus-tint)]'
              )}
            >
              <span className='flex w-full items-center justify-between gap-2 text-[13px] text-muted-foreground'>
                <span className='truncate'>{u.note.area || noteKinds[u.note.kind]}</span>
                <time className='shrink-0 tabular-nums' title={stamp(u.at, true)}>
                  {stamp(u.at)}
                </time>
              </span>
              <span
                className='line-clamp-2 text-base leading-6 font-medium wrap-anywhere'
                title={u.note.title}
              >
                {u.note.title}
              </span>
              <span className='flex w-full items-center gap-2 text-sm text-muted-foreground'>
                {u.note.area && <span className='shrink-0'>{noteKinds[u.note.kind]}</span>}
                <span className='truncate'>
                  <NoteState note={u.note} />
                </span>
                {!!u.jobs.length && (
                  <span className='ms-auto shrink-0'>关联 {u.jobs.length} 项任务</span>
                )}
              </span>
            </button>
          ))}
          {!matches.length && <Blank>没有匹配的团队动态</Blank>}
        </div>
      </div>
      {selected && (
        <article
          key={selected.note.id}
          data-update-detail={selected.note.id}
          className={cn(
            'min-w-0 flex-1 space-y-6 overflow-y-auto overscroll-contain rounded-lg border bg-card p-5 @5xl/content:p-6',
            !reading && '@max-3xl/content:hidden'
          )}
        >
          <Button
            variant='ghost'
            size='sm'
            className='@3xl/content:hidden'
            onClick={() => setReading(false)}
          >
            <ArrowLeft /> 返回动态
          </Button>
          <Content item={selected} />
          <TaskGroup title='关联任务' jobs={selected.jobs} show={show} />
          {!selected.jobs.length && (
            <p className='text-sm text-muted-foreground'>还没有直接关联的任务。</p>
          )}
          <TaskGroup
            title={['同版本其他任务', selected.round?.version].filter(Boolean).join(' · ')}
            jobs={others}
            show={show}
          />
          {!!related.length && (
            <section>
              <h3 className='mb-2 text-sm font-medium text-muted-foreground'>相关动态</h3>
              {related.map((u) => (
                <button
                  className='flex w-full items-center gap-2 py-2 text-start text-[15px] hover:underline'
                  key={u.note.id}
                  onClick={() => {
                    setSearch('')
                    select(u.note.id)
                  }}
                >
                  <span className='min-w-0 flex-1 wrap-anywhere'>{u.note.title}</span>
                  <ChevronRight className='size-4 shrink-0 text-muted-foreground' />
                </button>
              ))}
            </section>
          )}
        </article>
      )}
    </section>
  )
}
