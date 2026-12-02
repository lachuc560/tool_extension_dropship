import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { HttpError, apiFetch } from '../../api/client'
import Core, {
  type AiSuggestions,
  type CsvCatalog,
  type CsvConfig,
  type CsvIssue,
  type CsvProduct,
  type CsvStatus,
  type CsvView,
} from './core'

type Workspace = {
  teamId: string
  config: Record<string, string>
  configVersion: number
  catalog: CsvCatalog | null
  catalogVersion: number
  siteErrors: SiteError[]
}

export type SiteError = { site: string; error: string; at: string | null }
export type StoredProduct = CsvProduct & { updatedBy: string | null }
export type Analysed = { p: StoredProduct; view: CsvView; issues: CsvIssue[]; status: CsvStatus }
export type SaveState = 'idle' | 'saving' | 'error'
export type ImportSummary = { added: number; updated: number; merged: number; fileErrors: { name: string; error: string }[] }

const SAVE_DELAY_MS = 700
const SAVE_BATCH = 200
const IMPORT_BATCH = 100

export function errorText(error: unknown, fallback: string): string {
  return error instanceof HttpError ? error.message : fallback
}

/** Dữ liệu CSV của team: giữ cả lô ở trình duyệt vì luật kiểm và xuất file chạy ở đây; sửa đến đâu tự lưu đến đó. */
export function useEbayCsv(teamId: string | null, ownerId: string | null) {
  const params = new URLSearchParams()
  if (teamId) params.set('teamId', teamId)
  if (ownerId) params.set('ownerUserId', ownerId)
  const query = '?' + params.toString()
  const body = useCallback((extra: object) => JSON.stringify({ teamId, ...extra }), [teamId])

  const workspace = useQuery({
    queryKey: ['ebay-csv', 'workspace', teamId, ownerId],
    queryFn: () => apiFetch<Workspace>(`/api/ebay-csv/workspace${query}`),
    refetchOnWindowFocus: false,
    staleTime: Infinity,
  })
  const stored = useQuery({
    queryKey: ['ebay-csv', 'products', teamId, ownerId],
    queryFn: () => apiFetch<{ version: number; updatedBy: string | null; product: CsvProduct }[]>(`/api/ebay-csv/products${query}`),
    refetchOnWindowFocus: false,
    staleTime: Infinity,
  })

  const [products, setProducts] = useState<StoredProduct[]>([])
  const [config, setConfig] = useState<Record<string, string>>({})
  const [configVersion, setConfigVersion] = useState(0)
  const [catalog, setCatalog] = useState<CsvCatalog | null>(null)
  const [siteErrors, setSiteErrors] = useState<SiteError[]>([])
  const [saveState, setSaveState] = useState<SaveState>('idle')
  const [conflicts, setConflicts] = useState(0)

  const versions = useRef(new Map<string, number>())
  const dirty = useRef(new Set<string>())
  const latest = useRef<StoredProduct[]>([])
  const timer = useRef<ReturnType<typeof setTimeout> | null>(null)
  const saving = useRef(false)

  useEffect(() => {
    if (!stored.data) return
    versions.current = new Map(stored.data.map((row) => [row.product.id, row.version]))
    dirty.current.clear()
    const next = stored.data.map((row) => ({ ...row.product, edits: row.product.edits ?? {}, updatedBy: row.updatedBy }))
    latest.current = next
    setProducts(next)
    setConflicts(0)
  }, [stored.data])

  useEffect(() => {
    if (!workspace.data) return
    setConfig(workspace.data.config)
    setConfigVersion(workspace.data.configVersion)
    setCatalog(workspace.data.catalog)
    setSiteErrors(workspace.data.siteErrors)
  }, [workspace.data])

  const cfg = useMemo<CsvConfig>(() => ({ ...Core.DEFAULT_CONFIG, ...config, catalog }), [config, catalog])

  // Mỗi lần gõ chỉ một sản phẩm đổi, nên kết quả kiểm được giữ theo từng sản phẩm.
  const results = useMemo(() => new WeakMap<StoredProduct, Analysed>(), [cfg]) // eslint-disable-line react-hooks/exhaustive-deps
  const analysed = useMemo<Analysed[]>(() => {
    return products.map((p) => {
      const known = results.get(p)
      if (known) return known
      const issues = Core.validate(p, cfg)
      const item = { p, view: Core.resolve(p, cfg), issues, status: Core.statusOf(p, issues) }
      results.set(p, item)
      return item
    })
  }, [products, cfg, results])

  const flush = useCallback(async () => {
    if (saving.current || dirty.current.size === 0) return
    saving.current = true
    setSaveState('saving')
    try {
      while (dirty.current.size > 0) {
        const ids = Array.from(dirty.current).slice(0, SAVE_BATCH)
        ids.forEach((id) => dirty.current.delete(id))
        const byId = new Map(latest.current.map((p) => [p.id, p]))
        const items = ids.flatMap((id) => {
          const p = byId.get(id)
          return p ? [{ id, version: versions.current.get(id) ?? 0, edits: p.edits, excluded: p.excluded, excludeReason: p.excludeReason }] : []
        })
        try {
          const result = await apiFetch<{ saved: { id: string; version: number }[]; conflicts: string[] }>('/api/ebay-csv/products/edits' + query, {
            method: 'POST',
            body: body({ items }),
          })
          result.saved.forEach((row) => versions.current.set(row.id, row.version))
          if (result.conflicts.length) setConflicts((count) => count + result.conflicts.length)
        } catch (error) {
          ids.forEach((id) => dirty.current.add(id))
          throw error
        }
      }
      setSaveState('idle')
    } catch {
      setSaveState('error')
    } finally {
      saving.current = false
    }
  }, [body, query])

  const schedule = useCallback(() => {
    if (timer.current) clearTimeout(timer.current)
    timer.current = setTimeout(() => void flush(), SAVE_DELAY_MS)
  }, [flush])

  useEffect(() => {
    const warn = (event: BeforeUnloadEvent) => {
      if (dirty.current.size > 0 || saving.current) event.preventDefault()
    }
    window.addEventListener('beforeunload', warn)
    return () => {
      window.removeEventListener('beforeunload', warn)
      if (timer.current) clearTimeout(timer.current)
      void flush()
    }
  }, [flush])

  /** Áp một thay đổi cho nhiều sản phẩm; fn trả null nghĩa là sản phẩm đó không đổi. */
  const updateMany = useCallback((ids: Iterable<string>, fn: (p: StoredProduct) => StoredProduct | null) => {
    const wanted = new Set(ids)
    const next = latest.current.map((p) => {
      if (!wanted.has(p.id)) return p
      const changed = fn(p)
      if (!changed) return p
      dirty.current.add(p.id)
      return changed
    })
    latest.current = next
    setProducts(next)
    schedule()
  }, [schedule])

  const updateProduct = useCallback((id: string, fn: (p: StoredProduct) => StoredProduct | null) => updateMany([id], fn), [updateMany])

  const reload = useCallback(() => Promise.all([stored.refetch(), workspace.refetch()]), [stored, workspace])

  const importFiles = useCallback(async (files: File[]): Promise<ImportSummary> => {
    const summary: ImportSummary = { added: 0, updated: 0, merged: 0, fileErrors: [] }
    const incoming: CsvProduct[] = []
    const errors: SiteError[] = []
    for (const file of files) {
      const parsed = Core.parseImport(await file.text(), file.name)
      if (parsed.error) {
        summary.fileErrors.push({ name: file.name, error: parsed.error })
        continue
      }
      incoming.push(...parsed.products)
      errors.push(...parsed.siteErrors)
      summary.merged += parsed.mergedDuplicates
    }
    await flush()
    const batches = Math.max(1, Math.ceil(incoming.length / IMPORT_BATCH))
    if (incoming.length || errors.length) {
      for (let i = 0; i < batches; i++) {
        const result = await apiFetch<{ added: number; updated: number }>('/api/ebay-csv/products/import' + query, {
          method: 'POST',
          body: body({ products: incoming.slice(i * IMPORT_BATCH, (i + 1) * IMPORT_BATCH), siteErrors: i === 0 ? errors : [] }),
        })
        summary.added += result.added
        summary.updated += result.updated
      }
      await reload()
    }
    return summary
  }, [body, query, flush, reload])

  const clearProducts = useCallback(async () => {
    await apiFetch(`/api/ebay-csv/products${query}`, { method: 'DELETE' })
    await reload()
  }, [query, reload])

  const saveConfig = useCallback(async (values: Record<string, string>) => {
    const { version } = await apiFetch<{ version: number }>('/api/ebay-csv/config' + query, {
      method: 'PUT',
      body: body({ version: configVersion, config: values }),
    })
    setConfig(values)
    setConfigVersion(version)
  }, [body, query, configVersion])

  const saveCatalog = useCallback(async (next: CsvCatalog | null) => {
    await apiFetch('/api/ebay-csv/catalog' + query, { method: 'PUT', body: body({ catalog: next }) })
    setCatalog(next)
  }, [body, query])

  const requestAi = useCallback(async (id: string) => {
    const { suggestions } = await apiFetch<{ suggestions: AiSuggestions }>(`/api/ebay-csv/products/${id}/ai${query}`, { method: 'POST' })
    updateProduct(id, (p) => ({ ...p, edits: { ...p.edits, ai: suggestions } }))
  }, [query, updateProduct])

  return {
    loading: workspace.isLoading || stored.isLoading,
    loadError: workspace.error ?? stored.error,
    products,
    analysed,
    cfg,
    config,
    catalog,
    siteErrors,
    saveState,
    conflicts,
    retrySave: flush,
    reload,
    updateProduct,
    updateMany,
    importFiles,
    clearProducts,
    saveConfig,
    saveCatalog,
    requestAi,
  }
}

export type EbayCsvApi = ReturnType<typeof useEbayCsv>
