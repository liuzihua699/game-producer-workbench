import { versionLabel } from '../../model.ts'
import type { Iteration, Model, OutputFilter, Task } from '@/model'

export type Asset = {
  id: string
  path: string
  title: string
  kind: string
  medium: string
  label: string
  edition: string
  format: string
  preview: 'image' | 'source' | 'video' | 'audio' | 'model' | 'text' | 'package'
  tasks: string[]
  at: number
  bytes: number
  note: string
  poster: string
  rig: string
  textures: string[]
  historical: boolean
  hints?: { zUp: boolean; frontX: boolean; mask: boolean; faceAtlas: boolean }
  origins: Origin[]
}
export type Origin = {
  task: string
  source: 'submission' | 'stage' | 'media' | 'retired' | 'previous'
  step: string
  stage: string
  at: number
}
export type Summary = { items: Asset[]; warnings: string[]; support?: Asset[] }
type Reply = {
  kind: 'library' | 'location'
  id: string
  scope?: string
  library?: Summary
  error?: string
  token?: string
}
type Bridge = {
  postMessage: (request: {
    type: 'assets' | 'releaseAssets' | 'reveal'
    id: string
    scope?: string
    token?: string
  }) => void
  addEventListener: (event: 'message', listener: (msg: MessageEvent<Reply>) => void) => void
  removeEventListener: Bridge['addEventListener']
}
export const bridge =
  typeof window === 'undefined'
    ? undefined
    : (window as Window & { chrome?: { webview?: Bridge } }).chrome?.webview
export const url = (id: string, thumbnail = false) => (thumbnail ? '/thumb/' : '/asset/') + id
export const size = (bytes: number) =>
  bytes >= 1048576 ? (bytes / 1048576).toFixed(1) + ' MB' : Math.ceil(bytes / 1024) + ' KB'
export const version = (r: Iteration) =>
  [versionLabel(r.version), r.id].filter(Boolean).join(' · ')
export const groups = [
  '原画',
  '模型',
  '实机',
  '视频',
  '音频',
  '动作',
  '场景',
  '特效',
  '交付包',
  '检查图',
  '贴图',
  '文档',
  '其他图稿',
]
export const metadata = (a: Asset) =>
  Array.from(
    new Set(
      [
        a.medium || a.kind,
        a.preview !== 'image' ? a.format : '',
        a.edition,
        a.label !== '工序完成' ? a.label : '',
      ].filter(Boolean)
    )
  ).join(' · ')

// Distribute the first results across media. Keep each underlying project order stable.
function arrange(items: Asset[]) {
  const buckets = new Map<string, Asset[]>()
  const weight = (a: Asset) =>
    a.historical
      ? 500
      : !a.tasks.length
        ? 300
        : a.label === '正式选稿'
          ? -8
          : a.medium === '角色立绘'
            ? -7
            : a.medium === '主视觉'
              ? -6
              : a.label === '接入选图'
                ? -5
                : a.label === '内部核准'
                  ? -4
                  : a.label.includes('过程')
                    ? 60
                    : a.medium === '全身原画'
                      ? -2
                      : a.medium === '卡面'
                        ? -1
                        : 0
  const sorted = items.slice().sort((a, b) => weight(a) - weight(b))
  for (const a of sorted) {
    if (!buckets.has(a.kind)) buckets.set(a.kind, [])
    buckets.get(a.kind)!.push(a)
  }
  const priority = ['原画', '模型', '视频', '实机', '场景', '动作', '音频', '特效', '交付包']
  const picked = new Set<Asset>()
  for (let i = 0; i < 3; i++)
    for (const k of priority) {
      const a = buckets.get(k)?.[i]
      if (a && (!a.historical || !i) && (a.tasks.length > 0 || !i)) picked.add(a)
    }
  return [...picked, ...sorted.filter((a) => !picked.has(a))]
}

export const groupTitles = {
  submission: '送审附件',
  produced: '制作产物',
  process: '过程记录',
  reference: '共用与引用',
  history: '历史记录',
}
export type Section = keyof typeof groupTitles
export const sections = Object.keys(groupTitles) as Section[]
export type TaskFiles = Record<Section, Asset[]> & {
  outputs: Asset[]
  files: Asset[]
  steps: Map<string, Asset[]>
}

function category(a: Asset, task: string): Section {
  if (a.historical) return 'history'
  const own = a.origins.filter((o) => o.task === task)
  if (own.some((o) => o.source === 'submission')) return 'submission'
  if (!own.some((o) => o.source === 'media' || o.source === 'stage')) return 'history'
  if (own.some((o) => o.source === 'media')) return 'produced'
  // A picture submitted by another task is often reused as a style guide.
  // An additional stage reference does not make it a second delivery.
  if (
    a.origins.some(
      (o) => o.task !== task && (o.source === 'submission' || o.source === 'media')
    ) ||
    a.label === '仅供参考'
  )
    return 'reference'
  if (
    a.kind === '检查图' ||
    a.label.includes('过程') ||
    a.medium === '评审图' ||
    a.medium === '对照图'
  )
    return 'process'
  return 'produced'
}

function taskFiles(): TaskFiles {
  return {
    submission: [],
    produced: [],
    process: [],
    reference: [],
    history: [],
    outputs: [],
    files: [],
    steps: new Map(),
  }
}
export const emptyTask = taskFiles()

export function indexLibrary(items: Asset[], model: Model, support: Asset[] = []) {
  const byTask = new Map(model.tasks.map((t) => [t.id, t]))
  const rounds = model.snapshot.iterations ?? []
  const byId = new Map(items.map((a) => [a.id, a]))
  for (const a of support) byId.set(a.id, a)
  const linked = new Map<string, TaskFiles>()
  const loose: Asset[] = []
  for (const a of items) {
    if (!a.tasks.length) {
      loose.push(a)
      continue
    }
    for (const id of new Set(a.tasks)) {
      if (!byTask.has(id)) continue
      let data = linked.get(id)
      if (!data) linked.set(id, (data = taskFiles()))
      data[category(a, id)].push(a)
      const steps = new Set(a.origins.filter((o) => o.task === id && o.step).map((o) => o.step))
      for (const step of steps) {
        if (!data.steps.has(step)) data.steps.set(step, [])
        data.steps.get(step)!.push(a)
      }
    }
  }
  for (const data of linked.values()) {
    for (const key of sections) data[key] = arrange(data[key])
    data.files = sections.flatMap((key) => data[key])
    data.outputs = arrange([...data.submission, ...data.produced])
  }
  return { project: model.snapshot.id, byId, byTask, rounds, linked, loose }
}
export type Index = ReturnType<typeof indexLibrary>
export function sectionOf(file: Asset, id: string) {
  return groupTitles[category(file, id)]
}
// Tokens already present in the parent task should not filter out its own files.
export function fileQuery(task: Task, query: string) {
  const text = task.search.toLowerCase()
  return query
    .trim()
    .split(/\s+/)
    .filter((word) => !text.includes(word.toLowerCase()))
    .join(' ')
}
export function matchesType(a: Asset, kind: string, medium?: string) {
  return (kind === '全部' || a.kind === kind) && (!medium || a.medium === medium)
}
const terms = new WeakMap<Asset, string>()
export function filterFiles(files: Asset[], { kind, medium, query }: OutputFilter) {
  if (kind === '全部' && !medium && !query?.trim()) return files
  const tokens = query?.trim().toLowerCase().split(/\s+/)
  return files.filter((a) => {
    if (!matchesType(a, kind, medium)) return false
    if (!tokens?.length) return true
    let text = terms.get(a)
    if (!text) {
      text = [a.title, a.kind, a.label, a.medium, a.edition, a.format, a.path]
        .join(' ')
        .toLowerCase()
      terms.set(a, text)
    }
    return tokens.every((word) => text.includes(word))
  })
}
