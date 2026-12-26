import { createContext, useContext, useEffect, useState } from 'react'
import {
  CheckCircle2,
  Circle,
  CircleDotDashed,
  CircleOff,
  CirclePause,
  Clock3,
  OctagonAlert,
} from 'lucide-react'
import { cn, getDisplayNameInitials } from '@/lib/utils'
import { Avatar, AvatarFallback } from '@/components/ui/avatar'
import {
  percent,
  phases,
  phaseTone,
  taskTone,
  states,
  stamp,
  timeSince,
  type Report,
  type Task,
} from '@/model'

const display = {
  done: CheckCircle2,
  active: CircleDotDashed,
  queued: Circle,
  review: Clock3,
  blocked: OctagonAlert,
  suspended: CirclePause,
  cancelled: CircleOff,
}

export function TaskStatus({ task }: { task: Task }) {
  const tone = taskTone(task)
  const Icon = display[tone]
  return (
    <span
      data-tone={tone}
      className='status-pill inline-flex items-center gap-1.5 whitespace-nowrap text-sm'
    >
      <Icon className='size-[15px]' aria-hidden />
      {tone === 'blocked' ? '工序受阻' : states[task.state]}
    </span>
  )
}

export function Meter({
  done,
  total,
  caption = '工序完成',
  tone,
  className,
}: {
  done: number
  total: number
  caption?: string
  tone?: string
  className?: string
}) {
  const pct = percent(done, total)
  return (
    <span
      className={cn('flex h-1.5 flex-1 overflow-hidden rounded-full status-meter', className)}
      data-tone={tone}
      role='progressbar'
      aria-label={caption}
      aria-valuemin={0}
      aria-valuemax={total}
      aria-valuenow={done}
      aria-valuetext={done + ' / ' + total + ' · ' + pct + '%'}
    >
      <span className='block h-full rounded-full' style={{ width: pct + '%' }} />
    </span>
  )
}
export function StepMeter({ task }: { task: Task }) {
  return task.total && task.state !== 'cancelled' ? (
    <span
      data-tone={taskTone(task)}
      className='flex items-center gap-2 text-sm tabular-nums'
      title={'工序已完成 ' + percent(task.completed, task.total) + '%'}
    >
      <Meter done={task.completed} total={task.total} />
      <span className='min-w-10 text-end'>
        {task.completed}/{task.total}
      </span>
    </span>
  ) : (
    <span className='text-muted-foreground'>—</span>
  )
}
export function MemberAvatar({ name }: { name: string }) {
  return (
    <Avatar className='h-9 w-9'>
      <AvatarFallback className='text-[13px] font-semibold text-muted-foreground'>
        {getDisplayNameInitials(name.replace(/[_-]/g, ' '))}
      </AvatarFallback>
    </Avatar>
  )
}
const Clock = createContext(Date.now())
export function CurrentTime({ children }: { children: React.ReactNode }) {
  const [now, setNow] = useState(Date.now)
  useEffect(() => {
    const tick = () => {
      if (!document.hidden) setNow(Date.now())
    }
    const timer = window.setInterval(tick, 60000)
    document.addEventListener('visibilitychange', tick)
    return () => {
      window.clearInterval(timer)
      document.removeEventListener('visibilitychange', tick)
    }
  }, [])
  return <Clock.Provider value={now}>{children}</Clock.Provider>
}
export function Age({ at }: { at: number }) {
  const now = useContext(Clock)
  return (
    <time
      className='shrink-0 text-[13px] whitespace-nowrap text-muted-foreground tabular-nums'
      title={stamp(at, true)}
      dateTime={at ? new Date(at).toISOString() : undefined}
    >
      {timeSince(at, Math.max(now, Date.now()))}
    </time>
  )
}
export function ReportLabel({ report, old = false }: { report: Report; old?: boolean }) {
  const now = useContext(Clock)
  const value = phases[report.phase] ?? '进度回报'
  const stale =
    ['working', 'review', 'waiting'].includes(report.phase) && now - report.at > 900000
  return (
    <span
      className='status-ink font-medium'
      data-tone={old || stale ? 'muted' : phaseTone[report.phase]}
      title={'最后登记 · ' + value + '（' + stamp(report.at, true) + '）'}
    >
      {old ? '历史回报' : stale ? '等待新回报' : value}
    </span>
  )
}
export function Blank({ children }: { children: React.ReactNode }) {
  return (
    <p className='px-3 py-12 text-center text-sm leading-6 text-muted-foreground'>{children}</p>
  )
}
export function PageTitle({ title, children }: { title: string; children?: React.ReactNode }) {
  return (
    <div className='mb-6 flex min-h-9 flex-wrap items-center justify-between gap-3'>
      <h1 className='text-[26px] leading-9 font-bold tracking-tight'>{title}</h1>
      {children}
    </div>
  )
}
