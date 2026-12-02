import { lazy, Suspense, useRef, useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiFetch } from '../api/client'
import { useToast } from '../components/Toast'
import { blankDesign, designFromOverlay, exportTemplate, importTemplate, type MockupAsset, type MockupTemplate } from '../lib/mockup'
import { Badge, Button, Card, CardHeader, ConfirmDialog, EmptyState, ErrorBanner, SkeletonRows } from '../ui'
import { templatesQuery, uploadAsset } from '../lib/mockupRuntime'
import type { EditorTarget } from './MockupEditor'

const MockupEditor = lazy(() => import('./MockupEditor').then((m) => ({ default: m.MockupEditor })))


const download = (name: string, text: string) => {
  const url = URL.createObjectURL(new Blob([text], { type: 'application/json' }))
  const link = document.createElement('a')
  link.href = url
  link.download = `${name.replace(/[^\p{L}\p{N}-]+/gu, '-').toLowerCase() || 'template'}.mockup.json`
  link.click()
  setTimeout(() => URL.revokeObjectURL(url), 1000)
}

/**
 * Tab "Thư viện template" (dùng chung): template có sẵn + do team tạo; Tạo mới, Tải PNG từ Canva (thành template), Nhập / xuất .json,
 * Nhân bản, Sửa, Xóa, Đặt mặc định; thư viện ảnh (logo, badge).
 */
export function AiStudioLibrary() {
  const toast = useToast()
  const queryClient = useQueryClient()
  const templates = useQuery(templatesQuery)
  const assets = useQuery({ queryKey: ['mockup', 'assets'], queryFn: () => apiFetch<MockupAsset[]>('/api/mockup/assets') })
  const [editing, setEditing] = useState<EditorTarget | null>(null)
  const [deleting, setDeleting] = useState<MockupTemplate | null>(null)
  const importInput = useRef<HTMLInputElement>(null)
  const refresh = () => void queryClient.invalidateQueries({ queryKey: ['mockup'] })
  const fail = (err: unknown, fallback: string) => toast.show(err instanceof Error ? err.message : fallback, 'error')

  const duplicate = useMutation({
    mutationFn: (t: MockupTemplate) => apiFetch<MockupTemplate>(`/api/mockup/templates/${t.id}/duplicate`, { method: 'POST' }),
    onSuccess: (copy) => { refresh(); setEditing({ template: copy, name: copy.name, tags: copy.tags, design: copy.design }) },
    onError: (err) => fail(err, 'Không nhân bản được.'),
  })
  const remove = useMutation({
    mutationFn: (t: MockupTemplate) => apiFetch<void>(`/api/mockup/templates/${t.id}`, { method: 'DELETE' }),
    onSuccess: () => { refresh(); setDeleting(null); toast.show('Đã xóa template.') },
    onError: (err) => fail(err, 'Không xóa được.'),
  })
  const makeDefault = useMutation({
    mutationFn: (t: MockupTemplate) => apiFetch<MockupTemplate>(`/api/mockup/templates/${t.id}/default`, { method: 'POST' }),
    onSuccess: (t) => { refresh(); toast.show(`"${t.name}" là template mặc định.`) },
    onError: (err) => fail(err, 'Không đặt được mặc định.'),
  })
  const fromCanva = useMutation({
    mutationFn: uploadAsset,
    onSuccess: (asset) => {
      refresh()
      setEditing({ template: null, name: asset.name, tags: 'canva', design: designFromOverlay(asset.url) })
      toast.show('Đã tải PNG lên — kéo ô "Ảnh sản phẩm" vào chỗ trống của khung rồi bấm Lưu.')
    },
    onError: (err) => fail(err, 'Không tải được PNG.'),
  })
  const uploadAssetMutation = useMutation({
    mutationFn: uploadAsset,
    onSuccess: () => { refresh(); toast.show('Đã thêm ảnh vào thư viện.') },
    onError: (err) => fail(err, 'Không tải được ảnh.'),
  })
  const removeAsset = useMutation({
    mutationFn: (a: MockupAsset) => apiFetch<void>(`/api/mockup/assets/${a.id}`, { method: 'DELETE' }),
    onSuccess: () => refresh(),
    onError: (err) => fail(err, 'Không xóa được ảnh.'),
  })

  const onImport = async (file: File) => {
    try {
      const data = importTemplate(await file.text())
      setEditing({ template: null, name: data.name, tags: data.tags, design: data.design })
    } catch (err) {
      fail(err, 'Không đọc được tệp.')
    }
  }

  const list = templates.data ?? []
  return (
    <div className="ai-studio__library">
      <Card>
        <CardHeader icon="palette" iconTone="sage" title="Mẫu ảnh chính" count={templates.data?.length}
          description="Dùng chung cả hệ thống. Template có sẵn chỉ nhân bản rồi sửa bản sao."
          actions={(
            <div className="ai-studio__lib-actions">
              <Button size="sm" variant="primary" onClick={() => setEditing({ template: null, name: 'Template mới', tags: null, design: blankDesign() })}>Tạo template</Button>
              <label className={`ui-btn ui-btn--secondary ui-btn--sm${fromCanva.isPending ? ' is-loading' : ''}`}>
                {fromCanva.isPending ? 'Đang tải…' : 'Tải PNG từ Canva'}
                <input type="file" accept="image/png" className="sr-only" disabled={fromCanva.isPending} aria-label="Tải PNG từ Canva thành template"
                  onChange={(event) => { const file = event.target.files?.[0]; if (file) fromCanva.mutate(file); event.target.value = '' }} />
              </label>
              <Button size="sm" onClick={() => importInput.current?.click()}>Nhập .json</Button>
              <input ref={importInput} type="file" accept="application/json,.json" className="sr-only" aria-label="Nhập template .json"
                onChange={(event) => { const file = event.target.files?.[0]; if (file) void onImport(file); event.target.value = '' }} />
            </div>
          )} />
        <p className="ai-studio__hint">Canva: thiết kế khung 1600×1600, chừa chỗ trống cho sản phẩm, tải về PNG nền trong suốt rồi bấm "Tải PNG từ Canva".</p>
        {templates.isLoading ? <SkeletonRows rows={4} label="Đang tải template…" /> : null}
        {templates.isError ? <ErrorBanner message="Không tải được thư viện template." onRetry={() => void templates.refetch()} /> : null}
        {templates.data && list.length === 0 ? <EmptyState icon="palette" compact title="Chưa có template" description='Bấm "Tạo template" hoặc tải PNG từ Canva.' /> : null}
        {list.length > 0 ? (
          <ul className="ai-studio__templates" aria-label="Template">
            {list.map((t) => (
              <li key={t.id} className="ai-studio__template">
                <div className="ai-studio__template-thumb">
                  {t.thumbnailUrl ? <img src={t.thumbnailUrl} alt="" loading="lazy" /> : <span>{t.name}</span>}
                </div>
                <div className="ai-studio__template-meta">
                  <strong>{t.name}</strong>
                  <span className="ai-studio__chips">
                    {t.isDefault ? <Badge tone="success">Mặc định</Badge> : null}
                    {t.isBuiltIn ? <Badge tone="info">Có sẵn</Badge> : null}
                    {t.hasOverlay ? <Badge tone="attention">Có chữ trên ảnh</Badge> : null}
                  </span>
                  <span className="cell-sub">{t.tags ? `${t.tags} · ` : ''}dùng {t.usageCount} lần</span>
                </div>
                <div className="ai-studio__template-actions">
                  {t.canEdit ? <Button size="sm" onClick={() => setEditing({ template: t, name: t.name, tags: t.tags, design: t.design })}>Sửa</Button> : null}
                  <Button size="sm" loading={duplicate.isPending && duplicate.variables?.id === t.id} onClick={() => duplicate.mutate(t)}>{t.isBuiltIn ? 'Nhân bản để sửa' : 'Nhân bản'}</Button>
                  <Button size="sm" variant="plain" onClick={() => download(t.name, exportTemplate(t.name, t.tags, t.design))}>Xuất .json</Button>
                  {!t.isDefault ? <Button size="sm" variant="plain" onClick={() => makeDefault.mutate(t)}>Đặt mặc định</Button> : null}
                  {t.canEdit ? <Button size="sm" variant="plain" onClick={() => setDeleting(t)}>Xóa</Button> : null}
                </div>
              </li>
            ))}
          </ul>
        ) : null}
      </Card>
      <Card>
        <CardHeader icon="product" iconTone="dark" title="Thư viện ảnh" count={assets.data?.length} description="Logo, badge, khung PNG — kéo vào template bằng nút Ảnh / logo trong trình sửa."
          actions={(
            <label className="ui-btn ui-btn--secondary ui-btn--sm">
              {uploadAssetMutation.isPending ? 'Đang tải…' : 'Tải ảnh lên'}
              <input type="file" accept="image/png,image/jpeg,image/webp" className="sr-only" aria-label="Tải ảnh vào thư viện" disabled={uploadAssetMutation.isPending}
                onChange={(event) => { const file = event.target.files?.[0]; if (file) uploadAssetMutation.mutate(file); event.target.value = '' }} />
            </label>
          )} />
        {assets.isLoading ? <SkeletonRows rows={2} label="Đang tải thư viện ảnh…" /> : null}
        {assets.isError ? <ErrorBanner message="Không tải được thư viện ảnh." onRetry={() => void assets.refetch()} /> : null}
        {assets.data && assets.data.length === 0 ? <EmptyState icon="inbox" compact title="Chưa có ảnh" description="PNG / JPG / WebP, tối đa 8 MB." /> : null}
        {assets.data && assets.data.length > 0 ? (
          <ul className="ai-studio__assets">
            {assets.data.map((a) => (
              <li key={a.id}>
                <img src={a.url} alt={a.name} loading="lazy" />
                <span className="cell-sub">{a.name} · {a.width}×{a.height}</span>
                <Button size="sm" variant="plain" onClick={() => removeAsset.mutate(a)} aria-label={`Xóa ảnh ${a.name}`}>Xóa</Button>
              </li>
            ))}
          </ul>
        ) : null}
      </Card>
      {editing ? (
        <Suspense fallback={<div className="mockup-editor" role="dialog" aria-label="Đang mở trình sửa"><SkeletonRows rows={6} label="Đang mở trình sửa…" /></div>}>
          <MockupEditor target={editing} product={null} onClose={() => setEditing(null)} />
        </Suspense>
      ) : null}
      {deleting ? (
        <ConfirmDialog open title={`Xóa template "${deleting.name}"?`} description="Ảnh đã dựng bằng template này vẫn giữ nguyên."
          confirmLabel="Xóa" danger busy={remove.isPending} onCancel={() => setDeleting(null)} onConfirm={() => remove.mutate(deleting)} />
      ) : null}
    </div>
  )
}
