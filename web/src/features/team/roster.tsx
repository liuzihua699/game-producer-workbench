import { ChevronRight, Search } from 'lucide-react'
import { Age, Blank, MemberAvatar, ReportLabel } from '@/components/progress'
import type { Member, Row } from '@/model'

function latest(row: Row) {
  const report = row.contributors.find(
    (r) => r.at >= row.task.previous && r.phase !== 'done' && r.phase !== 'paused'
  )
  const step = row.focus?.state === 'active' ? row.focus.title : ''
  const detail =
    step || report?.text || row.note || (row.label === '复核' ? '等待复核' : row.task.detail)
  return { report, detail, at: report?.at ?? row.focus?.at ?? 0 }
}

export function Roster({
  roles,
  total,
  search,
  update,
  select,
}: {
  roles: Member[]
  total: number
  search: string
  update: (v: string) => void
  select: (key: string) => void
}) {
  const cols =
    'grid grid-cols-[minmax(125px,0.75fr)_minmax(0,2fr)_20px] items-center gap-3 px-4 @3xl/content:grid-cols-[minmax(172px,1fr)_minmax(0,2.6fr)_130px_20px] @5xl/content:grid-cols-[minmax(192px,1fr)_minmax(0,2.5fr)_150px_90px_20px] @5xl/content:px-5'
  return (
    <>
      <div className='mb-4 flex flex-wrap items-center justify-between gap-3'>
        <label className='flex h-10 w-full max-w-[340px] items-center gap-2 rounded-md border ps-3 focus-within:ring-1 focus-within:ring-ring'>
          <Search size={16} className='text-muted-foreground' />
          <input
            type='search'
            aria-label='查找岗位、成员或任务'
            className='me-2 min-w-0 flex-1 bg-transparent text-sm outline-none'
            value={search}
            onChange={(e) => update(e.target.value)}
            placeholder='查找岗位、成员或任务'
          />
        </label>
        <div className='text-sm text-muted-foreground'>
          {search ? '匹配 ' + roles.length + ' / ' + total : '共 ' + total} 个岗位　
          {roles.filter((r) => r.open.length).length} 个有在办任务
        </div>
      </div>
      <div className='overflow-hidden rounded-lg border bg-card'>
        <div className={cols + ' h-11 border-b bg-muted/40 text-sm text-muted-foreground'}>
          <span>团队角色</span>
          <span>当前工作</span>
          <span className='@max-3xl/content:hidden'>最近回报人</span>
          <span className='@max-5xl/content:hidden'>更新</span>
        </div>
        {roles.map((m) => {
          const row = m.open[0]
          const info = row && latest(row)
          const summary = info?.detail || m.profile?.mission || ''
          return (
            <button
              key={m.key}
              type='button'
              data-role={m.key}
              data-person={m.key}
              onClick={() => select(m.key)}
              className={
                cols +
                ' group w-full border-b py-4 text-start last:border-0 hover:bg-muted/55 focus-visible:bg-muted'
              }
            >
              <div className='flex min-w-0 items-center gap-3'>
                <div className='@max-3xl/content:hidden'>
                  <MemberAvatar name={m.name} />
                </div>
                <div className='min-w-0'>
                  <div
                    data-person-name
                    className='truncate text-base font-semibold'
                    title={m.name}
                  >
                    {m.name}
                  </div>
                  <div className='mt-1 truncate text-[13px] text-muted-foreground'>
                    {m.profile?.group && m.profile.group + ' · '}
                    {m.open.length ? (
                      <span data-tone='active' className='status-ink font-medium'>
                        {m.open.length} 项在办
                      </span>
                    ) : m.rows.length ? (
                      m.rows.length + ' 项参与'
                    ) : (
                      '暂无任务'
                    )}
                  </div>
                </div>
              </div>
              <div className='min-w-0 pe-3'>
                {row ? (
                  <div className='truncate text-[15px] font-medium' title={row.task.title}>
                    {row.task.title}
                  </div>
                ) : (
                  <div className='text-[15px] text-muted-foreground'>暂无在办任务</div>
                )}
                {summary && (
                  <p className='mt-1 truncate text-sm text-muted-foreground' title={summary}>
                    {summary}
                  </p>
                )}
                {info?.report?.agent && (
                  <p className='mt-1 truncate text-[13px] text-muted-foreground @3xl/content:hidden'>
                    {info.report.agent} · <Age at={info.report.at} />
                  </p>
                )}
              </div>
              <div className='min-w-0 text-sm @max-3xl/content:hidden'>
                {info?.report ? (
                  <>
                    <div className='truncate' title={info.report.agent}>
                      {info.report.agent || '未署名'}
                    </div>
                    <div className='mt-1 text-[13px] text-muted-foreground'>
                      <ReportLabel report={info.report} />
                    </div>
                  </>
                ) : (
                  <span className='text-muted-foreground'>{row ? '暂无新回报' : '—'}</span>
                )}
              </div>
              <div className='text-sm text-muted-foreground @max-5xl/content:hidden'>
                {info?.at ? <Age at={info.at} /> : '—'}
              </div>
              <ChevronRight className='size-4 text-muted-foreground group-hover:text-foreground' />
            </button>
          )
        })}
        {!roles.length && <Blank>{search ? '没有匹配的岗位' : '暂无岗位记录'}</Blank>}
      </div>
    </>
  )
}
