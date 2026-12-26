import { MemberAvatar, Age, Blank, ReportLabel } from '@/components/progress'
import { type Member, type Model, type Navigate } from '@/model'

// The dashboard's "Recent Sales" list is a one-row summary per contributor.
// The team view expands that same member into their complete list of jobs.
export function RecentReports({ model, go }: { model: Model; go: Navigate }) {
  const choose = (m: Member) =>
    m.rows.find((r) => r.report && (m.agent || !r.report.agent)) ?? m.open[0] ?? m.rows[0]
  const members = model.members.length
    ? [
        ...model.members,
        ...model.roles.filter((m) => m.rows.some((r) => r.report && !r.report.agent)),
      ]
    : model.roles
  const available = members
    .filter((m) => !!choose(m))
    .sort((a, b) => choose(b).at - choose(a).at)
  if (!available.length) return <Blank>还没有成员分工记录</Blank>
  return (
    <div>
      {available.slice(0, 5).map((member) => {
        const row = choose(member)
        const note = row.report?.text || row.note || row.task.detail || row.task.title
        const role = row.role || member.name
        const headline = note.match(/^.{9,52}?[。！？](?=.|$)/u)?.[0] ?? note
        return (
          <button
            key={member.key}
            type='button'
            data-member={member.key}
            onClick={() =>
              go({ page: 'team', byRole: !member.agent, member: member.key, job: row.task.id })
            }
            className='flex h-[88px] w-full items-center gap-3 rounded-lg px-2 text-start hover:bg-accent focus-visible:bg-accent'
            title={member.name + ' · ' + row.task.title + '\n' + note}
          >
            <MemberAvatar name={member.name} />
            <div className='min-w-0 flex-1 space-y-1'>
              <div className='flex items-center gap-2'>
                <span className='truncate text-base font-semibold'>{role}</span>
                {member.agent && role !== member.name && (
                  <span className='shrink-0 max-w-[44%] truncate text-sm text-muted-foreground @max-4xl/content:hidden'>
                    {member.name}
                  </span>
                )}
                <span className='ms-auto shrink-0'>
                  <Age at={row.at} />
                </span>
              </div>
              <p className='line-clamp-2 text-sm leading-[21px] text-pretty wrap-anywhere text-muted-foreground'>
                {row.report && (
                  <span className='me-2'>
                    <ReportLabel report={row.report} old={row.prior || !row.task.live} />
                  </span>
                )}
                {headline}
              </p>
            </div>
          </button>
        )
      })}
    </div>
  )
}
