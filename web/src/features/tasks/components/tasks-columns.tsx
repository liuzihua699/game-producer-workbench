import { type ColumnDef, type HeaderContext, type FilterFn } from '@tanstack/react-table'
import { DataTableColumnHeader } from '@/components/data-table/column-header'
import { StepMeter, TaskStatus } from '@/components/progress'
import { compareTime, taskTime, TaskTime, type TimeField } from '../task-time'
import { FilesButton } from '../outputs'
import type { Catalog } from '@/features/library/use-catalog'
import { taskTone, type Task, type Show } from '@/model'

declare module '@tanstack/react-table' {
  interface ColumnMeta<TData, TValue> {
    className?: string
    thClassName?: string
    tdClassName?: string
  }
}
const header = ({ column }: HeaderContext<Task, unknown>) => (
  <DataTableColumnHeader column={column} title={column.id} />
)
const filterFn: FilterFn<Task> = (row, id, values: string[]) =>
  values.includes(row.getValue(id))
const byStatus = ['active', 'review', 'blocked', 'queued', 'done', 'cancelled']

export const taskColumns = (
  show: Show,
  catalog: Catalog,
  field: TimeField
): ColumnDef<Task>[] => [
  {
    id: '编号',
    accessorKey: 'id',
    header,
    meta: { className: 'w-27 @max-5xl/content:hidden ps-4' },
    cell: ({ row }) => (
      <span className='text-[13px] text-muted-foreground tabular-nums'>{row.original.id}</span>
    ),
  },
  {
    id: '任务',
    accessorKey: 'title',
    header,
    enableHiding: false,
    enableGlobalFilter: true,
    meta: { className: 'ps-4 pe-4' },
    cell: ({ row: { original: t }, table }) => (
      <button
        className='block w-full text-start focus-visible:outline-ring'
        type='button'
        onClick={(event) => {
          event.stopPropagation()
          show(t.id)
        }}
        title={[t.id, t.title, t.detail].filter(Boolean).join('\n')}
      >
        <span className='block truncate text-base leading-6 font-medium'>{t.title}</span>
        <span className='mt-0.5 flex gap-2 text-sm leading-5 text-muted-foreground'>
          {table.getColumn(field)?.getIsVisible() && (
            <span className='@4xl/content:hidden'>
              <TaskTime task={t} field={field} />
            </span>
          )}
          <span className='truncate'>{t.detail}</span>
        </span>
      </button>
    ),
  },
  {
    id: '状态',
    accessorKey: 'state',
    header,
    // A stalled stage can coexist with active or review. Keep the primary
    // task counts consistent with the dashboard and offer a direct filter.
    getUniqueValues: (t) => (taskTone(t) === 'blocked' ? [t.state, 'stalled'] : [t.state]),
    filterFn: (row, id, values: string[]) =>
      row.getUniqueValues<string>(id).some((value) => values.includes(value)),
    sortingFn: (a, b) =>
      byStatus.indexOf(a.original.state) - byStatus.indexOf(b.original.state),
    meta: { className: 'w-28' },
    cell: ({ row }) => <TaskStatus task={row.original} />,
  },
  {
    id: '主责',
    accessorFn: (t) => t.owner || '未指定',
    header,
    filterFn,
    meta: { className: 'w-29 @max-2xl/content:hidden @5xl/content:w-36' },
    cell: ({ row }) => (
      <span className='block truncate' title={row.original.owner}>
        {row.original.owner || '未指定'}
      </span>
    ),
  },
  {
    id: '工序',
    accessorFn: (t) => (t.state === 'cancelled' ? -1 : t.progress),
    header,
    meta: { className: 'w-29 pe-5 @max-xl/content:hidden @5xl/content:w-38' },
    cell: ({ row }) => <StepMeter task={row.original} />,
  },
  {
    id: '成果',
    header: '成果',
    enableHiding: false,
    enableSorting: false,
    meta: { className: 'w-28 @max-lg/content:w-24' },
    cell: ({ row }) => <FilesButton task={row.original} catalog={catalog} show={show} />,
  },
  {
    id: field,
    accessorFn: (t) => taskTime(t, field),
    sortingFn: (a, b) => compareTime(a.original, b.original, field),
    sortDescFirst: true,
    header,
    meta: { className: 'w-28 @max-4xl/content:hidden' },
    cell: ({ row }) => <TaskTime task={row.original} field={field} />,
  },
]
