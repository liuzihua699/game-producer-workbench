import { stamp, type Task } from '@/model'

export type TimeField = '更新' | '创建'

export function taskTime(task: Task, field: TimeField) {
  return field === '创建' ? (task.history[0]?.at ?? 0) : task.updated
}

// The table applies the chosen direction to the entire comparison. Give tasks
// recorded in a single batch a deterministic order, even past 999.
export function compareTime(a: Task, b: Task, field: TimeField) {
  return (
    taskTime(a, field) - taskTime(b, field) ||
    taskTime(a, '创建') - taskTime(b, '创建') ||
    a.id.localeCompare(b.id, 'en', { numeric: true })
  )
}

export function TaskTime({ task, field }: { task: Task; field: TimeField }) {
  const at = taskTime(task, field)
  if (!at) return <span>—</span>
  const date = new Date(at)
  const time = stamp(at, true) + ':' + String(date.getSeconds()).padStart(2, '0')
  return (
    <time
      dateTime={date.toISOString()}
      title={field + '于 ' + time}
      className='whitespace-nowrap text-[13px] tabular-nums text-muted-foreground'
    >
      {time.slice(5)}
    </time>
  )
}
