import { useEffect, useMemo, useState } from 'react'
import type { Model } from '@/model'
import { bridge, indexLibrary, type Summary, type Index } from './data'

type Result = { id: string; scope: string; library?: Summary; error?: string }
export type Catalog = { index?: Index; loading: boolean; warnings: string[]; error?: string }

export function useCatalog(model?: Model, scope?: string): Catalog {
  const id = model?.snapshot.id
  const [response, set] = useState<Result>()
  useEffect(() => {
    if (!id || !scope || !bridge) return
    const accept: Parameters<typeof bridge.addEventListener>[1] = ({ data }) => {
      if (data.kind === 'library' && data.id === id && data.scope === scope)
        set({ id, scope, library: data.library, error: data.error })
    }
    bridge.addEventListener('message', accept)
    return () => {
      bridge?.removeEventListener('message', accept)
      bridge?.postMessage({ type: 'releaseAssets', id })
      set(undefined)
    }
  }, [id, scope])
  useEffect(() => {
    if (!id || !scope || !bridge) return
    const delay = window.setTimeout(
      () => bridge?.postMessage({ type: 'assets', id, scope }),
      65
    )
    return () => window.clearTimeout(delay)
  }, [id, scope, model])
  const active = response?.id === id && response?.scope === scope ? response : undefined
  return useMemo(() => {
    const index =
      active?.library && model
        ? indexLibrary(active.library.items, model, active.library.support)
        : undefined
    return {
      index,
      loading: !!(scope && id && bridge && !active),
      error: active?.error,
      warnings: active?.library?.warnings ?? [],
    }
  }, [id, active, scope, model])
}
