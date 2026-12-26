import { ChevronsUpDown, Check, Layers3 } from 'lucide-react'
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuLabel,
  DropdownMenuTrigger,
} from '@/components/ui/dropdown-menu'
import {
  SidebarMenu,
  SidebarMenuButton,
  SidebarMenuItem,
  useSidebar,
} from '@/components/ui/sidebar'
import type { Project } from '@/model'

type Props = { projects: Project[]; active?: Project; select: (id: string) => void }
export function TeamSwitcher({ projects, active, select }: Props) {
  const { isMobile, setOpenMobile } = useSidebar()
  return (
    <SidebarMenu>
      <SidebarMenuItem>
        <DropdownMenu>
          <DropdownMenuTrigger asChild>
            <SidebarMenuButton
              size='lg'
              aria-label='切换项目'
              title={active?.name ?? '切换项目'}
              className='data-[state=open]:bg-sidebar-accent data-[state=open]:text-sidebar-accent-foreground'
            >
              <div className='flex aspect-square size-9 items-center justify-center rounded-lg bg-sidebar-primary text-sidebar-primary-foreground'>
                <Layers3 className='size-5' />
              </div>
              <div className='grid flex-1 text-start text-sm leading-tight'>
                <span className='truncate text-[15px] font-semibold'>
                  {active?.name ?? '选择项目'}
                </span>
                <span className='mt-1 text-xs text-muted-foreground'>
                  {active?.key ?? '本机项目'}
                </span>
              </div>
              <ChevronsUpDown className='ms-auto' />
            </SidebarMenuButton>
          </DropdownMenuTrigger>
          <DropdownMenuContent
            align='start'
            side={isMobile ? 'bottom' : 'right'}
            sideOffset={4}
            className='w-(--radix-dropdown-menu-trigger-width) min-w-64 rounded-lg'
          >
            <DropdownMenuLabel className='text-xs text-muted-foreground'>
              本机项目
            </DropdownMenuLabel>
            {projects.map((project) => (
              <DropdownMenuItem
                key={project.id}
                onSelect={() => {
                  setOpenMobile(false)
                  if (project.id !== active?.id) select(project.id)
                }}
                className='gap-3 px-2 py-3'
              >
                <span className='text-xs text-muted-foreground'>{project.key}</span>
                <span className='truncate'>{project.name}</span>
                {active?.id === project.id && <Check className='ms-auto' />}
              </DropdownMenuItem>
            ))}
          </DropdownMenuContent>
        </DropdownMenu>
      </SidebarMenuItem>
    </SidebarMenu>
  )
}
