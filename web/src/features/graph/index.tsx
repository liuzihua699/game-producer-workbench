import { useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react'
import {
  ArrowLeft,
  BriefcaseBusiness,
  ChevronsDownUp,
  ChevronsUpDown,
  ListChecks,
  PanelRightOpen,
  Workflow,
} from 'lucide-react'
import type { Model, Show } from '@/model'
import { Choice } from '../library'
import { version } from '../library/data'
import type { Catalog } from '../library/use-catalog'
import { Board, type BoardMemory } from './board'
import {
  currentStep,
  initial,
  network,
  stableKey,
  type Area,
  type Mode,
  type Network,
  type Picked,
} from './network'
import { layout, type Item } from './layouts'
import { Inspector } from './details'
import { Finder } from './search'
type Props = { model: Model; project: string; show: Show; catalog: Catalog }
type Page = {
  area: Area
  mode: Mode
  pick: Picked
  expanded: Set<string>
  memory: BoardMemory
  serial: number
  spot?: string
  panel?: 'on' | 'off' | 'auto'
}
function makeTree(net: Network, mode: Mode, serial: number, pick = initial(net, mode)): Page {
  return {
    area: { type: 'tree' },
    mode,
    pick,
    expanded: new Set([stableKey(pick)]),
    memory: {},
    serial,
  }
}
function inScope(net: Network, area: Area) {
  return (
    area.type === 'tree' ||
    (area.type === 'map'
      ? !!net.tasks.length
      : area.type === 'note'
        ? net.byNote.has(area.id)
        : net.byId.has(area.id))
  )
}
const viewTitle = (v: Page) =>
  v.area.type === 'tree'
    ? v.mode === 'roles'
      ? '岗位树'
      : '任务树'
    : v.area.type === 'map'
      ? '任务全图'
      : v.area.type === 'flow'
        ? '工序流程'
        : v.area.type === 'note'
          ? '项目记录'
          : '任务关系'
function Workspace({
  net,
  project,
  show,
  catalog,
  round,
  filter,
  mode,
  setMode,
}: {
  net: Network
  round: string
  filter: (id: string) => void
  mode: Mode
  setMode: (m: Mode) => void
} & Omit<Props, 'model'>) {
  const seq = useRef(0)
  const [v, set] = useState<Page>(() => makeTree(net, mode, 0))
  const { area, expanded } = v
  const tree = area.type === 'tree'
  const map = area.type === 'map'
  const [panel, setPanel] = useState<'on' | 'off' | 'auto'>('auto')
  const holder = useRef<HTMLDivElement>(null)
  const [narrow, shrink] = useState(() => window.innerWidth < 1240)
  const showPanel = panel === 'on' || (panel === 'auto' && !narrow)
  const [focus, locate] = useState(0)
  const history = useRef<Page[]>([])
  const previous = history.current.at(-1)
  const diagram = useMemo(
    () => layout(net, area, mode, expanded, project),
    [net, area, mode, expanded, project]
  )
  const pick =
    map && (v.pick.type !== 'task' || !net.byId.has(v.pick.id))
      ? (diagram.items.find((n) => n.id === diagram.start)?.pick ?? v.pick)
      : v.pick
  const node =
    diagram.items.find((n) => n.id === stableKey(pick)) ??
    (pick.type === 'files' && pick.file
      ? diagram.items.find(
          (n) => n.icon === 'files' && n.cover?.kind === net.index?.byId.get(pick.file!)?.kind
        )
      : undefined)
  const selected =
    tree && v.spot && diagram.items.some((d) => d.id === v.spot)
      ? v.spot
      : (node?.id ?? diagram.start)
  const t = tree || map || area.type === 'note' ? undefined : net.byId.get(area.id)
  const current = t ? currentStep(t) : undefined
  useLayoutEffect(() => {
    const root = holder.current
    if (!root) return
    const resize = () => shrink(root.clientWidth < 1000)
    const observer = new ResizeObserver(resize)
    observer.observe(root)
    resize()
    return () => observer.disconnect()
  }, [])
  useEffect(() => {
    if (!inScope(net, area)) {
      history.current = []
      set(makeTree(net, mode, ++seq.current))
    }
  }, [net, mode, area])
  useEffect(() => {
    if (map && pick.type === 'task' && v.pick !== pick && !catalog.loading) set({ ...v, pick })
  }, [map, pick, v, catalog.loading])
  function save(page: Page) {
    history.current.push({ ...v, panel })
    if (history.current.length > 50) history.current.shift()
    setMode(page.mode)
    set({ ...page, spot: undefined })
  }
  function back() {
    let last = history.current.pop()
    while (last && !inScope(net, last.area)) last = history.current.pop()
    if (last) {
      setMode(last.mode)
      set(last)
    } else set(makeTree(net, mode, ++seq.current))
    setPanel(last?.panel ?? 'auto')
  }
  useEffect(() => {
    function key(e: KeyboardEvent) {
      if (
        e.defaultPrevented ||
        document.querySelector('[role="dialog"]') ||
        (e.target as HTMLElement)?.closest('input,select,textarea')
      )
        return
      if (e.key === 'Escape' && showPanel && narrow) {
        e.preventDefault()
        setPanel('off')
      } else if (e.key === 'ArrowLeft' && e.altKey && history.current.length) {
        e.preventDefault()
        back()
      }
    }
    document.addEventListener('keydown', key)
    return () => document.removeEventListener('keydown', key)
  })
  function roots(next: Mode) {
    if (tree && mode === next) {
      locate((n) => n + 1)
      return
    }
    const root = history.current.find((page) => page.mode === next && page.area.type === 'tree')
    history.current = []
    setMode(next)
    set(root ?? makeTree(net, next, ++seq.current))
    setPanel('auto')
  }
  function world() {
    save({
      ...v,
      mode: 'tasks',
      area: { type: 'map', weak: false },
      pick: t ? { type: 'task', id: t.id } : { type: 'project' },
      serial: ++seq.current,
      memory: {},
    })
    setPanel('auto')
  }
  function jump(next: Picked) {
    if (map && next.type === 'task') {
      set({ ...v, pick: next })
      locate((n) => n + 1)
      setPanel('on')
    } else go(next)
  }
  function go(next: Picked) {
    setPanel('on')
    if (
      next.type === 'role' ||
      next.type === 'bucket' ||
      next.type === 'project' ||
      next.type === 'notes'
    ) {
      const group = next.type === 'role' ? 'roles' : next.type === 'bucket' ? 'tasks' : mode
      if (!tree || group !== mode) {
        save(makeTree(net, group, ++seq.current, next))
        return
      }
      const id = stableKey(next)
      const branches = next.type === 'project' || expanded.has(id) ? expanded : new Set([id])
      set({ ...v, pick: next, expanded: branches, spot: undefined })
      if (branches !== expanded || next.type !== 'project') locate((n) => n + 1)
      return
    }
    const target: Area =
      next.type === 'note'
        ? { type: 'note', id: next.id }
        : next.type === 'step' || (next.type === 'files' && next.step)
          ? { type: 'flow', id: next.id }
          : { type: 'task', id: next.id }
    if (area.type === target.type && area.id === target.id) {
      set({ ...v, pick: next })
      if (next.type === 'step' || next.type === 'task' || next.type === 'note')
        locate((n) => n + 1)
      return
    }
    save({ ...v, area: target, pick: next, memory: {}, serial: ++seq.current })
  }
  function activate(n: Item, flip = false) {
    if (map && n.pick.type === 'task') {
      set({ ...v, pick: n.pick })
      setPanel('on')
    } else if (flip) {
      const copy = new Set(expanded)
      if (copy.has(n.id)) {
        copy.delete(n.id)
        copy.delete(n.id + '/more')
      } else copy.add(n.id)
      set({
        ...v,
        pick: n.pick,
        expanded: copy,
        spot: n.id.endsWith('/more') ? n.id : undefined,
      })
      locate((n) => n + 1)
    } else if (n.id === selected && n.id === stableKey(pick) && n.expand !== false) {
      setPanel('on')
    } else go(n.pick)
  }
  function reveal(all: boolean) {
    const ids = all
      ? diagram.items
          .filter((n) => n.expand != null && !n.id.endsWith('/more'))
          .map((n) => n.id)
      : []
    set({ ...v, pick: { type: 'project' }, expanded: new Set(ids), spot: undefined })
    locate((n) => n + 1)
    setPanel('auto')
  }
  const switched =
    tree && diagram.items.some((n) => n.expand === false && !n.id.endsWith('/more'))
  return (
    <div
      ref={holder}
      className='graph-workspace'
      data-size={narrow ? 'narrow' : 'wide'}
      data-mode={mode}
      data-area={area.type}
      data-scope={round}
    >
      <div className='graph-toolbar'>
        <h1>节点视图</h1>
        <div className='graph-segments' role='group' aria-label='节点分类'>
          <button
            aria-label='按岗位'
            aria-pressed={mode === 'roles'}
            onClick={() => roots('roles')}
          >
            <BriefcaseBusiness />
            岗位
          </button>
          <button
            aria-label='按任务'
            aria-pressed={mode === 'tasks'}
            onClick={() => roots('tasks')}
          >
            <ListChecks />
            任务
          </button>
        </div>
        {mode === 'tasks' && !map && net.tasks.length > 0 && (
          <button
            className='graph-world'
            aria-label='任务全图'
            title='查看全部任务之间的关系'
            onClick={world}
          >
            <Workflow size={16} />
            <span>任务全图</span>
          </button>
        )}
        <div className='graph-space' />
        {!!net.rounds.length && (
          <Choice className='graph-round' label='节点版本' value={round} onChange={filter}>
            <option value=''>全部版本</option>
            {net.rounds.map((r) => (
              <option key={r.id} value={r.id}>
                {version(r)} · {r.title}
              </option>
            ))}
            {net.hasUnassigned && <option value='none'>未归入版本</option>}
          </Choice>
        )}
        <Finder net={net} go={jump} />
        {tree && diagram.items.some((d) => d.expand != null) && (
          <button
            className='graph-tool'
            aria-label={switched ? '展开所有分组' : '收起所有分组'}
            title={switched ? '展开所有分组' : '收起所有分组'}
            onClick={() => reveal(switched)}
          >
            {switched ? <ChevronsUpDown /> : <ChevronsDownUp />}
          </button>
        )}
        {!showPanel && (
          <button
            className='graph-tool'
            title='显示节点详情'
            aria-label='显示节点详情'
            onClick={() => setPanel('on')}
          >
            <PanelRightOpen />
          </button>
        )}
      </div>
      {previous && (
        <div className='graph-path'>
          <button
            onClick={back}
            title='返回上一步 (Alt + ←)'
            aria-label={'返回' + viewTitle(previous)}
          >
            <ArrowLeft size={16} />
            {viewTitle(previous)}
          </button>
          <span className='truncate'>
            {tree
              ? viewTitle(v)
              : map
                ? '任务全图 · ' +
                  net.tasks.length +
                  ' 项任务 · ' +
                  diagram.lines.length +
                  ' 条关系'
                : area.id + ' · ' + (t?.title || net.byNote.get(area.id)?.title || '')}
          </span>
          {map && (
            <div className='graph-legend'>
              {diagram.lines.some((l) => l.type === 'requires' || l.type === 'parent') && (
                <span className='graph-rel-strong'>前置与父子</span>
              )}
              {diagram.lines.some((l) => l.type === 'use') && (
                <span className='graph-rel-use'>产物引用</span>
              )}
            </div>
          )}
          {map && (
            <label className='graph-weak'>
              <input
                type='checkbox'
                checked={area.weak}
                onChange={() =>
                  set({
                    ...v,
                    pick,
                    area: { type: 'map', weak: !area.weak },
                    serial: ++seq.current,
                    memory: {},
                  })
                }
              />
              共用与提及
            </label>
          )}
          {map && pick.type === 'task' && <button onClick={() => go(pick)}>展开任务</button>}
          {t && current && (
            <div className='graph-segments' role='group' aria-label='任务节点'>
              <button
                aria-pressed={area.type === 'task'}
                onClick={() => go({ type: 'task', id: t.id })}
              >
                任务关系
              </button>
              <button
                aria-pressed={area.type === 'flow'}
                onClick={() => go({ type: 'step', id: t.id, step: current.id })}
              >
                工序流程
              </button>
            </div>
          )}
        </div>
      )}
      <div className='graph-split'>
        <Board
          key={v.serial}
          diagram={diagram}
          memory={v.memory}
          selected={selected}
          focus={focus}
          activate={activate}
          indexed={!!net.index}
        />
        {showPanel && (
          <Inspector
            key={stableKey(pick)}
            pick={pick}
            project={project}
            net={net}
            go={go}
            catalog={catalog}
            show={show}
            otherOpen={tree && expanded.has(stableKey(pick) + '/more')}
            close={() => setPanel('off')}
          />
        )}
      </div>
    </div>
  )
}
export default function NodeView({ model, project, catalog, show }: Props) {
  const [mode, setMode] = useState<Mode>('roles')
  const [requested, filter] = useState('')
  const round =
    requested === 'none' || model.snapshot.iterations?.some((r) => r.id === requested)
      ? requested
      : ''
  const net = useMemo(() => network(model, round, catalog.index), [model, round, catalog.index])
  return (
    <Workspace
      key={round}
      net={net}
      project={project}
      show={show}
      catalog={catalog}
      round={round}
      filter={filter}
      mode={mode}
      setMode={setMode}
    />
  )
}
