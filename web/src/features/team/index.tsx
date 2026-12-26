import { useEffect, useRef, useState, Fragment } from 'react'
import { ArrowLeft, ChevronRight, Search as SearchIcon } from 'lucide-react'
import { Roster } from './roster'
import { TeamUpdates } from './updates'
import { cn } from '@/lib/utils'
import { Button } from '@/components/ui/button'
import { Separator } from '@/components/ui/separator'
import { Tabs, TabsList, TabsTrigger } from '@/components/ui/tabs'
import {
  Age,
  Blank,
  MemberAvatar,
  PageTitle,
  ReportLabel,
  TaskStatus,
} from '@/components/progress'
import { searchMatch, type Model, type Row, type Show, type Route } from '@/model'

type Props = { model: Model; route: Route; show: Show }
function Job({ row, show, byRole }: { row: Row; show: Show; byRole: boolean }) {
  const { report, role, task: t } = row
  const who = byRole ? report?.agent || (report ? '未署名' : row.label) : role
  const summary = report?.text || row.note || row.focus?.title || t.detail
  const also = byRole ? row.contributors.filter((a) => a !== report) : []
  return (
    <button
      type='button'
      data-task={t.id}
      onClick={() => show(t.id)}
      className='block w-full space-y-2 border-b px-5 py-5 text-start last:border-b-0 hover:bg-accent/60 focus-visible:bg-muted @5xl/content:px-6'
    >
      <div className='flex items-start gap-3'>
        <h3 className='min-w-0 flex-1 text-base leading-6 font-semibold wrap-anywhere'>
          {t.title}
        </h3>
        <TaskStatus task={t} />
        <ChevronRight className='mt-0.5 size-4 shrink-0 text-muted-foreground' />
      </div>
      {byRole && row.focus?.state === 'active' && summary !== row.focus.title && (
        <p className='text-sm font-medium text-blue-700 dark:text-blue-300'>
          当前工序 · {row.focus.title}
        </p>
      )}
      <div className='flex flex-wrap items-center gap-x-2 text-[13px] leading-5 text-muted-foreground'>
        <span>{t.id}</span>
        <span>·</span>
        <span>{who || '未指定岗位'}</span>
        {report ? (
          <>
            <span>·</span>
            <ReportLabel report={report} old={row.prior || !t.live} />
          </>
        ) : (
          <span>· {row.note ? '分工记录' : row.focus ? '工序记录' : '暂无回报'}</span>
        )}
        {(report?.at || row.at) > 0 && <Age at={report?.at || row.at} />}
      </div>
      {summary && (
        <p className='text-[15px] leading-7 whitespace-pre-wrap wrap-anywhere text-foreground/85'>
          {!report && !row.note && !row.focus && '任务进展 · '}
          {summary}
        </p>
      )}
      {also.map((a) => (
        <div key={a.agent} className='border-s-2 ps-3'>
          <div className='flex flex-wrap items-center gap-2 text-[13px] text-muted-foreground'>
            {a.agent || '未署名'} ·{' '}
            <ReportLabel report={a} old={a.at < t.previous || !t.live} />
            <Age at={a.at} />
          </div>
          <p className='mt-1 text-[15px] leading-7 whitespace-pre-wrap wrap-anywhere'>
            {a.text}
          </p>
        </div>
      ))}
    </button>
  )
}

// Uses the upstream Chats layout. Selecting a member never truncates their job list.
export function Team({ model, route, show }: Props) {
  const [search, setSearch] = useState('')
  const [group, setGroup] = useState(
    route.update
      ? 'updates'
      : route.byRole === false ||
          route.member?.startsWith('a:') ||
          (!model.roles.length && model.members.length)
        ? 'agents'
        : 'roles'
  )
  const [overview, setOverview] = useState(!route.member)
  const byRole = group === 'roles'
  const users = group === 'updates' ? [] : byRole ? model.roles : model.members
  const [key, setKey] = useState(route.member ?? users[0]?.key)
  const [mobileSelected, setMobileSelected] = useState(!!route.member)
  const list = useRef<HTMLDivElement>(null)
  const jobs = useRef<HTMLDivElement>(null)
  const filtered = users.filter((m) =>
    searchMatch(
      search,
      [
        m.name,
        m.profile?.group,
        m.profile?.mission,
        ...(m.profile?.aliases ?? []),
        ...m.rows.map((r) =>
          [
            r.role,
            ...r.contributors.map((a) => a.agent),
            r.report?.agent,
            r.task.title,
            r.task.id,
          ].join(' ')
        ),
      ].join(' ')
    )
  )
  const selectedUser = filtered.find((m) => m.key === key) ?? filtered[0]
  const rows = selectedUser?.rows ?? []
  const open = selectedUser?.open ?? []
  const rest = rows.filter((r) => !open.includes(r))
  useEffect(() => {
    list.current?.querySelector('[aria-pressed=true]')?.scrollIntoView({ block: 'nearest' })
  }, [selectedUser?.key])
  useEffect(() => {
    if (!route.job || !jobs.current) return
    const row = Array.from(jobs.current.querySelectorAll<HTMLElement>('[data-task]')).find(
      (el) => el.dataset.task === route.job
    )
    if (row && row.getBoundingClientRect().bottom > jobs.current.getBoundingClientRect().bottom)
      row.scrollIntoView({ block: 'center' })
  }, [route.job])
  return (
    <>
      <PageTitle title={byRole && !overview ? '岗位分工' : '团队角色'}>
        <Tabs
          value={group}
          onValueChange={(v) => {
            setGroup(v)
            setOverview(true)
            setKey((v === 'roles' ? model.roles : model.members)[0]?.key)
            setSearch('')
            setMobileSelected(false)
          }}
        >
          <TabsList aria-label='分组方式'>
            <TabsTrigger className='px-4' value='roles'>
              按岗位
            </TabsTrigger>
            <TabsTrigger className='px-4' value='agents'>
              按成员
            </TabsTrigger>
            <TabsTrigger className='px-4' value='updates' data-team-updates>
              团队动态
            </TabsTrigger>
          </TabsList>
        </Tabs>
      </PageTitle>
      {group === 'updates' ? (
        <TeamUpdates model={model} initial={route.update} show={show} />
      ) : byRole && overview ? (
        <Roster
          roles={filtered}
          total={users.length}
          search={search}
          update={setSearch}
          select={(k) => {
            setKey(k)
            setMobileSelected(true)
            setOverview(false)
            window.scrollTo(0, 0)
          }}
        />
      ) : (
        <section className='flex h-[calc(100svh-176px)] min-h-80 gap-5'>
          <div
            className={cn(
              'flex w-full flex-col gap-2 @2xl/content:w-56 @4xl/content:w-64 @6xl/content:w-72',
              mobileSelected && selectedUser && '@max-2xl/content:hidden'
            )}
          >
            {byRole && (
              <Button
                variant='ghost'
                className='shrink-0 justify-start'
                onClick={() => setOverview(true)}
              >
                <ArrowLeft /> 全部岗位
              </Button>
            )}
            <label
              className={cn(
                'focus-within:ring-1 focus-within:ring-ring focus-within:outline-hidden',
                'flex h-10 w-full shrink-0 items-center gap-2 rounded-md border border-border ps-3'
              )}
            >
              <SearchIcon size={16} className='text-muted-foreground' />
              <span className='sr-only'>查找成员或任务</span>
              <input
                type='search'
                className='me-2 min-w-0 flex-1 bg-inherit text-sm focus-visible:outline-hidden'
                placeholder='查找成员、岗位或任务'
                value={search}
                onChange={(e) => setSearch(e.target.value)}
              />
            </label>
            <div className='overflow-y-auto overscroll-contain pe-1' ref={list}>
              {filtered.map((member) => {
                const active = member.key === selectedUser?.key
                const job = member.open[0] ?? member.rows[0]
                return (
                  <Fragment key={member.key}>
                    <button
                      type='button'
                      data-person={member.key}
                      aria-pressed={active}
                      onClick={() => {
                        setKey(member.key)
                        setMobileSelected(true)
                      }}
                      className={cn(
                        'group flex w-full items-center gap-3 rounded-md px-2 py-3 text-start text-sm hover:bg-accent hover:text-accent-foreground',
                        active && '@2xl/content:bg-muted'
                      )}
                    >
                      <MemberAvatar name={member.name} />
                      <div className='min-w-0 flex-1'>
                        <div className='flex items-center gap-2'>
                          <span
                            className='truncate text-[15px] font-semibold'
                            title={member.name}
                          >
                            {member.name}
                          </span>
                          {!!member.open.length && (
                            <span
                              data-tone='active'
                              className='status-count ms-auto shrink-0 text-[13px]'
                            >
                              {member.open.length} 项
                            </span>
                          )}
                        </div>
                        <span
                          className='mt-1 block truncate leading-5 text-muted-foreground'
                          title={member.open[0]?.task.title || job?.task.title}
                        >
                          {member.open[0]?.task.title ||
                            (byRole ? '暂无在办任务' : job?.task.title)}
                        </span>
                      </div>
                    </button>
                    <Separator className='my-1' />
                  </Fragment>
                )
              })}
              {!filtered.length && (
                <Blank>
                  {search
                    ? '没有匹配项'
                    : byRole
                      ? '暂无岗位记录'
                      : '暂无署名记录，可切换到按岗位查看'}
                </Blank>
              )}
            </div>
          </div>
          {selectedUser && (
            <div
              className={cn(
                'flex min-w-0 flex-1 flex-col overflow-hidden rounded-lg border bg-background shadow-xs',
                !mobileSelected && '@max-2xl/content:hidden'
              )}
            >
              <div className='flex flex-none items-center justify-between gap-3 border-b bg-card px-5 py-4'>
                <Button
                  size='icon'
                  variant='ghost'
                  className='-ms-2 @2xl/content:hidden'
                  aria-label='返回成员列表'
                  onClick={() => (byRole ? setOverview(true) : setMobileSelected(false))}
                >
                  <ArrowLeft />
                </Button>
                <MemberAvatar name={selectedUser.name} />
                <h2
                  data-person-name
                  className='min-w-0 flex-1 truncate font-semibold'
                  title={selectedUser.name}
                >
                  {selectedUser.name}
                </h2>
                <span
                  className='shrink-0 text-sm text-muted-foreground'
                  title='按任务状态和最后一次回报归类，不表示成员在线'
                >
                  在办 {open.length} · 共 {rows.length} 项
                </span>
              </div>
              <div
                className='min-h-0 flex-1 overflow-y-auto overscroll-contain'
                key={selectedUser.key}
                data-jobs
                ref={jobs}
              >
                {selectedUser.profile && (
                  <div className='space-y-2 border-b bg-muted/30 px-5 py-4 text-[15px] leading-7'>
                    <p>{selectedUser.profile.mission}</p>
                    {(selectedUser.profile.deliverables || selectedUser.profile.review) && (
                      <details className='text-sm leading-6 text-muted-foreground'>
                        <summary className='cursor-pointer'>交付与复核</summary>
                        <p className='mt-1'>{selectedUser.profile.deliverables}</p>
                        <p>{selectedUser.profile.review}</p>
                      </details>
                    )}
                  </div>
                )}
                {!open.length && <Blank>暂无在办任务</Blank>}
                {open.map((row) => (
                  <Job key={row.task.id} row={row} show={show} byRole={byRole} />
                ))}
                {rest.length > 0 && (
                  <div className='bg-muted/50 px-5 py-2.5 text-sm text-muted-foreground'>
                    其他参与记录 · {rest.length}
                  </div>
                )}
                {rest.map((row) => (
                  <Job key={row.task.id} row={row} show={show} byRole={byRole} />
                ))}
              </div>
            </div>
          )}
        </section>
      )}
    </>
  )
}
