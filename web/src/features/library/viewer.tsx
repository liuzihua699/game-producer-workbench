import { lazy, Suspense, useEffect, useRef, useState } from 'react'
import {
  ChevronLeft,
  ChevronRight,
  FileArchive,
  FolderOpen,
  ImageOff,
  LoaderCircle,
  Maximize2,
  Minimize2,
  Music2,
  ZoomIn,
  ZoomOut,
} from 'lucide-react'
import { Dialog, DialogContent, DialogDescription, DialogTitle } from '@/components/ui/dialog'
import { Button } from '@/components/ui/button'
import { stamp, type Task } from '@/model'
import { bridge, metadata, size, url, version, sectionOf, type Asset, type Index } from './data'
import { cn } from '@/lib/utils'

const ModelView = lazy(() => import('./model-view'))
type Pane = { a: Asset; index: Index }
export function Loading() {
  return (
    <div
      role='status'
      className='absolute inset-0 flex items-center justify-center gap-2 text-sm text-muted-foreground'
    >
      <LoaderCircle className='size-4 animate-spin' />
      正在载入预览
    </div>
  )
}

function Picture({ id, title, fail }: { id: string; title: string; fail: () => void }) {
  const [zoom, setZoom] = useState(1)
  const [ready, loaded] = useState(false)
  const panel = useRef<HTMLDivElement>(null)
  const point = useRef({ x: 0, y: 0, left: 0, top: 0 })
  function scale(n: number) {
    const el = panel.current
    if (!el || !n) return
    const factor = n / zoom
    const x = (el.scrollLeft + el.clientWidth / 2) * factor - el.clientWidth / 2
    const y = (el.scrollTop + el.clientHeight / 2) * factor - el.clientHeight / 2
    setZoom(n)
    requestAnimationFrame(() => el.scrollTo(x, y))
  }
  return (
    <>
      <div
        className={cn(
          'absolute inset-0 overflow-auto overscroll-contain select-none',
          zoom > 1 ? 'cursor-grab active:cursor-grabbing' : 'cursor-zoom-in'
        )}
        ref={panel}
        onDoubleClick={() => scale(zoom === 1 ? 2 : 1)}
        onClick={() => {
          if (zoom === 1) scale(2)
        }}
        onPointerDown={(e) => {
          if (zoom === 1 || e.button !== 0) return
          const el = e.currentTarget
          el.setPointerCapture(e.pointerId)
          point.current = { x: e.clientX, y: e.clientY, left: el.scrollLeft, top: el.scrollTop }
        }}
        onPointerMove={(e) => {
          if (e.currentTarget.hasPointerCapture(e.pointerId))
            e.currentTarget.scrollTo(
              point.current.left - e.clientX + point.current.x,
              point.current.top - e.clientY + point.current.y
            )
        }}
      >
        <img
          src={url(id)}
          alt={title}
          data-original
          draggable={false}
          onLoad={() => loaded(true)}
          onError={fail}
          className='max-w-none object-contain'
          style={{ width: zoom * 100 + '%', height: zoom * 100 + '%' }}
        />
      </div>
      {ready ? (
        <div className='absolute end-4 bottom-4 flex items-center gap-1 rounded-lg border bg-background/95 px-1 py-0.5 shadow-sm'>
          <Button
            size='icon'
            variant='ghost'
            aria-label='缩小'
            disabled={zoom <= 1}
            onClick={() => scale(zoom - 0.5)}
          >
            <ZoomOut />
          </Button>
          <button
            className='px-1.5 text-sm tabular-nums'
            onClick={() => scale(1)}
            title='适应窗口'
          >
            {Math.round(zoom * 100)}%
          </button>
          <Button
            size='icon'
            variant='ghost'
            aria-label='放大'
            disabled={zoom >= 5}
            onClick={() => scale(zoom + 0.5)}
          >
            <ZoomIn />
          </Button>
        </div>
      ) : (
        <Loading />
      )}
    </>
  )
}

function TextView({ a, fail }: { a: Asset; fail: () => void }) {
  const [content, show] = useState<string>()
  useEffect(() => {
    const ctl = new AbortController()
    fetch(url(a.id), { signal: ctl.signal })
      .then(async (response) => {
        if (!response.ok) throw new Error()
        const text = await response.text()
        if (!ctl.signal.aborted) show(text)
      })
      .catch(() => {
        if (!ctl.signal.aborted) fail()
      })
    return () => ctl.abort()
  }, [a.id, fail])
  return content === undefined ? (
    <Loading />
  ) : (
    <div className='absolute inset-0 overflow-y-auto bg-card p-6'>
      <pre className='font-sans text-[15px] leading-7 whitespace-pre-wrap wrap-anywhere select-text'>
        {content}
      </pre>
      {a.bytes > 262144 && (
        <p className='mt-4 text-sm text-muted-foreground'>仅预览前 256 KB。</p>
      )}
    </div>
  )
}

function Media({ a, index }: Pane) {
  const [failed, fail] = useState(false)
  const [missing, badPoster] = useState(false)
  const error = useRef(() => fail(true)).current
  const poster = a.poster && !missing
  if (a.preview === 'source' || failed || a.preview === 'package')
    return (
      <div className='absolute inset-0 flex flex-col items-center justify-center gap-4 p-5 text-center text-sm text-muted-foreground'>
        {poster ? (
          <img
            className='min-h-0 flex-1 object-contain'
            alt='关联画面'
            src={url(a.poster)}
            onError={() => badPoster(true)}
          />
        ) : a.preview === 'package' ? (
          <FileArchive className='size-10' />
        ) : (
          <ImageOff className='size-8' />
        )}
        <p>
          {a.preview === 'package'
            ? '交付包可在文件夹中查看'
            : failed
              ? '文件无法预览，请刷新后重试'
              : a.format + ' 源文件'}
          {poster ? ' · 此处显示同一资产的关联画面' : ' · 可定位到本机文件'}
        </p>
      </div>
    )
  switch (a.preview) {
    case 'image':
      return <Picture id={a.id} title={a.title} fail={error} />
    case 'video':
      return (
        <video
          key={a.id}
          controls
          controlsList='nodownload noremoteplayback'
          disablePictureInPicture
          playsInline
          preload='metadata'
          className='absolute inset-0 h-full w-full bg-black object-contain'
          src={url(a.id)}
          poster={a.poster ? url(a.poster) : undefined}
          onError={error}
        />
      )
    case 'audio':
      return (
        <div className='flex w-full max-w-lg flex-col items-center gap-7 px-6'>
          <Music2 className='size-14 stroke-[1.3] text-muted-foreground' />
          <h3 className='text-lg font-semibold wrap-anywhere'>{a.title}</h3>
          <audio
            key={a.id}
            preload='metadata'
            className='w-full'
            controls
            controlsList='nodownload noremoteplayback'
            src={url(a.id)}
            onError={error}
          />
        </div>
      )
    case 'text':
      return <TextView a={a} fail={error} />
    case 'model':
      return (
        <Suspense fallback={<Loading />}>
          <ModelView asset={a} index={index} fail={error} />
        </Suspense>
      )
  }
}

type Props = {
  files: Asset[]
  pos: number
  index: Index
  project: string
  close: () => void
  pick: (at: number) => void
  task?: Task
}
export function Viewer({ files, pos, index, project, pick, close, task }: Props) {
  const a = files[pos]
  const [wide, expand] = useState(false)
  const [warning, problem] = useState('')
  const versions = task ? index.rounds.filter((r) => r.tasks.includes(task.id)) : []
  const others = a.tasks.filter((id) => id !== task?.id && index.byTask.has(id))
  const submissions = others.filter((id) =>
    a.origins.some((o) => o.task === id && o.source === 'submission')
  )
  const shared = others.filter((id) => !submissions.includes(id))
  const stages = [
    ...new Set(a.origins.filter((o) => o.task === task?.id && o.stage).map((o) => o.stage)),
  ]
  useEffect(() => {
    problem('')
    if (!bridge) return
    const handle: Parameters<typeof bridge.addEventListener>[1] = ({ data: d }) => {
      if (d.kind === 'location' && d.id === project && d.token === a.id) problem(d.error ?? '')
    }
    bridge.addEventListener('message', handle)
    return () => bridge?.removeEventListener('message', handle)
  }, [a.id, project])
  return (
    <Dialog
      open
      onOpenChange={(open) => {
        if (!open) close()
      }}
    >
      <DialogContent
        data-preview={a.preview}
        onKeyDown={(e) => {
          if ((e.target as HTMLElement).matches('audio,video,input,canvas,select')) return
          if (e.key === 'ArrowLeft' && pos > 0) {
            e.preventDefault()
            pick(pos - 1)
          }
          if (e.key === 'ArrowRight' && pos < files.length - 1) {
            e.preventDefault()
            pick(pos + 1)
          }
        }}
        className='flex h-[92svh] w-[95vw] flex-col gap-0 overflow-hidden p-0 sm:max-w-[1600px]'
      >
        <header className='flex h-14 shrink-0 items-center gap-2 border-b ps-5 pe-14'>
          <DialogTitle
            className='min-w-0 flex-1 truncate text-[17px] leading-7'
            title={a.title}
          >
            {a.title}
          </DialogTitle>
          <DialogDescription className='sr-only'>
            {metadata(a)}，使用左右方向键浏览
          </DialogDescription>
          <Button
            size='icon'
            variant='ghost'
            aria-label={wide ? '显示信息' : '放大预览区'}
            onClick={() => expand(!wide)}
          >
            {wide ? <Minimize2 /> : <Maximize2 />}
          </Button>
          <div className='mx-1 h-5 border-s' />
          <Button
            size='icon'
            variant='ghost'
            aria-label='上一个'
            disabled={!pos}
            onClick={() => pick(pos - 1)}
          >
            <ChevronLeft />
          </Button>
          <span className='text-sm tabular-nums text-muted-foreground'>
            {pos + 1} / {files.length}
          </span>
          <Button
            size='icon'
            variant='ghost'
            aria-label='下一个'
            disabled={pos === files.length - 1}
            onClick={() => pick(pos + 1)}
          >
            <ChevronRight />
          </Button>
        </header>
        <div className='flex min-h-0 flex-1'>
          <div className='relative flex min-w-0 flex-1 items-center justify-center overflow-hidden bg-muted/55'>
            <Media key={a.id} a={a} index={index} />
          </div>
          {!wide && (
            <aside
              className='w-60 shrink-0 space-y-6 overflow-y-auto overscroll-contain border-s p-5 text-sm lg:w-72 xl:w-80'
              key={a.id}
            >
              <section className='space-y-2'>
                <h3 className='text-base font-semibold'>{metadata(a)}</h3>
                <p className='text-muted-foreground'>
                  {[a.format, size(a.bytes), stamp(a.at, true)].join(' · ')}
                </p>
                {a.note && <p className='leading-6 wrap-anywhere'>{a.note}</p>}
                {a.historical && <p className='text-amber-700 dark:text-amber-300'>留档资料</p>}
              </section>
              {task ? (
                <section className='space-y-2' data-related={task.id}>
                  <h3 className='font-medium text-muted-foreground'>
                    {task.id} · {sectionOf(a, task.id)}
                  </h3>
                  <p className='leading-6 wrap-anywhere'>{task.title}</p>
                  {versions.map((r) => (
                    <p key={r.id} className='text-sm text-muted-foreground'>
                      {version(r)}
                    </p>
                  ))}
                  {!!stages.length && (
                    <p className='text-sm leading-6 wrap-anywhere text-muted-foreground'>
                      工序　{stages.join('、')}
                    </p>
                  )}
                  {submissions.map((id) => (
                    <p
                      key={id}
                      data-submitted-by={id}
                      className='text-sm leading-6 wrap-anywhere'
                    >
                      提交任务　{id} · {index.byTask.get(id)?.title}
                    </p>
                  ))}
                  {!!shared.length && (
                    <details className='text-sm leading-6 text-muted-foreground'>
                      <summary className='cursor-pointer'>
                        同一文件还关联 {shared.length} 项任务
                      </summary>
                      {shared.map((id) => (
                        <p key={id} className='mt-1 wrap-anywhere'>
                          {id} · {index.byTask.get(id)?.title}
                        </p>
                      ))}
                    </details>
                  )}
                </section>
              ) : (
                <p>工作文件 · 未关联任务</p>
              )}
              <section className='space-y-2'>
                <h3 className='font-medium text-muted-foreground'>本地文件</h3>
                <p className='text-[13px] leading-5 wrap-anywhere select-text'>{a.path}</p>
                <Button
                  variant='outline'
                  className='mt-1'
                  onClick={() =>
                    bridge?.postMessage({ type: 'reveal', id: project, token: a.id })
                  }
                >
                  <FolderOpen />
                  定位文件
                </Button>
                {warning && <p role='alert'>{warning}</p>}
              </section>
            </aside>
          )}
        </div>
      </DialogContent>
    </Dialog>
  )
}
