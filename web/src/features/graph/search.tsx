import { useEffect, useMemo, useRef, useState } from 'react'
import { Search, X } from 'lucide-react'
import { searchMatch } from '@/model'
import type { Follow } from './details'
import { noteKinds, type Network, type Picked } from './network'
type Hit = { pick: Picked; title: string; meta: string; weight: number }
export function findNodes(net: Network, query: string) {
  if (!query.trim()) return []
  const q = query.trim().toLowerCase()
  const hits: Hit[] = []
  function add(pick: Picked, title: string, meta: string, extra = '', priority = 1) {
    if (!searchMatch(q, [title, meta, extra].join(' '))) return
    const exact = title.toLowerCase() === q || meta.toLowerCase() === q
    const main = searchMatch(q, [title, meta].join(' '))
    hits.push({ pick, title, meta, weight: exact ? 0 : main ? priority : priority + 5 })
  }
  for (const m of net.roles)
    add(
      { type: 'role', key: m.key },
      m.name,
      '岗位 · ' + m.open.length + ' 项在办',
      [
        ...(m.profile?.aliases ?? []),
        ...m.rows.flatMap((r) => r.contributors.map((a) => a.agent)),
      ].join(' ')
    )
  for (const t of net.tasks) {
    add(
      { type: 'task', id: t.id },
      t.title,
      t.id,
      [t.owner, t.reviewer, ...t.assigned.map((a) => a.agent)].join(' ')
    )
  }
  for (const n of net.notes)
    add({ type: 'note', id: n.id }, n.title, n.id, noteKinds[n.kind], 2)
  for (const t of net.tasks) {
    for (const s of t.stages)
      add(
        { type: 'step', id: t.id, step: s.id },
        s.title,
        t.id + ' · 工序',
        s.id + ' ' + s.role + ' ' + t.title,
        4
      )
    for (const a of net.index?.linked.get(t.id)?.files ?? []) {
      add(
        { type: 'files', id: t.id, file: a.id },
        a.title,
        t.id + ' · ' + a.kind,
        a.label + ' ' + a.edition + ' ' + a.path.split(/[\\/]/).pop(),
        3
      )
    }
  }
  return hits.sort((a, b) => a.weight - b.weight).slice(0, 60)
}
export function Finder({ net, go }: { net: Network; go: Follow }) {
  const [text, edit] = useState('')
  const [pos, choose] = useState(0)
  const [active, show] = useState(false)
  const input = useRef<HTMLInputElement>(null)
  const list = useRef<HTMLDivElement>(null)
  const hits = useMemo(() => findNodes(net, text), [net, text])
  const open = !!text.trim() && active
  useEffect(() => {
    if (open) list.current?.children[pos]?.scrollIntoView({ block: 'nearest' })
  }, [pos, open])
  function select(hit: Hit) {
    show(false)
    edit('')
    choose(0)
    input.current?.blur()
    go(hit.pick)
  }
  return (
    <div
      className='graph-finder'
      onBlur={(e) => {
        if (!e.currentTarget.contains(e.relatedTarget)) show(false)
      }}
    >
      <Search size={16} />
      <input
        ref={input}
        placeholder='搜索节点'
        aria-label='搜索节点'
        role='combobox'
        aria-expanded={open}
        aria-controls='graph-found'
        aria-activedescendant={open && hits[pos] ? 'hit-' + pos : undefined}
        value={text}
        onChange={(e) => {
          edit(e.target.value)
          show(true)
          choose(0)
        }}
        onFocus={() => show(true)}
        onKeyDown={(e) => {
          if (e.nativeEvent.isComposing) return
          if (e.key === 'Escape') {
            edit('')
            show(false)
            choose(0)
            input.current?.blur()
          } else if (e.key === 'Enter' && hits[pos]) {
            e.preventDefault()
            select(hits[pos])
          } else if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
            e.preventDefault()
            choose((n) =>
              Math.max(0, Math.min(hits.length - 1, n + (e.key === 'ArrowDown' ? 1 : -1)))
            )
          }
        }}
      />
      {text && (
        <button
          aria-label='清空节点搜索'
          onClick={() => {
            edit('')
            choose(0)
            input.current?.focus()
          }}
        >
          <X size={15} />
        </button>
      )}
      {open && (
        <div role='listbox' id='graph-found' ref={list}>
          {hits.map((hit, i) => (
            <button
              role='option'
              type='button'
              key={i}
              id={'hit-' + i}
              aria-selected={pos === i}
              onMouseDown={(e) => e.preventDefault()}
              onClick={() => select(hit)}
            >
              <span>{hit.title}</span>
              <small>{hit.meta}</small>
            </button>
          ))}
          {!hits.length && <p>当前范围内没有匹配的节点</p>}
        </div>
      )}
    </div>
  )
}
