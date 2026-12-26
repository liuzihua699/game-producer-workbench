import { useMemo, useState } from 'react'
import { CircleUserRound, ListTodo, MessagesSquare } from 'lucide-react'
import { buildFeed, matchesUpdate } from '@/features/team/feed'
import { noteKinds } from '@/records'
import {
  CommandDialog,
  CommandEmpty,
  CommandGroup,
  CommandInput,
  CommandItem,
  CommandList,
} from '@/components/ui/command'
import { searchMatch, type Model, type Navigate, type Show } from '@/model'

export function Search({
  model,
  show,
  go,
  close,
}: {
  model: Model
  show: Show
  go: Navigate
  close: () => void
}) {
  const [q, setQ] = useState('')
  const feed = useMemo(() => buildFeed(model), [model])
  const updates = q.trim() ? feed.filter((item) => matchesUpdate(item, q)).slice(0, 6) : []
  const people = [...model.members, ...model.roles]
    .filter((m) => searchMatch(q, [m.name, ...(m.profile?.aliases ?? [])].join(' ')))
    .slice(0, q ? 10 : 3)
  const tasks = model.tasks.filter((t) => searchMatch(q, t.search)).slice(0, 30)
  return (
    <CommandDialog
      open
      onOpenChange={(open) => {
        if (!open) close()
      }}
      shouldFilter={false}
      title='搜索项目'
      className='sm:max-w-[600px]'
    >
      <CommandInput placeholder='搜索任务、成员、岗位或动态' value={q} onValueChange={setQ} />
      <CommandList className='max-h-[min(65vh,480px)]'>
        <CommandEmpty>没有找到相关内容</CommandEmpty>
        {!!people.length && (
          <CommandGroup heading='团队'>
            {people.map((m) => (
              <CommandItem
                key={m.key}
                value={m.key}
                onSelect={() => {
                  close()
                  go({ page: 'team', member: m.key, byRole: !m.agent })
                }}
              >
                <CircleUserRound />
                <span className='truncate'>{m.name}</span>
                <span className='ms-auto shrink-0 text-muted-foreground'>
                  {m.agent ? '成员' : '岗位'} · {m.rows.length} 项
                </span>
              </CommandItem>
            ))}
          </CommandGroup>
        )}
        {!!updates.length && (
          <CommandGroup heading='团队动态'>
            {updates.map(({ note }) => (
              <CommandItem
                key={note.id}
                value={'update:' + note.id}
                onSelect={() => go({ page: 'team', update: note.id })}
              >
                <MessagesSquare />
                <span className='truncate'>{note.title}</span>
                <span className='ms-auto shrink-0 text-muted-foreground'>
                  {noteKinds[note.kind]}
                </span>
              </CommandItem>
            ))}
          </CommandGroup>
        )}
        {!!tasks.length && (
          <CommandGroup heading='任务'>
            {tasks.map((t) => (
              <CommandItem
                key={t.id}
                value={t.id}
                onSelect={() => {
                  close()
                  show(t.id)
                }}
              >
                <ListTodo />
                <span className='truncate'>{t.title}</span>
                <span className='ms-auto shrink-0 text-muted-foreground'>{t.id}</span>
              </CommandItem>
            ))}
          </CommandGroup>
        )}
      </CommandList>
    </CommandDialog>
  )
}
