import { cn } from '@/lib/utils'
import { Separator } from '@/components/ui/separator'
import { SidebarTrigger } from '@/components/ui/sidebar'

type HeaderProps = React.HTMLAttributes<HTMLElement> & {
  fixed?: boolean
  ref?: React.Ref<HTMLElement>
}

export function Header({ className, fixed, children, ...props }: HeaderProps) {
  return (
    <header
      className={cn('z-30 h-16 border-b bg-background', fixed && 'sticky top-0', className)}
      {...props}
    >
      <div className='relative flex h-full items-center gap-3 px-4 @4xl/content:gap-4 @4xl/content:px-6'>
        <SidebarTrigger variant='outline' title='展开或折叠侧栏 (Ctrl+B)' />
        <Separator orientation='vertical' className='h-6' />
        {children}
      </div>
    </header>
  )
}
