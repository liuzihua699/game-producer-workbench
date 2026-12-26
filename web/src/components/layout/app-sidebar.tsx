import {
  Activity,
  CircleCheck,
  CirclePause,
  ClipboardCheck,
  LayoutDashboard,
  ListChecks,
  LockKeyhole,
  UsersRound,
  Workflow,
} from 'lucide-react'
import {
  Sidebar,
  SidebarContent,
  SidebarFooter,
  SidebarHeader,
  SidebarRail,
  SidebarGroup,
  SidebarGroupContent,
  SidebarGroupLabel,
  SidebarMenu,
  SidebarMenuButton,
  SidebarMenuItem,
  useSidebar,
} from '@/components/ui/sidebar'
import { TeamSwitcher } from './team-switcher'
import type { Model, Navigate, Route } from '@/model'
import type { ComponentProps } from 'react'

type Props = ComponentProps<typeof TeamSwitcher> & { route: Route; go: Navigate; model?: Model }
const short: Record<string, string> = {
  项目概览: '概览',
  团队角色: '团队',
  任务列表: '任务',
  节点视图: '节点',
  进度记录: '记录',
  待复核: '复核',
  受阻与暂停: '受阻',
  已完成: '完成',
}
export function AppSidebar({ route, go, model, ...props }: Props) {
  const { setOpenMobile } = useSidebar()
  const menu = (to: Route, title: string, Icon: typeof Activity, count?: number) => {
    const active =
      to.page === route.page &&
      (route.filter === to.filter ||
        (!to.filter && !['review', 'stuck', 'done'].includes(route.filter ?? '')))
    return (
      <SidebarMenuItem>
        <SidebarMenuButton
          isActive={active}
          tooltip={title}
          aria-label={title}
          aria-current={active ? 'page' : undefined}
          className='h-10 gap-3 px-3 text-base [&>svg]:size-[18px]'
          onClick={() => {
            setOpenMobile(false)
            go(to)
          }}
        >
          <Icon />
          <span className='nav-full'>{title}</span>
          <span className='nav-brief' aria-hidden>
            {short[title]}
          </span>
          {count != null && (
            <span
              data-tone={
                !count
                  ? 'muted'
                  : to.filter === 'stuck'
                    ? model?.stats.blocked
                      ? 'blocked'
                      : 'suspended'
                    : to.filter
              }
              className='status-count ms-auto text-sm tabular-nums group-data-[collapsible=icon]:hidden'
            >
              {count}
            </span>
          )}
        </SidebarMenuButton>
      </SidebarMenuItem>
    )
  }
  return (
    <Sidebar collapsible='icon' variant='sidebar'>
      <SidebarHeader className='pt-4'>
        <TeamSwitcher {...props} />
      </SidebarHeader>
      <SidebarContent>
        <SidebarGroup>
          <SidebarGroupLabel>工作区</SidebarGroupLabel>
          <SidebarGroupContent>
            <SidebarMenu className='gap-1.5'>
              {menu({ page: 'home' }, '项目概览', LayoutDashboard)}
              {menu({ page: 'team' }, '团队角色', UsersRound)}
              {menu({ page: 'tasks' }, '任务列表', ListChecks)}
              {menu({ page: 'graph' }, '节点视图', Workflow)}
              {menu({ page: 'activity' }, '进度记录', Activity)}
            </SidebarMenu>
          </SidebarGroupContent>
        </SidebarGroup>
        <SidebarGroup>
          <SidebarGroupLabel>快捷查看</SidebarGroupLabel>
          <SidebarGroupContent>
            <SidebarMenu className='gap-1.5'>
              {menu(
                { page: 'tasks', filter: 'review' },
                '待复核',
                ClipboardCheck,
                model?.stats.review
              )}
              {menu(
                { page: 'tasks', filter: 'stuck' },
                '受阻与暂停',
                CirclePause,
                model?.stats.stuck
              )}
              {menu(
                { page: 'tasks', filter: 'done' },
                '已完成',
                CircleCheck,
                model?.stats.done
              )}
            </SidebarMenu>
          </SidebarGroupContent>
        </SidebarGroup>
      </SidebarContent>
      <SidebarFooter>
        <div className='flex items-center gap-2 px-3 py-3 text-xs text-muted-foreground group-data-[collapsible=icon]:hidden'>
          <LockKeyhole className='size-3.5' />
          本机只读
        </div>
      </SidebarFooter>
      <SidebarRail />
    </Sidebar>
  )
}
