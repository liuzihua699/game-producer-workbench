import { useLayoutEffect, useRef, useState } from 'react'
import {
  CheckCircle2,
  Circle,
  CircleDotDashed,
  CircleOff,
  CirclePause,
  OctagonAlert,
} from 'lucide-react'
import { cn } from '@/lib/utils'
import { Button } from '@/components/ui/button'
import { ResultPreview, TaskResults } from './outputs'
import type { OutputFilter, TaskTab } from '@/model'
import type { Catalog } from '@/features/library/use-catalog'
import {
  Sheet,
  SheetContent,
  SheetDescription,
  SheetHeader,
  SheetTitle,
} from '@/components/ui/sheet'
import { Tabs, TabsList, TabsTrigger, TabsContent } from '@/components/ui/tabs'
import { Age, Blank, Meter, TaskStatus } from '@/components/progress'
import {
  phases,
  taskTone,
  progressState,
  phaseTone,
  stageState,
  stamp,
  historyLabels,
  type Task,
} from '@/model'

function Field({ label, text }: { label: string; text: string }) {
  if (!text) return null
  return (
    <section className='space-y-1.5'>
      <h3 className='text-sm font-medium text-muted-foreground'>{label}</h3>
      <p className='text-[15px] leading-7 whitespace-pre-wrap wrap-anywhere'>{text}</p>
    </section>
  )
}

function Stages({
  task,
  catalog,
  open,
}: {
  task: Task
  catalog: Catalog
  open: (step: string) => void
}) {
  const steps = catalog.index?.linked.get(task.id)?.steps
  const list = useRef<HTMLDivElement>(null)
  useLayoutEffect(() => {
    const active = list.current?.querySelector<HTMLElement>('[aria-current=step]')
    if (active && list.current)
      list.current.scrollTop = Math.max(0, active.offsetTop - list.current.offsetTop - 74)
  }, [])
  return (
    <div ref={list} className='relative h-full overflow-y-auto overscroll-contain px-6'>
      {task.stages.map((stage, i) => {
        const tone = progressState(task, stage)
        const Icon = {
          active: CircleDotDashed,
          done: CheckCircle2,
          blocked: OctagonAlert,
          paused: CirclePause,
          suspended: CirclePause,
          queued: Circle,
          skipped: CircleOff,
        }[tone]
        const current = task.step === stage
        return (
          <div
            key={stage.id}
            data-tone={tone}
            aria-current={current ? 'step' : undefined}
            className={cn(
              'flex gap-3 border-b px-1 py-4 last:border-b-0',
              current && '-mx-3 rounded-lg border-0 bg-muted px-4'
            )}
          >
            <Icon className='status-ink mt-1 size-4 shrink-0' />
            <div className='min-w-0 flex-1'>
              <div className='flex gap-2'>
                <h3 className='flex-1 text-[15px] leading-6 font-medium wrap-anywhere'>
                  {i + 1}. {stage.title}
                </h3>
                <span className='status-ink text-sm leading-6 font-medium'>
                  {stageState[tone]}
                </span>
              </div>
              <p className='mt-1 text-[13px] text-muted-foreground'>
                {[stage.role, stage.at ? stamp(stage.at) : ''].filter(Boolean).join(' · ')}
              </p>
              {!!steps?.get(stage.id)?.length && (
                <Button
                  variant='link'
                  size='sm'
                  className='px-0 text-sm'
                  data-step-results={stage.id}
                  onClick={() => open(stage.id)}
                >
                  查看工序产物 · {steps.get(stage.id)!.length} 份
                </Button>
              )}
              {stage.note && (
                <p className='mt-2 text-sm leading-6 whitespace-pre-wrap wrap-anywhere'>
                  {stage.note}
                </p>
              )}
            </div>
          </div>
        )
      })}
    </div>
  )
}
function Reports({ task }: { task: Task }) {
  return (
    <div className='divide-y px-6'>
      {task.reports.map((r, i) => (
        <div key={i} className='space-y-2 py-5'>
          <div className='flex flex-wrap items-baseline gap-x-3 gap-y-1 text-sm text-muted-foreground'>
            <span className='font-semibold wrap-anywhere text-foreground'>
              {r.agent || r.role || '未署名'}
            </span>
            {r.agent && r.role && <span>{r.role}</span>}
            <span className='status-ink' data-tone={phaseTone[r.phase]}>
              {phases[r.phase]}
            </span>
            <time className='ms-auto text-[13px] tabular-nums' title={stamp(r.at, true)}>
              {stamp(r.at)}
            </time>
          </div>
          <p className='text-[15px] leading-7 whitespace-pre-wrap wrap-anywhere'>{r.text}</p>
        </div>
      ))}
      {!task.reports.length && <Blank>这个任务还没有团队回报</Blank>}
    </div>
  )
}

export function TaskSheet({
  task: t,
  close,
  catalog,
  initialTab = 'details',
  filter,
}: {
  task: Task
  close: () => void
  catalog: Catalog
  initialTab?: TaskTab
  filter?: OutputFilter
}) {
  const [tab, setTab] = useState<string>(initialTab)
  const [step, setStep] = useState<string>()
  const [preset, setPreset] = useState(filter)
  function open(stepId?: string) {
    setStep(stepId)
    setPreset(undefined)
    setTab('outputs')
  }
  const recent = t.reports.find((r) => r.at >= t.previous)
  const stage = t.step
  const stageLabel =
    t.state === 'blocked' && stage?.state !== 'queued'
      ? '暂停时的工序'
      : stage?.state === 'queued'
        ? '下一道工序'
        : stage?.state === 'blocked'
          ? t.stuck
            ? '受阻工序'
            : '恢复任务前的工序记录'
          : '当前工序'
  return (
    <Sheet
      open
      onOpenChange={(shown) => {
        if (!shown) close()
      }}
    >
      <SheetContent className='w-full gap-0 sm:max-w-[656px]'>
        <SheetHeader className='gap-3 p-6 pe-10'>
          <div className='flex items-center gap-3 text-sm'>
            <span className='text-muted-foreground'>{t.id}</span>
            <TaskStatus task={t} />
          </div>
          <SheetTitle className='text-xl leading-7 font-semibold wrap-anywhere'>
            {t.title}
          </SheetTitle>
          <SheetDescription className='flex flex-wrap items-center gap-x-4 gap-y-1'>
            <span>主责　{t.owner || '未指定'}</span>
            {t.reviewer && <span>复核　{t.reviewer}</span>}
            {t.updated > 0 && (
              <span className='ms-auto'>
                更新于 <Age at={t.updated} />
              </span>
            )}
          </SheetDescription>
        </SheetHeader>
        <Tabs
          value={tab === 'steps' && !t.stages.length ? 'details' : tab}
          onValueChange={(value) => {
            setStep(undefined)
            setPreset(undefined)
            setTab(value)
          }}
          className='min-h-0 flex-1 gap-0'
        >
          <TabsList className='mx-6 mb-4 shrink-0' aria-label='任务详情'>
            <TabsTrigger value='details' className='px-4'>
              详情
            </TabsTrigger>
            <TabsTrigger value='outputs' className='px-4'>
              成果
            </TabsTrigger>
            {t.stages.length > 0 && (
              <TabsTrigger value='steps' className='px-4'>
                工序 {t.completed}/{t.total}
              </TabsTrigger>
            )}
            <TabsTrigger value='reports' className='px-4'>
              团队回报 {t.reports.length}
            </TabsTrigger>
          </TabsList>
          <TabsContent
            value='details'
            className='min-h-0 space-y-6 overflow-y-auto overscroll-contain border-t px-6 pt-5 pb-10'
          >
            {(t.state === 'blocked' || t.state === 'cancelled') && (
              <Field label={t.state === 'blocked' ? '暂停原因' : '取消原因'} text={t.reason} />
            )}
            {!!t.total && (
              <button
                className='flex w-full items-center gap-4 text-start text-sm text-muted-foreground'
                onClick={() => setTab('steps')}
              >
                工序完成 <Meter done={t.completed} total={t.total} tone={taskTone(t)} />
                <span className='tabular-nums'>
                  {t.completed} / {t.total}
                </span>
              </button>
            )}
            <ResultPreview task={t} catalog={catalog} open={() => open()} />
            {stage && (
              <Field
                label={stageLabel}
                text={[stage.title, stage.note].filter(Boolean).join('\n')}
              />
            )}
            {recent && (
              <Field
                label={['最近回报', recent.agent || recent.role, stamp(recent.at)]
                  .filter(Boolean)
                  .join(' · ')}
                text={recent.text}
              />
            )}
            <Field label='交付内容' text={t.changes} />
            <Field label='复核结论' text={t.verdict} />
            <Field label='风险' text={t.risk} />
            <Field label='目标' text={t.goal} />
            <Field label='验收条件' text={t.accept.join('\n')} />
            {t.assigned.length > 0 && (
              <Field
                label='参与分工'
                text={t.assigned
                  .map((a) => [a.role, a.agent, a.part, a.report].filter(Boolean).join(' · '))
                  .join('\n')}
              />
            )}
            {!!t.history.length && (
              <section>
                <h3 className='mb-2 text-sm font-medium text-muted-foreground'>任务记录</h3>
                {t.history
                  .slice()
                  .reverse()
                  .map((h, i) => (
                    <div key={i} className='flex items-baseline gap-4 py-1.5 text-sm'>
                      <time
                        className='shrink-0 tabular-nums text-muted-foreground'
                        title={stamp(h.at, true)}
                      >
                        {stamp(h.at)}
                      </time>
                      <span className='leading-6 wrap-anywhere'>
                        {[historyLabels[h.action] ?? h.action, h.note]
                          .filter(Boolean)
                          .join(' · ')}
                      </span>
                    </div>
                  ))}
              </section>
            )}
          </TabsContent>
          <TabsContent
            value='outputs'
            className='min-h-0 overflow-y-auto overscroll-contain border-t px-6 pt-5 pb-10'
          >
            <TaskResults
              key={step ?? 'all'}
              task={t}
              catalog={catalog}
              preset={preset}
              step={step}
              clearStep={() => open()}
            />
          </TabsContent>
          <TabsContent value='steps' className='min-h-0 border-t'>
            <Stages task={t} catalog={catalog} open={open} />
          </TabsContent>
          <TabsContent
            value='reports'
            className='min-h-0 overflow-y-auto overscroll-contain border-t'
          >
            <Reports task={t} />
          </TabsContent>
        </Tabs>
      </SheetContent>
    </Sheet>
  )
}
