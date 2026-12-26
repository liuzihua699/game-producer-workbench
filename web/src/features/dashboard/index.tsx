import {
  ArrowRight,
  CircleCheckBig,
  CircleDashed,
  Flag,
  ListChecks,
  ListTodo,
  type LucideIcon,
} from 'lucide-react'
import { Button } from '@/components/ui/button'
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card'
import { Age, Blank, Meter, PageTitle, StepMeter, TaskStatus } from '@/components/progress'
import { percent, type Filter, type Model, type Navigate, type Show } from '@/model'
import { RecentReports } from './components/recent-sales'

type Props = { model: Model; go: Navigate; show: Show }
type Metric = {
  label: string
  icon: LucideIcon
  tone: string
  value: number
  total?: number
  subtitle?: string
  filter: Filter
  hint: string
}

export function Dashboard({ model, go, show }: Props) {
  const { stats: s, valid, open } = model
  const toTasks = (filter: Filter = 'all') => go({ page: 'tasks', filter })
  // The headline counts tasks once, even if an item in review is also stuck.
  const forReview = s.attention - s.stuck
  const metrics: Metric[] = [
    {
      label: '任务完成',
      icon: CircleCheckBig,
      tone: 'done',
      value: s.done,
      total: s.total,
      filter: 'valid',
      hint: '已完成任务数 / 有效任务数，排除已取消的任务',
    },
    s.steps
      ? {
          label: '工序完成',
          icon: ListChecks,
          tone: 'done',
          value: s.complete,
          total: s.steps,
          filter: 'steps',
          hint: '已完成工序数 / 已拆分的工序总数，跳过的工序和取消的任务不计入',
        }
      : {
          label: '未开始',
          icon: ListTodo,
          tone: 'queued',
          value: valid.filter((t) => t.state === 'queued').length,
          subtitle: '等待启动的任务',
          filter: 'queued',
          hint: '查看尚未开始的任务',
        },
    {
      label: '进行中',
      icon: CircleDashed,
      tone: 'active',
      value: s.active,
      filter: 'active',
      subtitle:
        '涉及 ' +
        new Set(
          valid
            .filter((t) => t.state === 'active')
            .map((t) => t.owner)
            .filter(Boolean)
        ).size +
        ' 个主责岗位',
      hint: '查看正在进行的任务',
    },
    {
      label: '需要跟进',
      icon: Flag,
      tone: s.blocked ? 'blocked' : s.review ? 'review' : s.suspended ? 'suspended' : 'muted',
      value: s.attention,
      filter: 'attention',
      subtitle:
        [
          s.blocked && s.blocked + ' 受阻',
          forReview && forReview + ' 待复核',
          s.suspended && s.suspended + ' 暂停',
        ]
          .filter(Boolean)
          .join(' · ') || '暂无待处理事项',
      hint: '待复核、受阻或暂停的任务，同一任务只计一次',
    },
  ]
  // Give one slot to the most recent unresolved blocker, even if it has
  // been waiting longer than the five newest updates.
  const blocker = open.find((t) => t.stuck)
  const recent = [
    ...(blocker ? [blocker] : []),
    ...open.filter((t) => t !== blocker),
    ...valid.filter((t) => !t.live),
  ].slice(0, 5)
  return (
    <>
      <PageTitle title='项目概览'>
        {model.tasks[0]?.updated > 0 && (
          <div className='flex items-center gap-2 text-[13px] text-muted-foreground'>
            最近更新 <Age at={model.tasks[0].updated} />
          </div>
        )}
      </PageTitle>
      <div className='space-y-5'>
        <div className='grid grid-cols-2 gap-4 @2xl/content:grid-cols-4'>
          {metrics.map(({ label, icon: Icon, tone, value, total, filter, hint, subtitle }) => (
            <Card
              key={label}
              data-tone={tone}
              className='relative min-w-0 gap-3 py-5 hover:border-ring focus-within:border-ring'
            >
              <CardHeader className='flex flex-row items-center justify-between gap-1 space-y-0 px-4 @5xl/content:px-5'>
                <CardTitle className='text-[15px] font-medium'>
                  <button
                    data-metric={filter}
                    title={hint}
                    className='after:absolute after:inset-0 after:rounded-xl'
                    onClick={() => toTasks(filter)}
                  >
                    {label}
                  </button>
                </CardTitle>
                <span className='metric-icon'>
                  <Icon className='size-[17px]' />
                </span>
              </CardHeader>
              <CardContent className='space-y-2 px-4 @5xl/content:px-5'>
                <div className='status-ink flex items-baseline gap-2 text-[30px] leading-8 font-bold tracking-tight tabular-nums'>
                  {value}
                  {total != null && (
                    <span className='text-lg font-medium text-muted-foreground'>/ {total}</span>
                  )}
                </div>
                <div className='flex min-h-5 items-center gap-2 text-[13px] text-muted-foreground'>
                  {total ? (
                    <>
                      <Meter caption={label} done={value} total={total} />
                      <span className='tabular-nums'>{percent(value, total)}%</span>
                    </>
                  ) : (
                    <span>{subtitle ?? '暂无任务'}</span>
                  )}
                </div>
              </CardContent>
            </Card>
          ))}
        </div>
        <div className='grid grid-cols-1 gap-5 @2xl/content:grid-cols-7'>
          <Card className='min-w-0 gap-1 py-4 @2xl/content:col-span-4'>
            <CardHeader className='flex flex-row items-center justify-between px-5'>
              <CardTitle className='text-lg'>任务进度</CardTitle>
              <Button
                variant='ghost'
                size='sm'
                className='-me-2 text-muted-foreground'
                onClick={() => toTasks()}
              >
                全部任务 <ArrowRight />
              </Button>
            </CardHeader>
            <CardContent className='px-3'>
              {recent.map((t) => (
                <button
                  key={t.id}
                  data-task={t.id}
                  type='button'
                  onClick={() => show(t.id)}
                  className='flex h-[88px] w-full items-center gap-4 rounded-lg px-2 text-start hover:bg-accent focus-visible:bg-accent'
                  title={t.id + ' · ' + t.title + '\n' + t.detail}
                >
                  <div className='min-w-0 flex-1 space-y-1'>
                    <p className='truncate text-base font-semibold'>{t.title}</p>
                    <p className='truncate text-[15px] leading-6 text-muted-foreground'>
                      {[t.owner, t.detail].filter(Boolean).join(' · ')}
                    </p>
                  </div>
                  <div className='w-24 shrink-0 space-y-1.5 text-end @4xl/content:w-28 @5xl/content:w-32'>
                    <TaskStatus task={t} />
                    {!!t.total && <StepMeter task={t} />}
                  </div>
                </button>
              ))}
              {!recent.length && <Blank>暂无有效任务</Blank>}
            </CardContent>
          </Card>
          <Card className='min-w-0 gap-1 py-4 @2xl/content:col-span-3'>
            <CardHeader className='flex flex-row items-center justify-between px-5'>
              <CardTitle className='text-lg'>团队动态</CardTitle>
              <Button
                variant='ghost'
                size='sm'
                className='-me-2 text-muted-foreground'
                onClick={() => go({ page: 'team' })}
              >
                团队角色 <ArrowRight />
              </Button>
            </CardHeader>
            <CardContent className='px-3'>
              <RecentReports model={model} go={go} />
            </CardContent>
          </Card>
        </div>
      </div>
    </>
  )
}
