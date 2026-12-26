import { memo, useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react'
import {
  Background,
  BaseEdge,
  Handle,
  MarkerType,
  Position,
  ReactFlow,
  ReactFlowProvider,
  useReactFlow,
  useStore,
  type Edge,
  type EdgeProps,
  type Node,
  type NodeProps,
  type OnNodesChange,
  type Viewport,
  type XYPosition,
} from '@xyflow/react'
import {
  BookOpen,
  BriefcaseBusiness,
  CheckCheck,
  ChevronRight,
  CircleHelp,
  Crosshair,
  Files,
  FolderTree,
  GitPullRequest,
  ListChecks,
  Maximize,
  Minus,
  Plus,
  RotateCcw,
} from 'lucide-react'
import { Cover } from '../library'
import { states, stageState } from '@/model'
import type { Diagram, Item, Line } from './layouts'
import '@xyflow/react/dist/style.css'
import './graph.css'

const glyph = {
  project: FolderTree,
  role: BriefcaseBusiness,
  note: BookOpen,
  notes: BookOpen,
  bucket: ListChecks,
  step: GitPullRequest,
  files: Files,
  task: CheckCheck,
}
export const statusName: Record<string, string> = {
  ...states,
  ...stageState,
}
type Select = (item: Item, flip?: boolean) => void
type Card = Node<{ item: Item; open: Select; chosen: boolean }, 'card'>
const Tile = memo(function Tile({ data: { item: d, open, chosen } }: NodeProps<Card>) {
  const Icon = glyph[d.icon]
  const more = d.id.endsWith('/more')
  const status = d.status ? statusName[d.status] : ''
  const name = [d.title, d.meta, d.badge, status].filter(Boolean).join(' · ')
  return (
    <div
      className='graph-tile'
      data-node={d.id}
      data-node-kind={d.icon}
      data-chosen={chosen}
      data-accent={!!d.accent}
      data-status={d.status}
      data-tone={d.status}
    >
      <Handle id='in' type='target' position={Position.Left} />
      <Handle id='out' type='source' position={Position.Right} />
      <Handle id='prev' type='target' position={Position.Top} />
      <Handle id='next' type='source' position={Position.Bottom} />
      <Handle id='end' type='target' position={Position.Right} />
      <Handle id='back' type='source' position={Position.Left} />
      <button
        type='button'
        className='graph-card'
        aria-label={name}
        aria-pressed={chosen}
        title={name + (d.info ? '\n' + d.info.slice(0, 150) : '')}
        onClick={() => open(d, more)}
      >
        {d.cover ? (
          <Cover asset={d.cover} />
        ) : d.icon !== 'task' && d.icon !== 'step' && !more ? (
          <span className='graph-symbol'>
            <Icon size={18} />
          </span>
        ) : null}
        <span className='graph-copy'>
          {d.badge && <span className='graph-link-type'>{d.badge}</span>}
          <strong>{d.title}</strong>
          <span className='graph-meta'>
            {status && d.icon !== 'bucket' && (
              <span className='graph-state'>
                <i />
                {status}
              </span>
            )}
            <span className='truncate'>{d.meta}</span>
          </span>
        </span>
        {d.action === 'flow' && (
          <ChevronRight size={16} className='shrink-0 text-muted-foreground' />
        )}
      </button>
      {d.expand != null && (
        <button
          type='button'
          className='nodrag nopan graph-fold'
          aria-label={(d.expand ? '收起' : '展开') + d.title}
          aria-expanded={d.expand}
          onClick={(e) => {
            e.stopPropagation()
            open(d, true)
          }}
        >
          {d.expand ? <Minus size={14} /> : <Plus size={14} />}
        </button>
      )}
    </div>
  )
})
const nodeTypes = { card: Tile }
function RouteLine({ sourceX, sourceY, targetX, targetY, markerEnd, style, data }: EdgeProps) {
  const via = (data?.via ?? []) as XYPosition[]
  const points = [{ x: sourceX, y: sourceY }, ...via, { x: targetX, y: targetY }]
  // Smooth corners on the paths routed between columns by Dagre.
  let path = 'M' + sourceX + ',' + sourceY
  for (let i = 1; i < points.length - 1; i++) {
    const p = points[i]
    function near(q: XYPosition) {
      const scale = Math.min(0.48, 22 / (Math.hypot(p.x - q.x, p.y - q.y) || 1))
      return p.x + (q.x - p.x) * scale + ',' + (p.y + (q.y - p.y) * scale)
    }
    path += ' L' + near(points[i - 1]) + ' Q' + p.x + ',' + p.y + ' ' + near(points[i + 1])
  }
  return (
    <BaseEdge
      path={path + ' L' + targetX + ',' + targetY}
      style={style}
      markerEnd={markerEnd}
      interactionWidth={0}
    />
  )
}
const edgeTypes = { routed: RouteLine }
const origin: XYPosition = { x: 0, y: 0 }
type Offsets = Map<string, XYPosition>
export type BoardMemory = { viewport?: Viewport; offsets?: Offsets; manipulated?: boolean }
type Props = {
  diagram: Diagram
  selected: string
  focus: number
  activate: Select
  memory: BoardMemory
  indexed: boolean
}
function edge(
  line: Line,
  selected: string,
  i: number,
  items: Map<string, Item>,
  offsets: Offsets
): Edge {
  const arrow = ['use', 'requires', 'order', 'parent', 'output'].includes(line.type)
  const faint = ['share', 'mention'].includes(line.type)
  const active = line.source === selected || line.target === selected
  const color =
    line.type === 'requires' || line.type === 'parent'
      ? 'var(--g-required)'
      : line.type === 'output' || line.type === 'use'
        ? 'var(--g-file)'
        : faint
          ? 'var(--g-faint)'
          : active || line.hot
            ? 'var(--g-line)'
            : 'var(--g-wire)'
  const flipped =
    line.via &&
    anchor(items.get(line.source)!, offsets).x > anchor(items.get(line.target)!, offsets).x
  const type =
    line.via && !offsets.has(line.source) && !offsets.has(line.target)
      ? 'routed'
      : line.type === 'branch' || line.type === 'mention' || line.vertical
        ? 'smoothstep'
        : 'default'
  return {
    id: 'edge' + i,
    source: line.source,
    target: line.target,
    sourceHandle: line.vertical ? 'next' : flipped ? 'back' : 'out',
    targetHandle: line.vertical ? 'prev' : flipped ? 'end' : 'in',
    type,
    data: { via: line.via },
    ...(type === 'smoothstep' ? { pathOptions: { borderRadius: 14, offset: 18 } } : {}),
    zIndex: active || line.hot ? 1 : 0,
    className: 'graph-wire graph-wire-' + line.type,
    style: {
      stroke: color,
      strokeWidth: active || line.hot ? 2.2 : 1.65,
      strokeDasharray: faint ? '5 5' : undefined,
      opacity: line.via && !active ? 0.45 : 1,
    },
    markerEnd: arrow
      ? { type: MarkerType.ArrowClosed, width: 15, height: 15, color }
      : undefined,
    label: line.label,
    labelStyle: { fontSize: 12, fill: 'var(--muted-foreground)' },
    labelBgStyle: { fill: 'var(--g-bg)' },
    labelBgPadding: [4, 1],
  }
}
function anchor(d: Item, offsets: Offsets) {
  const offset = offsets.get(d.id) ?? origin
  return { x: d.x + offset.x, y: d.y + offset.y }
}
function panelView(
  diagram: Diagram,
  selected: string,
  offsets: Offsets,
  width: number,
  height: number,
  scale?: number
): Viewport {
  const zoom =
    scale ??
    Math.min(
      1,
      Math.max(
        0.81,
        (width - 48) / Math.max(690, diagram.map ? Math.min(804, diagram.width) : diagram.width)
      )
    )
  const target =
    diagram.items.find((n) => n.id === selected) ??
    diagram.items.find((n) => n.id === diagram.start) ??
    diagram.items[0]
  const { x, y } = anchor(target, offsets)
  const size = diagram.items.reduce((h, n) => Math.max(h, anchor(n, offsets).y + n.h), 0)
  const left = (width - diagram.width * zoom) / 2
  const pad = Math.max(32, Math.min(104, (height - 56 - size * zoom) / 2))
  const mid = (x + target.w / 2) * zoom
  const center = (y + target.h / 2) * zoom
  const xOrigin =
    left >= 0 &&
    mid + left >= (target.w * zoom) / 2 &&
    mid + left <= width - (target.w * zoom) / 2
      ? left
      : diagram.map && !offsets.has(target.id)
        ? Math.min(24, Math.max(width - diagram.width * zoom - 24, width / 2 - mid))
        : width / 2 - mid
  const desired = height * (diagram.map ? 0.5 : 0.38) - center
  const yOrigin =
    center + pad > height * 0.56 || center < 0
      ? Math.max(Math.min(pad, height - 82 - size * zoom), desired)
      : pad
  return { zoom, x: xOrigin, y: yOrigin }
}
const clampZoom = (zoom: number) => Math.max(0.015, Math.min(1.85, zoom))
function Zoom({
  locate,
  reset,
  fit,
}: {
  locate: () => void
  reset: () => void
  fit: () => void
}) {
  const { zoomTo } = useReactFlow()
  const zoom = useStore((s) => Math.round(s.transform[2] * 100))
  const [tips, help] = useState(false)
  const ref = useRef<HTMLDivElement>(null)
  useEffect(() => {
    if (!tips) return
    function outside(e: Event) {
      if (!ref.current?.contains(e.target as Element)) help(false)
    }
    function key(e: KeyboardEvent) {
      if (e.key === 'Escape') help(false)
    }
    document.addEventListener('pointerdown', outside)
    document.addEventListener('keydown', key)
    return () => {
      document.removeEventListener('pointerdown', outside)
      document.removeEventListener('keydown', key)
    }
  }, [tips])
  return (
    <div className='graph-controls' ref={ref}>
      <button title='缩小' aria-label='缩小' onClick={() => zoomTo(clampZoom(zoom / 125))}>
        <Minus />
      </button>
      <button title='恢复 100%' aria-label='恢复原始比例' onClick={() => zoomTo(1)}>
        {zoom}%
      </button>
      <button title='放大' aria-label='放大' onClick={() => zoomTo(clampZoom(zoom / 80))}>
        <Plus />
      </button>
      <hr />
      <button title='查看全图' aria-label='查看全图' onClick={fit}>
        <Maximize />
      </button>
      <button title='定位所选节点' aria-label='定位所选节点' onClick={locate}>
        <Crosshair />
      </button>
      <button title='重置布局' aria-label='重置布局' onClick={reset}>
        <RotateCcw />
      </button>
      <hr />
      <button
        aria-label='操作和连线说明'
        title='操作和连线说明'
        aria-expanded={tips}
        onClick={() => help(!tips)}
      >
        <CircleHelp />
      </button>
      {tips && (
        <div className='graph-tips'>
          <b>操作和连线</b>
          <p>拖动画布或滚轮浏览，按住 Ctrl 滚轮缩放。可拖动节点临时调整布局。</p>
          <div>
            <i />
            岗位分工、任务归属
          </div>
          <div>
            <i className='is-flow' />
            工序顺序与交接
          </div>
          <div>
            <i className='is-file' />
            产物与引用方向
          </div>
          <div>
            <i className='is-required' />
            明确的前置或父子关系
          </div>
          <div>
            <i className='is-ref' />
            关联记录、共用或提及
          </div>
        </div>
      )}
    </div>
  )
}
function Inner({ diagram, selected, focus, activate, memory, indexed }: Props) {
  const ref = useRef<HTMLDivElement>(null)
  const api = useReactFlow<Card>()
  const [offsets, move] = useState<Offsets>(() => memory.offsets ?? new Map())
  const click = useRef(activate)
  useLayoutEffect(() => {
    click.current = activate
  })
  const open = useCallback<Select>((...args) => click.current(...args), [])
  const items = useMemo(() => new Map(diagram.items.map((n) => [n.id, n])), [diagram])
  const nodes = useMemo<Card[]>(
    () =>
      diagram.items.map((d) => ({
        id: d.id,
        type: 'card',
        position: anchor(d, offsets),
        width: d.w,
        height: d.h,
        data: { item: d, chosen: selected === d.id, open },
        zIndex: selected === d.id ? 2 : 0,
        handles: [
          {
            id: 'in',
            type: 'target',
            position: Position.Left,
            x: 0,
            y: d.h / 2,
            width: 0,
            height: 0,
          },
          {
            id: 'out',
            type: 'source',
            position: Position.Right,
            x: d.w,
            y: d.h / 2,
            width: 0,
            height: 0,
          },
          {
            id: 'prev',
            type: 'target',
            position: Position.Top,
            x: d.w / 2,
            y: 0,
            width: 0,
            height: 0,
          },
          {
            id: 'next',
            type: 'source',
            position: Position.Bottom,
            x: d.w / 2,
            y: d.h,
            width: 0,
            height: 0,
          },
          {
            id: 'end',
            type: 'target',
            position: Position.Right,
            x: d.w,
            y: d.h / 2,
            width: 0,
            height: 0,
          },
          {
            id: 'back',
            type: 'source',
            position: Position.Left,
            x: 0,
            y: d.h / 2,
            width: 0,
            height: 0,
          },
        ],
      })),
    [diagram, selected, offsets, open]
  )
  const edges = useMemo(
    () => diagram.lines.map((l, i) => edge(l, selected, i, items, offsets)),
    [diagram, selected, items, offsets]
  )
  const change = useCallback<OnNodesChange<Card>>(
    (changes) => {
      if (!changes.some((c) => c.type === 'position' && c.position)) return
      move((old) => {
        const next = new Map(old)
        for (const c of changes) {
          if (c.type !== 'position' || !c.position) continue
          const d = items.get(c.id)
          if (d) next.set(c.id, { x: c.position.x - d.x, y: c.position.y - d.y })
        }
        return next
      })
    },
    [items]
  )
  const latest = useRef({ diagram, selected, offsets })
  useLayoutEffect(() => {
    latest.current = { diagram, selected, offsets }
    memory.offsets = offsets
  }, [diagram, selected, offsets, memory])
  const center = useCallback(
    (scale?: number, clean = false) => {
      if (!ref.current) return
      const { diagram, selected, offsets } = latest.current
      const view = panelView(
        diagram,
        selected,
        clean ? new Map() : offsets,
        ref.current.clientWidth,
        ref.current.clientHeight,
        scale
      )
      memory.viewport = view
      void api.setViewport(view)
    },
    [api, memory]
  )
  const [ready, setReady] = useState(false)
  const start = useCallback(() => {
    if (memory.viewport) void api.setViewport(memory.viewport)
    else center()
    setReady(true)
  }, [memory, api, center])
  const prev = useRef({ focus, items, selected, indexed })
  useLayoutEffect(() => {
    const prior = prev.current
    prev.current = { focus, items, selected, indexed }
    if (!ready) return
    if (prior.focus !== focus || (!prior.indexed && indexed && !memory.manipulated)) {
      center()
      return
    }
    if (prior.items === items || prior.selected !== selected) return
    // Files and task status can change while the user inspects a node. Keep
    // that node at its current screen location even when the ranks change.
    const before = prior.items.get(selected),
      after = items.get(selected)
    if (!before || !after || (before.x === after.x && before.y === after.y)) return
    const v = api.getViewport()
    const corrected = {
      x: v.x + (before.x - after.x) * v.zoom,
      y: v.y + (before.y - after.y) * v.zoom,
      zoom: v.zoom,
    }
    memory.viewport = corrected
    void api.setViewport(corrected)
  }, [api, center, focus, ready, items, selected, indexed, memory])
  useEffect(() => {
    const box = ref.current
    if (!box || !ready) return
    let w = box.clientWidth,
      h = box.clientHeight
    let frame = 0
    const resize = new ResizeObserver(() => {
      if (box.clientWidth === w && box.clientHeight === h) return
      w = box.clientWidth
      h = box.clientHeight
      cancelAnimationFrame(frame)
      frame = requestAnimationFrame(() => center())
    })
    resize.observe(box)
    return () => {
      resize.disconnect()
      cancelAnimationFrame(frame)
    }
  }, [ready, center])
  function fit() {
    const box = ref.current
    if (!box) return
    const left = Math.min(...nodes.map((n) => n.position.x)),
      top = Math.min(...nodes.map((n) => n.position.y))
    const width = Math.max(...nodes.map((n) => n.position.x + n.width!)) - left
    const height = Math.max(...nodes.map((n) => n.position.y + n.height!)) - top
    const zoom = clampZoom(
      Math.min(1.15, (box.clientWidth - 52) / width, (box.clientHeight - 110) / height)
    )
    const view = {
      x: (box.clientWidth - width * zoom) / 2 - left * zoom,
      y: (box.clientHeight - 50 - height * zoom) / 2 - top * zoom,
      zoom,
    }
    memory.viewport = view
    void api.setViewport(view)
  }
  return (
    <div ref={ref} className='graph-board' data-ready={ready}>
      <ReactFlow<Card>
        nodes={nodes}
        edges={edges}
        nodeTypes={nodeTypes}
        edgeTypes={edgeTypes}
        onNodesChange={change}
        onInit={start}
        onMoveStart={(e) => {
          if (e) memory.manipulated = true
        }}
        onMoveEnd={(_, vp) => {
          memory.viewport = vp
        }}
        nodesConnectable={false}
        edgesFocusable={false}
        nodesFocusable={false}
        elementsSelectable={false}
        selectionKeyCode={null}
        deleteKeyCode={null}
        panOnScroll
        panOnScrollSpeed={0.95}
        panOnDrag
        zoomOnScroll={false}
        zoomActivationKeyCode='Control'
        zoomOnDoubleClick={false}
        minZoom={0.015}
        maxZoom={1.85}
        nodeDragThreshold={4}
        autoPanOnNodeDrag={false}
        onlyRenderVisibleElements
        attributionPosition='bottom-right'
      >
        <Background gap={22} size={1.1} color='var(--g-dot)' />
      </ReactFlow>
      <Zoom
        locate={() => center()}
        fit={fit}
        reset={() => {
          move(new Map())
          center(undefined, true)
        }}
      />
    </div>
  )
}
export function Board(props: Props) {
  return (
    <ReactFlowProvider>
      <Inner {...props} />
    </ReactFlowProvider>
  )
}
