import { useMemo, useState } from 'react'
import { ChevronRight } from 'lucide-react'
import { TaskStatus } from '@/components/progress'
import { TaskTime, type TimeField } from './task-time'
import { Input } from '@/components/ui/input'
import type { Task, Show, OutputFilter } from '@/model'
import { Cover, FileList, KindFilter } from '@/features/library'
import {
  emptyTask,
  filterFiles,
  fileQuery,
  groupTitles,
  sections,
  type Section,
  type Asset,
  type Index,
} from '@/features/library/data'
import type { Catalog } from '@/features/library/use-catalog'

const current = (t: Task) => t.state === 'review' || t.state === 'done'
export const hasDelivery = (t: Task) => current(t) && !!(t.changes || t.submission?.files)
export function FilesButton({
  task: t,
  catalog,
  show,
}: {
  task: Task
  catalog: Catalog
  show: Show
}) {
  const group = catalog.index?.linked.get(t.id)
  const files = group?.outputs ?? []
  if (!files.length && !group?.files.length && !hasDelivery(t))
    return <span className='text-muted-foreground'>{catalog.loading ? '…' : '—'}</span>
  return (
    <button
      className='flex items-center gap-2 rounded text-sm hover:underline focus-visible:outline-ring'
      data-open-results={t.id}
      aria-label={'查看 ' + t.title + ' 的成果'}
      title={files[0]?.title || '查看任务成果'}
      onClick={(e) => {
        e.stopPropagation()
        show(t.id, 'outputs')
      }}
    >
      {files[0] && <Cover asset={files[0]} />}
      <span className='tabular-nums'>
        {files.length ? files.length + ' 份' : hasDelivery(t) ? '交付说明' : '记录'}
      </span>
    </button>
  )
}

export function ResultRows({
  tasks,
  field,
  show,
  catalog,
  filter,
}: {
  tasks: Task[]
  field: TimeField
  show: Show
  catalog: Catalog
  filter: OutputFilter
}) {
  if (catalog.loading)
    return (
      <p role='status' className='py-10 text-center text-sm text-muted-foreground'>
        正在查找任务产物…
      </p>
    )
  if (!tasks.length)
    return (
      <p className='rounded-md border py-12 text-center text-sm text-muted-foreground'>
        没有符合条件的任务成果
      </p>
    )
  return (
    <div data-by-task className='divide-y rounded-lg border'>
      {tasks.map((t) => {
        const group = catalog.index?.linked.get(t.id) ?? emptyTask
        const { kind, medium } = filter
        const preset = { kind, medium, query: fileQuery(t, filter.query ?? '') }
        const files = filterFiles(group.outputs, preset)
        const text =
          (current(t) ? t.changes : '') ||
          t.stages
            .filter((s) => s.state === 'done' && group.steps.has(s.id))
            .sort((a, b) => b.at - a.at)[0]?.title
        return (
          <article
            key={t.id}
            data-task-output={t.id}
            className='grid items-center gap-x-7 gap-y-4 p-5 @3xl/content:grid-cols-[minmax(0,2fr)_minmax(0,3fr)]'
          >
            <div className='min-w-0 space-y-2'>
              <div className='flex flex-wrap items-center gap-x-3 gap-y-1 text-sm text-muted-foreground'>
                <span>{t.id}</span>
                <TaskStatus task={t} />
                <span>{t.owner}</span>
                <TaskTime task={t} field={field} />
              </div>
              <h2>
                <button
                  className='text-start text-[17px] leading-6 font-semibold wrap-anywhere hover:underline'
                  onClick={() => show(t.id, 'outputs', preset)}
                >
                  {t.title}
                </button>
              </h2>
              {text && (
                <p
                  className='line-clamp-2 text-sm leading-6 wrap-anywhere text-muted-foreground'
                  title={text}
                >
                  {text}
                </p>
              )}
              <button
                data-open-results={t.id}
                onClick={() => show(t.id, 'outputs', preset)}
                className='inline-flex items-center gap-1 text-sm font-medium hover:underline'
              >
                {files.length
                  ? '查看' +
                    (kind === '全部' ? '成果' : medium || kind) +
                    ' · ' +
                    files.length +
                    ' 个文件'
                  : '查看交付说明'}
                <ChevronRight className='size-4' />
              </button>
            </div>
            {catalog.index && files.length > 0 ? (
              <FileList
                key={kind}
                task={t}
                index={catalog.index}
                files={files}
                strip
                limit={4}
              />
            ) : (
              t.verdict && (
                <div className='text-sm leading-6 text-muted-foreground'>
                  <p className='mb-1 font-medium'>复核结论</p>
                  <p className='line-clamp-3'>{t.verdict}</p>
                </div>
              )
            )}
          </article>
        )
      })}
    </div>
  )
}

export function LooseFiles({ index, filter }: { index: Index; filter: OutputFilter }) {
  const [open, set] = useState(false)
  const files = filterFiles(index.loose, filter)
  if (!files.length) return null
  return (
    <details
      className='text-sm text-muted-foreground'
      open={open}
      onToggle={(e) => set(e.currentTarget.open)}
      data-unlinked
    >
      <summary className='cursor-pointer py-2'>
        另有 {files.length} 份工作文件未关联任务，未计入成果
      </summary>
      {open && (
        <div className='mt-2 max-w-2xl text-foreground'>
          <FileList index={index} files={files} />
        </div>
      )}
    </details>
  )
}

type TaskProps = { task: Task; catalog: Catalog }
export function ResultPreview({ task, catalog, open }: TaskProps & { open: () => void }) {
  const files = catalog.index?.linked.get(task.id)?.outputs
  if (!files?.length || !catalog.index) return null
  return (
    <section className='space-y-3' data-task-preview={task.id}>
      <button
        onClick={open}
        className='flex w-full items-center justify-between text-sm hover:underline'
      >
        <span className='font-medium'>任务成果</span>
        <span className='inline-flex items-center gap-1 text-muted-foreground'>
          查看全部 {files.length} 份<ChevronRight className='size-4' />
        </span>
      </button>
      <FileList task={task} index={catalog.index} files={files} strip limit={4} />
    </section>
  )
}

function FileSection({
  section,
  task,
  index,
  files,
  expandedOnLoad,
}: {
  section: Section
  task: Task
  index: Index
  files: Asset[]
  expandedOnLoad: boolean
}) {
  const secondary = section !== 'submission' && section !== 'produced'
  const [expanded, toggle] = useState(expandedOnLoad)
  if (!files.length) return null
  const label = groupTitles[section] + ' · ' + files.length
  const grid = <FileList files={files} task={task} index={index} />
  if (secondary)
    return (
      <details
        className='border-t pt-4'
        data-section={section}
        open={expanded}
        onToggle={(e) => toggle(e.currentTarget.open)}
      >
        <summary className='cursor-pointer text-sm font-medium text-muted-foreground'>
          {label}
        </summary>
        {expanded && <div className='mt-3'>{grid}</div>}
      </details>
    )
  return (
    <section data-section={section}>
      <h3 className='mb-3 text-sm font-medium text-muted-foreground'>{label}</h3>
      {grid}
    </section>
  )
}

export function TaskResults({
  task: t,
  catalog,
  preset,
  step,
  clearStep,
}: TaskProps & { preset?: OutputFilter; step?: string; clearStep: () => void }) {
  const [kind, change] = useState(preset?.kind ?? '全部')
  const [medium, setMedium] = useState(preset?.medium ?? '')
  const [query, setQuery] = useState(preset?.query ?? '')
  const { index } = catalog
  const data = index?.linked.get(t.id) ?? emptyTask
  const files = step ? (data.steps.get(step) ?? []) : data.files
  const selected = useMemo(
    () => new Set(filterFiles(files, { kind, medium, query })),
    [files, kind, medium, query]
  )
  const submitted = t.submission?.files ?? 0
  const summary = [
    t.state === 'done'
      ? '复核通过'
      : t.state === 'review'
        ? '等待复核'
        : submitted
          ? '上次送审'
          : !data.outputs.length
            ? ''
            : '工序产出',
    submitted ? submitted + ' 份送审附件' : '',
  ]
    .filter(Boolean)
    .join(' · ')
  return (
    <div data-task-results={t.id} className='space-y-5'>
      {step ? (
        <div className='flex items-start justify-between gap-3 text-sm'>
          <h3>{t.stages.find((s) => s.id === step)?.title}</h3>
          <button className='shrink-0 hover:underline' onClick={clearStep}>
            全部工序
          </button>
        </div>
      ) : (
        (summary || t.changes || t.verdict) && (
          <section className='space-y-2'>
            {summary && (
              <h3
                data-tone={current(t) ? t.state : 'muted'}
                className='status-ink text-sm font-medium'
              >
                {summary}
              </h3>
            )}
            {t.changes && (
              <p className='text-[15px] leading-6 whitespace-pre-wrap wrap-anywhere'>
                {t.changes}
              </p>
            )}
            {t.verdict && (
              <details className='text-sm text-muted-foreground'>
                <summary className='cursor-pointer'>复核结论</summary>
                <p className='mt-2 leading-6 whitespace-pre-wrap wrap-anywhere'>{t.verdict}</p>
              </details>
            )}
          </section>
        )
      )}
      {catalog.error && (
        <p role='alert' className='text-sm'>
          {catalog.error}
        </p>
      )}
      {catalog.loading ? (
        <p className='py-5 text-center text-sm text-muted-foreground' role='status'>
          正在读取任务文件…
        </p>
      ) : (
        index && (
          <>
            {!step && current(t) && submitted > data.submission.length && (
              <p className='text-sm text-muted-foreground'>
                可查看 {data.submission.length} 份送审附件，其余文件暂不可用或格式不支持。
              </p>
            )}
            <div className='space-y-3'>
              <KindFilter
                files={files}
                kind={kind}
                medium={medium}
                onChange={(value, sub) => {
                  change(value)
                  setMedium(sub ?? '')
                }}
                narrow
              />
              {(files.length > 30 || preset?.query) && (
                <Input
                  type='search'
                  aria-label='搜索当前任务的文件'
                  placeholder='在这条任务中搜索文件'
                  className='h-9'
                  value={query}
                  onChange={(e) => setQuery(e.target.value)}
                />
              )}
            </div>
            {!selected.size ? (
              <p className='rounded-lg border border-dashed py-7 text-center text-sm text-muted-foreground'>
                {query
                  ? '没有匹配的文件'
                  : kind !== '全部'
                    ? '此任务暂无该类型的文件'
                    : '暂无关联文件'}
              </p>
            ) : (
              <div className='space-y-6'>
                {sections.map((section) => (
                  <FileSection
                    key={[section, kind, medium, query].join('|')}
                    section={section}
                    task={t}
                    index={index}
                    expandedOnLoad={!!query.trim() || !!step}
                    files={data[section].filter((a) => selected.has(a))}
                  />
                ))}
              </div>
            )}
          </>
        )
      )}
    </div>
  )
}
