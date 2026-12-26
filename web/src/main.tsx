import {
  Component,
  lazy,
  Suspense,
  useCallback,
  useEffect,
  useMemo,
  useRef,
  useState,
  type ReactNode,
} from 'react'
import { createRoot } from 'react-dom/client'
import { AlertCircle, Moon, RefreshCw, Search as SearchIcon, Sun } from 'lucide-react'
import { SidebarInset, SidebarProvider, useSidebar } from '@/components/ui/sidebar'
import { Button } from '@/components/ui/button'
import { Header } from '@/components/layout/header'
import { Main } from '@/components/layout/main'
import { AppSidebar } from '@/components/layout/app-sidebar'
import { CurrentTime } from '@/components/progress'
import { Search } from '@/components/search'
import { Dashboard } from '@/features/dashboard'
import { TasksTable } from '@/features/tasks/components/tasks-table'
import { TaskSheet } from '@/features/tasks/task-sheet'
import { Team } from '@/features/team'
import { Activity } from '@/features/activity'
import { useCatalog } from '@/features/library/use-catalog'
import {
  derive,
  versionLabel,
  type Show,
  type TaskTab,
  type OutputFilter,
  type Packet,
  type Project,
  type Route,
  type Snapshot,
} from '@/model'
import '@/styles/index.css'

type Host = {
  postMessage: (message: { type: 'ready' | 'refresh' } | { type: 'select'; id: string }) => void
  addEventListener: (event: 'message', listener: (msg: MessageEvent<Packet>) => void) => void
  removeEventListener: Host['addEventListener']
}
const host = (window as Window & { chrome?: { webview?: Host } }).chrome?.webview
const home: Route = { page: 'home' }
const NodeView = lazy(() => import('@/features/graph'))

function Location({ project, snapshot }: { project?: Project; snapshot?: Snapshot }) {
  const { open, isMobile } = useSidebar()
  const state = snapshot?.roundState
  const tones: Record<string, string> = {
    进行中: 'active',
    执行中: 'active',
    已完成: 'done',
    已交付: 'done',
    待复核: 'review',
    待验收: 'review',
    已暂停: 'suspended',
    受阻: 'blocked',
  }
  return (
    <div className='me-auto flex min-w-0 items-center gap-3 truncate' title={snapshot?.round}>
      <span className='truncate text-[15px] font-medium'>
        {!open || isMobile ? project?.name : snapshot?.round || project?.name}
      </span>
      <span className='shrink-0 text-sm text-muted-foreground @max-md/content:hidden'>
        {versionLabel(snapshot?.version)}
        {state && snapshot?.version && ' · '}
        {state && (
          <span data-tone={tones[state] ?? 'muted'} className='status-ink font-medium'>
            {state}
          </span>
        )}
      </span>
    </div>
  )
}
function App() {
  const [packet, setPacket] = useState<Packet | undefined>(
    host ? undefined : { projects: [], error: '请从桌面的「团队进度」打开本应用。' }
  )
  const [pending, setPending] = useState(false)
  const [refreshed, setRefreshed] = useState(false)
  const [wide, setWide] = useState(() => window.innerWidth >= 1080)
  useEffect(() => {
    const mq = window.matchMedia('(min-width:1080px)')
    const responsive = () => setWide(mq.matches)
    mq.addEventListener('change', responsive)
    return () => mq.removeEventListener('change', responsive)
  }, [])
  const selected = useRef<string | undefined>(undefined)
  const [route, setRoute] = useState<Route>(home)
  const [visit, setVisit] = useState(0)
  const [task, setTask] = useState<{ id: string; tab?: TaskTab; filter?: OutputFilter }>()
  const show = useCallback<Show>((id, tab, filter) => setTask({ id, tab, filter }), [])
  const [search, setSearch] = useState(false)
  const [dark, setDark] = useState(() => localStorage.getItem('theme') === 'dark')
  const go = useCallback((to: Route) => {
    setRoute(to)
    setVisit((n) => n + 1)
    setTask(undefined)
    setSearch(false)
    window.scrollTo(0, 0)
  }, [])
  const refresh = useCallback(() => {
    if (!host) return
    setPending(true)
    host.postMessage({ type: 'refresh' })
  }, [])
  const select = useCallback(
    (id: string) => {
      selected.current = id
      go(home)
      setPacket((p) => ({ id, projects: p?.projects ?? [] }))
      setPending(false)
      host?.postMessage({ type: 'select', id })
    },
    [go]
  )
  useEffect(() => {
    if (!host) return
    const receive = ({ data: next }: MessageEvent<Packet>) => {
      if (!Array.isArray(next.projects)) return
      const id = next.data?.id ?? next.id
      if (selected.current && id && id !== selected.current) return
      if (id) selected.current = id
      setPacket(next)
      setPending(false)
      if (next.error) {
        setSearch(false)
        setTask(undefined)
      }
    }
    host.addEventListener('message', receive)
    host.postMessage({ type: 'ready' })
    return () => host.removeEventListener('message', receive)
  }, [])
  useEffect(() => {
    if (!pending) return
    setRefreshed(true)
    const timer = window.setTimeout(() => setRefreshed(false), 600)
    return () => window.clearTimeout(timer)
  }, [pending])
  useEffect(() => {
    if (pending || !refreshed) return
    const timer = window.setTimeout(() => setRefreshed(false), 380)
    return () => window.clearTimeout(timer)
  }, [pending, refreshed])
  useEffect(() => {
    document.documentElement.classList.toggle('dark', dark)
    localStorage.setItem('theme', dark ? 'dark' : 'light')
  }, [dark])
  const model = useMemo(() => (packet?.data ? derive(packet.data) : undefined), [packet?.data])
  const detail = task ? model?.tasks.find((t) => t.id === task.id) : undefined
  const graph = route.page === 'graph'
  const catalog = useCatalog(model, route.page === 'tasks' || graph ? 'all' : detail?.id)
  const projects = packet?.projects ?? []
  const active = projects.find((p) => p.id === (packet?.data?.id ?? packet?.id))
  useEffect(() => {
    if (task && model && !detail) setTask(undefined)
  }, [detail, task, model])
  useEffect(() => {
    const key = (e: KeyboardEvent) => {
      if (e.key === 'F5') {
        e.preventDefault()
        refresh()
      }
      if (
        e.ctrlKey &&
        e.key.toLowerCase() === 'k' &&
        !task &&
        model &&
        !document.querySelector('[data-preview]')
      ) {
        e.preventDefault()
        setSearch((open) => !open)
      }
    }
    document.addEventListener('keydown', key)
    return () => document.removeEventListener('keydown', key)
  }, [refresh, task, model])
  return (
    <CurrentTime>
      <SidebarProvider open={wide} onOpenChange={setWide}>
        <AppSidebar
          route={route}
          go={go}
          model={model}
          projects={projects}
          active={active}
          select={select}
        />
        <SidebarInset className='@container/content min-w-0'>
          <Header fixed>
            <Location project={active} snapshot={model?.snapshot} />
            <Button
              variant='outline'
              aria-label='搜索项目'
              disabled={!model}
              onClick={() => setSearch(true)}
              className='justify-start gap-2 text-muted-foreground @2xl/content:w-48'
            >
              <SearchIcon />
              <span className='@max-lg/content:hidden'>搜索</span>
              <kbd className='ms-auto rounded border px-1.5 py-0.5 font-sans text-xs @max-2xl/content:hidden'>
                Ctrl K
              </kbd>
            </Button>
            <div className='flex items-center gap-1'>
              <Button
                variant='ghost'
                size='icon'
                aria-label='刷新'
                title='刷新进度 (F5)'
                disabled={pending || !host}
                onClick={refresh}
              >
                <RefreshCw className={pending || refreshed ? 'animate-spin' : ''} />
              </Button>
              <Button
                variant='ghost'
                size='icon'
                aria-label='切换主题'
                title={dark ? '使用浅色' : '使用深色'}
                onClick={() => setDark(!dark)}
              >
                {dark ? <Sun /> : <Moon />}
              </Button>
            </div>
          </Header>
          <Main
            fluid={graph}
            className={
              graph
                ? 'flex h-[calc(100svh-4rem)] min-h-0 flex-col overflow-hidden p-0'
                : '@4xl/content:px-7 @6xl/content:px-8'
            }
            key={active?.id}
          >
            {model && !!model.snapshot.warnings.length && (
              <details className='mb-4 rounded-lg border p-3 text-sm text-amber-800 dark:text-amber-200'>
                <summary className='cursor-pointer'>
                  有 {model.snapshot.warnings.length} 项工序记录需要检查
                </summary>
                {model.snapshot.warnings.map((note) => (
                  <p className='mt-2' key={note}>
                    {note}
                  </p>
                ))}
              </details>
            )}
            {model ? (
              <div
                data-page={route.page}
                key={visit}
                className={graph ? 'flex min-h-0 flex-1 flex-col' : undefined}
              >
                {route.page === 'home' && <Dashboard model={model} go={go} show={show} />}
                {graph && (
                  <Suspense
                    fallback={
                      <div role='status' className='m-auto text-sm text-muted-foreground'>
                        正在打开节点视图
                      </div>
                    }
                  >
                    <NodeView
                      model={model}
                      catalog={catalog}
                      project={active?.name ?? ''}
                      show={show}
                    />
                  </Suspense>
                )}
                {route.page === 'tasks' && (
                  <TasksTable
                    key={route.filter}
                    model={model}
                    catalog={catalog}
                    filter={route.filter}
                    show={show}
                    go={go}
                  />
                )}
                {route.page === 'team' && (
                  <Team
                    key={(route.member ?? '') + '|' + (route.job ?? '') + String(route.byRole)}
                    route={route}
                    model={model}
                    show={show}
                  />
                )}
                {route.page === 'activity' && <Activity tasks={model.tasks} show={show} />}
              </div>
            ) : packet?.error ? (
              <div
                role='alert'
                className='flex min-h-64 flex-col items-center justify-center gap-4 text-sm'
              >
                <AlertCircle className='size-6 text-muted-foreground' />
                <p>{packet.error}</p>
                {host && (
                  <Button variant='outline' onClick={refresh}>
                    重新读取
                  </Button>
                )}
              </div>
            ) : (
              <div
                className='flex min-h-64 items-center justify-center gap-2 text-sm text-muted-foreground'
                role='status'
              >
                <RefreshCw className='size-4 animate-spin' />
                正在读取进度
              </div>
            )}
          </Main>
        </SidebarInset>
      </SidebarProvider>
      {search && model && (
        <Search model={model} show={show} go={go} close={() => setSearch(false)} />
      )}
      {detail && (
        <TaskSheet
          key={detail.id}
          task={detail}
          catalog={catalog}
          initialTab={task?.tab}
          filter={task?.filter}
          close={() => setTask(undefined)}
        />
      )}
    </CurrentTime>
  )
}

class Boundary extends Component<{ children: ReactNode }> {
  state = { failed: false }
  static getDerivedStateFromError() {
    return { failed: true }
  }
  render() {
    return this.state.failed ? (
      <div role='alert' className='grid min-h-svh content-center justify-items-center gap-5'>
        <p>页面显示异常，请重新加载。</p>
        <Button onClick={() => window.location.reload()}>重新加载</Button>
      </div>
    ) : (
      this.props.children
    )
  }
}
createRoot(document.getElementById('root')!).render(
  <Boundary>
    <App />
  </Boundary>
)
