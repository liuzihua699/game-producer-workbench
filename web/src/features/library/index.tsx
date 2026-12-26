import { lazy, Suspense, useEffect, useRef, useState, type ReactNode } from 'react'
import {
  Box,
  ChevronDown,
  FileArchive,
  FileText,
  Film,
  ImageOff,
  Images,
  Layers,
  Music2,
  Play,
} from 'lucide-react'
import { cn } from '@/lib/utils'
import type { Task } from '@/model'
import { groups, metadata, url, type Asset, type Index } from './data'

const Viewer = lazy(() => import('./viewer').then((mod) => ({ default: mod.Viewer })))

export function Choice({
  label,
  value,
  onChange,
  children,
  className,
}: {
  label: string
  value: string
  onChange: (v: string) => void
  children: ReactNode
  className?: string
}) {
  return (
    <label className={cn('relative block min-w-0', className)}>
      <select
        aria-label={label}
        className='h-10 w-full cursor-pointer appearance-none truncate rounded-md border bg-background ps-3 pe-9 text-[15px] focus-visible:ring-2 focus-visible:ring-ring focus-visible:outline-none'
        value={value}
        onChange={(e) => onChange(e.target.value)}
      >
        {children}
      </select>
      <ChevronDown className='pointer-events-none absolute end-3 top-3 size-4 text-muted-foreground' />
    </label>
  )
}

function Thumb({ asset: a, compact }: { asset: Asset; compact: boolean }) {
  const [visible, show] = useState(false)
  const [failed, fail] = useState(false)
  const ref = useRef<HTMLDivElement>(null)
  const id = a.preview === 'image' ? a.id : a.poster
  useEffect(() => {
    const el = ref.current
    if (!el || !id) return
    const io = new IntersectionObserver(
      (entries) => {
        if (entries.some((entry) => entry.isIntersecting)) {
          show(true)
          io.disconnect()
        }
      },
      { rootMargin: '100px' }
    )
    io.observe(el)
    return () => io.disconnect()
  }, [id])
  const Icon = failed
    ? ImageOff
    : a.kind === '动作'
      ? Film
      : {
          image: Images,
          video: Film,
          audio: Music2,
          text: FileText,
          model: Box,
          source: Layers,
          package: FileArchive,
        }[a.preview]
  const type =
    a.preview === 'model' || a.preview === 'source'
      ? a.format
      : a.preview === 'video'
        ? '视频'
        : ''
  return (
    <div
      ref={ref}
      className={cn(
        'relative grid w-full place-items-center overflow-hidden rounded-lg border bg-muted/60',
        compact ? 'aspect-square rounded-md' : 'aspect-[4/3]'
      )}
    >
      {id && !failed ? (
        visible && (
          <img
            alt=''
            loading='lazy'
            decoding='async'
            className={cn(
              'absolute inset-0 h-full w-full',
              a.kind === '实机' || a.kind === '场景' || a.kind === '特效'
                ? 'object-cover'
                : 'object-contain'
            )}
            onError={() => fail(true)}
            src={url(id, true)}
          />
        )
      ) : (
        <div className='flex flex-col items-center gap-3 text-muted-foreground'>
          <Icon className={compact ? 'size-5' : 'size-8 stroke-[1.4]'} />
          {!compact && <span className='text-sm'>{failed ? '缩略图不可用' : a.format}</span>}
        </div>
      )}
      {!compact && type && id && (
        <span className='absolute end-2.5 bottom-2.5 flex items-center gap-1 rounded bg-black/65 px-2 py-1 text-xs font-medium text-white'>
          {a.preview === 'video' ? (
            <Play className='size-3' />
          ) : a.preview === 'model' ? (
            <Box className='size-3' />
          ) : null}
          {type}
        </span>
      )}
    </div>
  )
}

export function Cover({ asset }: { asset: Asset }) {
  return (
    <div className='w-10 shrink-0'>
      <Thumb key={asset.id} asset={asset} compact />
    </div>
  )
}

export function KindFilter({
  files,
  kind,
  onChange,
  medium = '',
  narrow = false,
}: {
  files: Asset[]
  kind: string
  onChange: (v: string, medium?: string) => void
  medium?: string
  narrow?: boolean
}) {
  const present = new Set(files.map((a) => a.kind))
  const subtypes =
    kind === '原画'
      ? new Set(
          files
            .filter((a) => a.kind === '原画' && a.medium && a.medium !== '其他图稿')
            .map((a) => a.medium)
        )
      : new Set<string>()
  if (medium) subtypes.add(medium)
  if (kind !== '全部') present.add(kind)
  if (present.size < 2 && kind === '全部') return null
  const choices = groups.filter((k) => present.has(k))
  const max = narrow ? 4 : 6
  const more = choices.slice(max)
  const hidden = more.includes(kind)
  return (
    <div
      data-kind-row
      role='group'
      aria-label='筛选产物类型'
      className='flex flex-wrap items-center gap-1.5'
    >
      {['全部', ...choices.slice(0, max)].map((k) => (
        <button
          type='button'
          key={k}
          data-kind={k}
          aria-pressed={kind === k}
          onClick={() => onChange(k)}
          className={cn(
            'rounded-md px-3 py-1.5 text-sm font-medium',
            kind === k
              ? 'bg-secondary text-secondary-foreground'
              : 'text-muted-foreground hover:bg-muted/70 hover:text-foreground'
          )}
        >
          {k}
        </button>
      ))}
      {!!more.length && (
        <Choice
          label='其他产物类型'
          value={hidden ? kind : ''}
          className={cn(
            'w-25 [&_select]:h-8 [&_select]:border-none [&_select]:text-sm [&_svg]:top-2',
            hidden ? '[&_select]:bg-secondary' : 'text-muted-foreground'
          )}
          onChange={onChange}
        >
          <option disabled value=''>
            更多
          </option>
          {more.map((k) => (
            <option key={k}>{k}</option>
          ))}
        </Choice>
      )}
      {(subtypes.size > 1 || medium) && (
        <Choice
          label='原画类别'
          value={medium}
          onChange={(v) => onChange('原画', v)}
          className='ms-auto w-32 [&_select]:h-8 [&_select]:text-sm [&_svg]:top-2'
        >
          <option value=''>全部原画</option>
          {[...subtypes].map((m) => (
            <option key={m}>{m}</option>
          ))}
        </Choice>
      )}
    </div>
  )
}

type FileListProps = {
  task?: Task
  index: Index
  files: Asset[]
  strip?: boolean
  limit?: number
}
export function FileList({ task, index, files, strip = false, limit = 15 }: FileListProps) {
  const [selected, choose] = useState('')
  const [shown, more] = useState(limit)
  const pos = selected ? files.findIndex((a) => a.id === selected) : -1
  if (!files.length) return null
  return (
    <>
      <div
        className={
          strip
            ? 'flex min-w-0 gap-3'
            : 'grid grid-cols-2 gap-x-3 gap-y-4 min-[530px]:grid-cols-3'
        }
        data-gallery={task?.id ?? 'loose'}
      >
        {files.slice(0, strip ? limit : shown).map((a, i) => (
          <button
            type='button'
            key={a.id}
            data-file={a.id}
            data-kind={a.kind}
            data-format={a.format}
            data-type={a.preview}
            title={[a.title, metadata(a), a.path].join('\n')}
            aria-label={'预览 ' + a.title}
            className={cn(
              'group min-w-0 rounded-lg text-start focus-visible:outline-ring',
              strip && 'flex-1 max-w-42',
              strip && i === 3 && '@max-4xl/content:hidden'
            )}
            onClick={() => choose(a.id)}
          >
            <div className='rounded-lg group-hover:ring-2 group-hover:ring-ring'>
              <Thumb asset={a} compact={false} />
            </div>
            <div className='mt-1.5 truncate text-sm leading-5'>
              {strip && a.label === '正式选稿' ? (
                <span className='font-medium text-emerald-700 dark:text-emerald-400'>
                  {[a.label, a.edition].filter(Boolean).join(' · ')}
                </span>
              ) : (
                a.title
              )}
            </div>
            {!strip && (
              <div
                className={cn(
                  'mt-0.5 truncate text-[13px]',
                  a.label === '正式选稿'
                    ? 'font-medium text-emerald-700 dark:text-emerald-400'
                    : 'text-muted-foreground'
                )}
              >
                {metadata(a)}
              </div>
            )}
          </button>
        ))}
      </div>
      {!strip && shown < files.length && (
        <button
          className='mt-4 w-full rounded-md border p-2 text-sm hover:bg-muted'
          onClick={() => more((n) => n + 30)}
        >
          显示更多文件 · 还有 {files.length - shown} 份
        </button>
      )}
      {pos >= 0 && (
        <Suspense
          fallback={
            <span role='status' className='text-sm text-muted-foreground'>
              正在打开预览…
            </span>
          }
        >
          <Viewer
            files={files}
            pos={pos}
            index={index}
            project={index.project}
            task={task}
            pick={(n) => choose(files[n].id)}
            close={() => choose('')}
          />
        </Suspense>
      )}
    </>
  )
}
