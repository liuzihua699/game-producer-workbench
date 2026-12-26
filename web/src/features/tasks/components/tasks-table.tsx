import { useEffect, useMemo, useState } from 'react'
import { type ColumnFiltersState } from '@tanstack/react-table'
import {
  type SortingState,
  type VisibilityState,
  flexRender,
  getCoreRowModel,
  getFacetedRowModel,
  getFacetedUniqueValues,
  getFilteredRowModel,
  getPaginationRowModel,
  getSortedRowModel,
  useReactTable,
} from '@tanstack/react-table'
import { cn } from '@/lib/utils'
import { PageTitle } from '@/components/progress'
import {
  inFilter,
  searchMatch,
  states,
  type Model,
  type Filter,
  type Navigate,
  type Show,
} from '@/model'
import { Button } from '@/components/ui/button'
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '@/components/ui/table'
import { DataTablePagination } from '@/components/data-table/pagination'
import { DataTableToolbar } from '@/components/data-table/toolbar'
import { Choice, KindFilter } from '@/features/library'
import { version, filterFiles, fileQuery, matchesType } from '@/features/library/data'
import type { Catalog } from '@/features/library/use-catalog'
import { hasDelivery, ResultRows, LooseFiles } from '../outputs'
import { taskColumns } from './tasks-columns'

const newest: SortingState = [{ id: '更新', desc: true }]

const titles: Record<Filter, string> = {
  ...states,
  all: '任务列表',
  stuck: '受阻与暂停',
  attention: '需要跟进',
  valid: '有效任务',
  steps: '已拆分工序的任务',
}
type Props = { model: Model; catalog: Catalog; filter?: Filter; show: Show; go: Navigate }

export function TasksTable({ model, catalog, filter = 'all', show, go }: Props) {
  const { tasks, snapshot } = model
  const rounds = snapshot.iterations
  const [results, switchView] = useState(false)
  const [kind, changeKind] = useState('全部')
  const [medium, setMedium] = useState('')
  const [scope, changeScope] = useState('')
  const round = rounds?.find((r) => r.id === scope)
  const membership = useMemo(() => new Set(rounds?.flatMap((r) => r.tasks)), [rounds])
  const anyOther = tasks.some((t) => !membership.has(t.id))
  const iteration = round ? round.id : scope === 'none' && anyOther ? 'none' : ''
  const base = useMemo(
    () =>
      tasks.filter(
        (t) =>
          inFilter(t, filter) &&
          (round ? round.tasks.includes(t.id) : !iteration || !membership.has(t.id))
      ),
    [tasks, filter, iteration, round, membership]
  )
  const index = catalog.index
  const possible = useMemo(
    () => (results ? base.flatMap((t) => index?.linked.get(t.id)?.outputs ?? []) : []),
    [base, index, results]
  )
  const data = useMemo(() => {
    if (!results) return base
    return base.filter((t) => {
      const files = index?.linked.get(t.id)?.outputs
      return kind === '全部'
        ? !!files?.length || hasDelivery(t)
        : files?.some((a) => matchesType(a, kind, medium))
    })
  }, [base, results, kind, medium, index])
  const [sorting, setSorting] = useState<SortingState>(newest)
  const order = sorting[0]
  const field = order.id === '创建' ? '创建' : '更新'
  const columns = useMemo(() => taskColumns(show, catalog, field), [show, catalog, field])
  const [columnVisibility, setColumnVisibility] = useState<VisibilityState>({})
  const [globalFilter, setQuery] = useState('')
  const [columnFilters, setFilters] = useState<ColumnFiltersState>([])
  const [pagination, onPaginationChange] = useState({ pageIndex: 0, pageSize: 10 })
  const resetPage = () => onPaginationChange((p) => ({ ...p, pageIndex: 0 }))
  const statuses = Object.entries(states).map(([value, label]) => ({
    value,
    label,
    tone: value === 'blocked' ? 'suspended' : value,
  }))
  if (model.stats.blocked)
    statuses.splice(2, 0, { value: 'stalled', label: '工序受阻', tone: 'blocked' })
  const owners = Array.from(new Set(data.map((t) => t.owner || '未指定')))
    .sort((a, b) => a.localeCompare(b, 'zh-CN'))
    .map((value) => ({ value, label: value }))
  const cancelled = data.filter((t) => t.state === 'cancelled').length

  // eslint-disable-next-line react-hooks/incompatible-library
  const table = useReactTable({
    data,
    columns,
    state: {
      sorting,
      columnVisibility,
      columnFilters,
      globalFilter,
      pagination,
    },
    enableRowSelection: false,
    enableMultiSort: false,
    getRowId: (t) => t.id,
    autoResetPageIndex: false,
    onSortingChange: (value) => {
      resetPage()
      setSorting((previous) => {
        const next = typeof value === 'function' ? value(previous) : value
        return next.length ? next : newest
      })
    },
    onColumnVisibilityChange: setColumnVisibility,
    getColumnCanGlobalFilter: (c) => c.id === '任务',
    globalFilterFn: (row, _columnId, filterValue) => {
      if (searchMatch(filterValue, row.original.search)) return true
      if (!results) return false
      const files = index?.linked.get(row.original.id)?.outputs
      return (
        !!files &&
        filterFiles(files, { kind, medium, query: fileQuery(row.original, filterValue) })
          .length > 0
      )
    },
    getCoreRowModel: getCoreRowModel(),
    getFilteredRowModel: getFilteredRowModel(),
    getPaginationRowModel: getPaginationRowModel(),
    getSortedRowModel: getSortedRowModel(),
    getFacetedRowModel: getFacetedRowModel(),
    getFacetedUniqueValues: getFacetedUniqueValues(),
    onPaginationChange,
    onGlobalFilterChange: (value) => {
      resetPage()
      setQuery(value)
    },
    onColumnFiltersChange: (value) => {
      resetPage()
      setFilters(value)
    },
  })

  const pageCount = table.getPageCount()
  const onKind = (v: string, sub = '') => {
    setMedium(sub)
    changeKind(v)
    resetPage()
  }
  const view = (next: boolean) => {
    if (next === results) return
    switchView(next)
    onKind('全部')
  }
  useEffect(() => {
    if (pagination.pageIndex > 0 && pagination.pageIndex >= pageCount)
      table.setPageIndex(Math.max(0, pageCount - 1))
  }, [pageCount, pagination.pageIndex, table])

  return (
    <>
      <PageTitle title={titles[filter]}>
        <div className='flex flex-wrap items-center gap-4 text-sm text-muted-foreground'>
          {filter !== 'all' && (
            <Button variant='outline' size='sm' onClick={() => go({ page: 'tasks' })}>
              全部任务
            </Button>
          )}
          <span data-count>{table.getFilteredRowModel().rows.length} 项任务</span>
          {!results &&
            filter === 'all' &&
            !globalFilter &&
            !columnFilters.length &&
            cancelled > 0 && <span>含 {cancelled} 项已取消</span>}
          <div
            className='inline-flex rounded-lg bg-muted p-1'
            role='group'
            aria-label='任务视图'
          >
            {['任务进度', '任务成果'].map((title, i) => (
              <button
                key={title}
                data-view={i ? 'outputs' : 'progress'}
                aria-pressed={!!i === results}
                className={cn(
                  'rounded-md px-4 py-1.5 font-medium hover:text-foreground',
                  !!i === results && 'bg-background text-foreground shadow-sm'
                )}
                onClick={() => view(!!i)}
              >
                {title}
              </button>
            ))}
          </div>
        </div>
      </PageTitle>
      <div className='flex flex-1 flex-col gap-4'>
        <DataTableToolbar
          table={table}
          viewOptions={!results}
          searchPlaceholder={results ? '搜索任务或产物' : '搜索任务、编号或成员'}
          filters={[
            {
              columnId: '状态',
              title: '状态',
              options: statuses,
            },
            {
              columnId: '主责',
              title: '主责',
              options: owners,
            },
          ]}
        >
          {!!rounds?.length && (
            <Choice
              label='选择版本'
              value={iteration}
              className='w-44 [&_select]:h-9 [&_select]:text-sm [&_svg]:top-2.5'
              onChange={(id) => {
                changeScope(id)
                onKind('全部')
              }}
            >
              <option value=''>全部版本</option>
              {rounds.map((r) => (
                <option value={r.id} key={r.id}>
                  {version(r)}
                </option>
              ))}
              {anyOther && <option value='none'>未归入迭代</option>}
            </Choice>
          )}
          <Choice
            label='任务排序'
            value={order.id === field && order.desc ? field : 'custom'}
            className='w-30 [&_select]:h-9 [&_select]:text-sm [&_svg]:top-2.5'
            onChange={(id) => table.setSorting([{ id, desc: true }])}
          >
            <option value='更新'>最近更新</option>
            <option value='创建'>最新创建</option>
            {(order.id !== field || !order.desc) && (
              <option value='custom' disabled>
                {order.id + (order.desc ? '降序' : '升序')}
              </option>
            )}
          </Choice>
        </DataTableToolbar>
        {catalog.error && (
          <p role='alert' className='text-sm text-muted-foreground'>
            {catalog.error}
          </p>
        )}
        {results ? (
          <div className='space-y-4'>
            {round && (
              <details
                data-iteration={round.id}
                className='rounded-lg border px-4 py-3 text-sm text-muted-foreground'
              >
                <summary className='cursor-pointer font-medium text-foreground'>
                  {[round.title, round.state].filter(Boolean).join(' · ') || version(round)}
                </summary>
                <p className='mt-2 leading-6 whitespace-pre-wrap wrap-anywhere'>
                  {round.outcome || round.goal}
                </p>
              </details>
            )}
            <KindFilter files={possible} kind={kind} medium={medium} onChange={onKind} />
            <ResultRows
              tasks={table.getRowModel().rows.map((r) => r.original)}
              field={field}
              catalog={catalog}
              filter={{ kind, medium, query: globalFilter }}
              show={show}
            />
          </div>
        ) : (
          <div className='overflow-hidden rounded-md border'>
            <Table className='table-fixed'>
              <TableHeader>
                {table.getHeaderGroups().map((headerGroup) => (
                  <TableRow key={headerGroup.id}>
                    {headerGroup.headers.map((header) => {
                      return (
                        <TableHead
                          key={header.id}
                          colSpan={header.colSpan}
                          aria-sort={
                            header.column.getIsSorted() === 'desc'
                              ? 'descending'
                              : header.column.getIsSorted() === 'asc'
                                ? 'ascending'
                                : undefined
                          }
                          className={cn(
                            header.column.columnDef.meta?.className,
                            header.column.columnDef.meta?.thClassName
                          )}
                        >
                          {header.isPlaceholder
                            ? null
                            : flexRender(header.column.columnDef.header, header.getContext())}
                        </TableHead>
                      )
                    })}
                  </TableRow>
                ))}
              </TableHeader>
              <TableBody>
                {table.getRowModel().rows?.length ? (
                  table.getRowModel().rows.map((row) => (
                    <TableRow
                      key={row.id}
                      data-task={row.original.id}
                      className='h-[68px] cursor-pointer focus-within:bg-muted/50'
                      onClick={() => show(row.original.id)}
                    >
                      {row.getVisibleCells().map((cell) => (
                        <TableCell
                          key={cell.id}
                          className={cn(
                            cell.column.columnDef.meta?.className,
                            cell.column.columnDef.meta?.tdClassName
                          )}
                        >
                          {flexRender(cell.column.columnDef.cell, cell.getContext())}
                        </TableCell>
                      ))}
                    </TableRow>
                  ))
                ) : (
                  <TableRow>
                    <TableCell colSpan={columns.length} className='h-24 text-center'>
                      没有符合条件的任务
                    </TableCell>
                  </TableRow>
                )}
              </TableBody>
            </Table>
          </div>
        )}
        {pageCount > 0 && <DataTablePagination table={table} />}
        {results &&
          filter === 'all' &&
          !iteration &&
          !columnFilters.length &&
          !globalFilter &&
          index && <LooseFiles index={index} filter={{ kind, medium }} />}
        {results && !!catalog.warnings.length && (
          <details className='text-sm text-muted-foreground'>
            <summary className='cursor-pointer'>文件读取说明</summary>
            {catalog.warnings.map((note) => (
              <p key={note}>{note}</p>
            ))}
          </details>
        )}
      </div>
    </>
  )
}
