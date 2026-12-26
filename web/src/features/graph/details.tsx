import type { ReactNode } from 'react'
import { ArrowUpRight, ChevronRight, Files, GitBranch, PanelRightClose } from 'lucide-react'
import { Age, StepMeter, TaskStatus } from '@/components/progress'
import {
  eventLabels,
  historyLabels,
  phases,
  phaseTone,
  stamp,
  type Show,
  type Row,
  type Task,
  type Stage,
  type ProjectNote,
} from '@/model'
import { FileList, Cover } from '../library'
import { emptyTask, sectionOf, version, type Asset } from '../library/data'
import type { Catalog } from '../library/use-catalog'
import {
  affectedStages,
  currentStep,
  downstream,
  noteKinds,
  relations,
  roleKey,
  selectedFiles,
  stageState,
  type Network,
  type Picked,
} from './network'
import { statusName } from './board'

export type Follow = (pick: Picked) => void
type Props = {
  pick: Picked
  net: Network
  project: string
  catalog: Catalog
  go: Follow
  show: Show
  otherOpen: boolean
  close: () => void
}
const typeName = {
  project: '项目',
  role: '岗位',
  bucket: '任务分组',
  task: '任务',
  files: '文件',
  shared: '关联文件',
  step: '工序',
  notes: '项目记录',
  note: '项目记录',
}
function Part({
  title,
  action,
  children,
}: {
  title: string
  action?: ReactNode
  children: ReactNode
}) {
  return (
    <section className='graph-section'>
      <div className='graph-caption'>
        <h3>{title}</h3>
        {action}
      </div>
      {children}
    </section>
  )
}
function Heading({ title, children }: { title: string; children?: ReactNode }) {
  return (
    <div className='graph-heading'>
      <h2>{title}</h2>
      {children && <div>{children}</div>}
    </div>
  )
}
function Text({ value }: { value?: string }) {
  if (!value) return null
  if (value.length > 126)
    return (
      <details className='graph-text'>
        <summary>
          <span>{value.slice(0, 100)}…</span>
          <em>展开</em>
        </summary>
        <p>{value}</p>
      </details>
    )
  return <p className='graph-text'>{value}</p>
}
function Link({
  title,
  meta,
  click,
  asset,
  label,
  children,
}: {
  title: string
  meta?: ReactNode
  click: () => void
  asset?: Asset
  label?: string
  children?: ReactNode
}) {
  return (
    <button className='graph-row' onClick={click} title={label ?? title}>
      {asset && <Cover asset={asset} />}
      <span className='min-w-0 flex-1'>
        <b>{title}</b>
        {meta && <span className='graph-sub'>{meta}</span>}
        {children}
      </span>
      <ChevronRight className='shrink-0 text-muted-foreground' size={15} />
    </button>
  )
}
function taskAsset(net: Network, id: string) {
  return net.index?.linked.get(id)?.outputs[0]
}
function RoleTask({
  net,
  row,
  go,
  full,
}: {
  net: Network
  row: Row
  go: Follow
  full?: boolean
}) {
  const { task: t, focus, contributors, label } = row
  const profile = net.byRole.get(roleKey(row.role))?.profile
  const agents = Array.from(
    new Set(
      [
        ...contributors.filter((a) => a.at >= t.previous).map((a) => a.agent),
        ...t.assigned.filter((a) => a.role === row.role).map((a) => a.agent),
      ].filter(
        (s) => s && s !== row.role && s !== profile?.id && !profile?.aliases?.includes(s)
      )
    )
  )
  const now = focus?.title || (!row.prior && row.report?.text) || row.note || t.detail
  return (
    <Link
      title={t.title}
      asset={taskAsset(net, t.id)}
      meta={
        <>
          <TaskStatus task={t} />
          <span>{t.id}</span>
          <span>{label}</span>
        </>
      }
      click={() => go({ type: 'task', id: t.id })}
    >
      {full && now && now !== t.title && <span className='graph-brief'>{now}</span>}
      {full && agents.length > 0 && <span className='graph-agent'>{agents.join('、')}</span>}
    </Link>
  )
}
function recordState(n: ProjectNote) {
  const known: Record<string, string> = {
    approved: '已批准',
    accepted: '已采纳',
    active: '生效中',
    open: '进行中',
    closed: '已关闭',
    decided: '已决定',
    rejected: '已驳回',
    resolved: '已解决',
    recorded: '已记录',
    done: '已完成',
    proposed: '待决定',
    draft: '草稿',
    superseded: '已替换',
    implemented: '已执行',
    pending: '待处理',
    archived: '已归档',
  }
  return n.archived ? '已归档' : known[n.state] || n.state
}
function Content({ pick, net, project, catalog, go, show, otherOpen }: Props) {
  const task = (t: Task, meta?: string, key = t.id) => (
    <Link
      key={key}
      title={t.title}
      asset={taskAsset(net, t.id)}
      meta={
        <>
          {meta && <span>{meta}</span>}
          <span>{t.id}</span>
          <TaskStatus task={t} />
        </>
      }
      click={() => go({ type: 'task', id: t.id })}
    />
  )
  const record = (n: ProjectNote) => (
    <Link
      key={n.id}
      title={n.title}
      meta={[noteKinds[n.kind], n.id, recordState(n)].filter(Boolean).join(' · ')}
      click={() => go({ type: 'note', id: n.id })}
    />
  )
  const role = (name: string, part: string) => {
    if (!name) return null
    const key = roleKey(name)
    return net.byRole.has(key) ? (
      <button className='graph-inline' onClick={() => go({ type: 'role', key })}>
        {part} · {name}
      </button>
    ) : (
      <span>
        {part} · {name}
      </span>
    )
  }
  if (pick.type === 'project') {
    const it = net.iteration
    const valid = net.tasks.filter((t) => t.state !== 'cancelled')
    const stuck = net.tasks.filter((t) => t.stuck)
    return (
      <>
        <Heading title={it?.title || project}>
          {it && <span>{version(it)}</span>}
          <span>{net.roles.length} 个岗位</span>
          <span>
            完成 {valid.filter((t) => t.state === 'done').length} / {valid.length}
          </span>
        </Heading>
        <Text value={it?.outcome || it?.goal} />
        {!!stuck.length && (
          <Part title={'受阻与暂停 · ' + stuck.length}>{stuck.map((t) => task(t))}</Part>
        )}
        <Part title='岗位'>
          {net.roles.map((m) => (
            <Link
              key={m.key}
              title={m.name}
              meta={m.open.length + ' 项在办'}
              click={() => go({ type: 'role', key: m.key })}
            />
          ))}
        </Part>
        {!!net.notes.length && (
          <Link
            title='项目记录'
            meta={net.notes.length + ' 条'}
            click={() => go({ type: 'notes' })}
          />
        )}
      </>
    )
  }
  if (pick.type === 'role') {
    const m = net.byRole.get(pick.key)
    if (!m) return <p>这个岗位已移出项目。</p>
    const other = m.rows.filter((r) => !m.open.includes(r))
    return (
      <>
        <Heading title={m.name}>
          <span>{m.profile?.group || '项目岗位'}</span>
          <span>{m.open.length} 项在办</span>
        </Heading>
        {m.open.length > 0 ? (
          <div data-role-open={m.name}>
            {m.open.map((row) => (
              <RoleTask key={row.task.id} net={net} row={row} full go={go} />
            ))}
          </div>
        ) : (
          <p className='graph-text'>当前没有在办任务。</p>
        )}
        {other.length > 0 && (
          <details className='graph-more' open={otherOpen || m.open.length === 0}>
            <summary>其他参与记录 · {other.length}</summary>
            {other.map((row) => (
              <RoleTask key={row.task.id} net={net} row={row} go={go} />
            ))}
          </details>
        )}
        {m.profile && (
          <Part title='岗位职责'>
            <Text value={m.profile.mission} />
            {m.profile.deliverables && <Text value={'交付 · ' + m.profile.deliverables} />}
          </Part>
        )}
      </>
    )
  }
  if (pick.type === 'bucket') {
    const items = net.buckets.find((b) => b.state === pick.state)?.tasks ?? []
    return (
      <>
        <Heading title={pick.state === 'blocked' ? '受阻与暂停' : statusName[pick.state]}>
          {items.length} 项任务
        </Heading>
        {items.map((t) => task(t, t.owner))}
      </>
    )
  }
  if (pick.type === 'notes')
    return (
      <>
        <Heading title='项目记录'>{net.notes.length} 条记录</Heading>
        {net.notes.map(record)}
      </>
    )
  if (pick.type === 'note') {
    const note = net.byNote.get(pick.id)
    if (!note) return <p>当前范围内已没有这条记录。</p>
    const refs = net.notes.filter(
      (n) => n !== note && (n.links.includes(note.id) || note.links.includes(n.id))
    )
    const related = net.tasks.filter((t) => net.attachedNotes.get(t.id)?.includes(note))
    return (
      <>
        <Heading title={note.title}>
          {[noteKinds[note.kind], note.id, recordState(note)].filter(Boolean).join(' · ')}
        </Heading>
        {note.at > 0 && <div className='graph-date'>{stamp(note.at, true)}</div>}
        <p className='graph-text'>{note.text}</p>
        {!!related.length && <Part title='关联任务'>{related.map((t) => task(t))}</Part>}
        {!!refs.length && <Part title='关联记录'>{refs.map(record)}</Part>}
      </>
    )
  }
  const t = net.byId.get(pick.id)
  if (!t) return <p>当前范围内已没有这项任务。</p>
  const id = t.id
  const files = net.index?.linked.get(id) ?? emptyTask
  const step = (s: Stage) => go({ type: 'step', id, step: s.id })
  const complete = (
    <button className='graph-inline' onClick={() => show(id, 'outputs')}>
      全部文件 <ArrowUpRight size={14} />
    </button>
  )
  const gallery = (items: Asset[], strip = false) =>
    net.index && items.length > 0 ? (
      <FileList index={net.index} task={t} files={items} strip={strip} limit={strip ? 2 : 10} />
    ) : null
  const warning = catalog.error || catalog.warnings[0]
  const status = warning ? (
    <div className='graph-warning'>{warning}</div>
  ) : catalog.loading ? (
    <p className='graph-date'>正在读取任务文件…</p>
  ) : null
  if (pick.type === 'files' || pick.type === 'shared') {
    const items = selectedFiles(net, pick)
    const other = pick.type === 'shared' ? net.byId.get(pick.other) : undefined
    const stage =
      pick.type === 'files' && pick.step ? t.stages.find((s) => s.id === pick.step) : undefined
    const title = other
      ? '关联文件'
      : stage
        ? stage.title
        : pick.type === 'files' && pick.kind
          ? pick.kind
          : items.length
            ? '任务文件'
            : '交付说明'
    return (
      <>
        <Heading title={title}>
          <span>{id}</span>
          <span>{items.length} 份文件</span>
          {complete}
        </Heading>
        {status}
        {items.length > 0 ? (
          gallery(items)
        ) : (
          <Text
            value={t.changes || t.verdict || (!catalog.loading ? '暂无可预览文件。' : '')}
          />
        )}
        {items.length === 1 && <Text value={sectionOf(items[0], id) + ' · ' + items[0].path} />}
        <Part title='所属任务'>
          {task(t)}
          {other && task(other, '关联')}
          {stage && <Link title={stage.title} meta='查看工序' click={() => step(stage)} />}
        </Part>
      </>
    )
  }
  const flow = (s: Stage, label: string) => (
    <Link
      title={s.title}
      meta={[label, s.role, statusName[stageState(t, s)]].filter(Boolean).join(' · ')}
      click={() => step(s)}
    />
  )
  if (pick.type === 'step') {
    const pos = t.stages.findIndex((s) => s.id === pick.step)
    const s = t.stages[pos]
    if (!s) return <p>当前任务已没有这道工序。</p>
    const before = t.stages[pos - 1],
      after = t.stages[pos + 1]
    const items = files.steps.get(s.id) ?? []
    const events = t.events.filter((e) => e.id === s.id)
    const pending = t.stuck && t.step === s ? affectedStages(t) : []
    return (
      <>
        <Heading title={s.title}>
          <span className='status-ink font-medium' data-tone={stageState(t, s)}>
            {statusName[stageState(t, s)]}
          </span>
          <span>
            第 {pos + 1} / {t.stages.length} 道{s.optional ? ' · 可选' : ''}
          </span>
          {role(s.role, '负责')}
        </Heading>
        {pending.length > 0 && (
          <div className='graph-warning'>后面还有 {pending.length} 道未开始的工序。</div>
        )}
        <Text value={s.note} />
        {items.length > 0 && (
          <Part
            title={'工序文件 · ' + items.length}
            action={
              <button
                className='graph-inline'
                onClick={() => go({ type: 'files', id, step: s.id })}
              >
                查看全部
              </button>
            }
          >
            {gallery(items, true)}
          </Part>
        )}
        {status}
        {(before || after) && (
          <Part title='工序顺序'>
            {before && flow(before, '上一步')}
            {after && flow(after, after.role && after.role !== s.role ? '交接给' : '下一步')}
          </Part>
        )}
        <Part title='所属任务'>{task(t)}</Part>
        {events.length > 0 && (
          <Part title='工序记录'>
            {events.map((e, i) => (
              <div key={i} className='graph-log'>
                <span>
                  {eventLabels[e.action] ?? e.action} · {stamp(e.at)}
                </span>
                <Text value={e.note} />
              </div>
            ))}
          </Part>
        )}
      </>
    )
  }
  const s = currentStep(t)
  const links = relations(net, id)
  const related = net.attachedNotes.get(id) ?? []
  const downstreamTasks = t.stuck ? downstream(net, id) : []
  const pending = affectedStages(t)
  const agents = t.reports.filter((r) => r.at >= t.previous)
  const iterations = net.rounds.filter((r) => r.tasks.includes(id))
  return (
    <>
      <Heading title={t.title}>
        <TaskStatus task={t} />
        <span>{id}</span>
        {t.updated > 0 && <Age at={t.updated} />}
      </Heading>
      <div className='graph-owners'>
        {role(t.owner, '主责')}
        {role(t.reviewer, '复核')}
      </div>
      {t.stuck && (
        <div className='graph-warning'>
          {t.reason || t.step?.note || '这项任务已暂停。'}
          {pending.length > 0 && <div>后续 {pending.length} 道工序未开始</div>}
          {downstreamTasks.length > 0 && (
            <div>涉及 {downstreamTasks.length} 项未完成的后续任务</div>
          )}
        </div>
      )}
      {s && (
        <button className='graph-meter' onClick={() => step(s)}>
          <span>
            <GitBranch size={15} />
            {t.step ? '当前工序' : '最后工序'} · {s.title}
            <ChevronRight size={15} />
          </span>
          <StepMeter task={t} />
        </button>
      )}
      <div className='graph-actions'>
        <button onClick={() => show(id)}>
          任务详情 <ArrowUpRight size={15} />
        </button>
        <button onClick={() => show(id, 'outputs')}>
          <Files size={15} />
          全部文件{files.files.length ? ' ' + files.files.length : ''}
        </button>
      </div>
      {files.outputs.length > 0 && (
        <Part
          title={'任务产物 · ' + files.outputs.length}
          action={
            <button className='graph-inline' onClick={() => go({ type: 'files', id })}>
              查看全部
            </button>
          }
        >
          {gallery(files.outputs, true)}
        </Part>
      )}
      {status}
      <Part title={t.state === 'done' || t.state === 'review' ? '交付说明' : '当前进展'}>
        <Text value={t.detail || t.goal || '暂无说明'} />
        {!!iterations.length && (
          <p className='graph-date'>{iterations.map(version).join('、')}</p>
        )}
      </Part>
      {!!links.length && (
        <Part title='任务关系'>
          {links.map((r, i) => (
            <div key={i}>
              {task(r.other, r.label)}
              {!!r.files.length && (
                <button
                  className='graph-inline'
                  onClick={() => go({ type: 'shared', id, other: r.other.id })}
                >
                  查看关联的 {r.files.length} 份文件
                </button>
              )}
            </div>
          ))}
        </Part>
      )}
      {!!related.length && <Part title='项目记录'>{related.map(record)}</Part>}
      {!!agents.length && (
        <Part
          title='岗位回报'
          action={
            <button className='graph-inline' onClick={() => show(id, 'reports')}>
              全部回报
            </button>
          }
        >
          {agents.slice(0, 3).map((r, i) => (
            <div className='graph-log' key={i}>
              <span>
                {[r.role, r.agent !== r.role ? r.agent : ''].filter(Boolean).join(' · ')}
                <span className='status-ink ms-2' data-tone={phaseTone[r.phase]}>
                  {phases[r.phase]}
                </span>
              </span>
              <Text value={r.text} />
            </div>
          ))}
        </Part>
      )}
      {!!t.history.length && (
        <Part
          title='最近记录'
          action={
            <button className='graph-inline' onClick={() => show(id)}>
              完整记录
            </button>
          }
        >
          {t.history
            .slice(-3)
            .reverse()
            .map((e, i) => (
              <div key={i} className='graph-log'>
                <span>
                  {historyLabels[e.action] ?? e.action} · {stamp(e.at)}
                </span>
                <Text value={e.note} />
              </div>
            ))}
        </Part>
      )}
    </>
  )
}
export function Inspector(props: Props) {
  const { pick, close } = props
  return (
    <aside className='graph-inspector' aria-label='节点详情' data-details={pick.type}>
      <div className='graph-detail-header'>
        <span>{typeName[pick.type]}详情</span>
        <button title='收起详情' aria-label='收起详情' onClick={close}>
          <PanelRightClose size={17} />
        </button>
      </div>
      <div className='graph-detail-scroll'>
        <Content {...props} />
      </div>
    </aside>
  )
}
