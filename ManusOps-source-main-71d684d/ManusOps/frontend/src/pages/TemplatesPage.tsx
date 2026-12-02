import { useState, type FormEvent } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { HttpError, apiFetch } from '../api/client'
import { AppSelect } from '../components/AppSelect'
import { CategorySuggest } from '../components/CategorySuggest'
import { InfoPanel } from '../components/InfoPanel'
import { useToast } from '../components/Toast'
import { useAuth } from '../auth/AuthContext'
import { POD_KINDS, channelQuery, podKindLabel, useCatalog } from '../lib/catalog'
import type { EbayAccount, ListingTemplate, Product, Team } from '../types'
import {
  Badge,
  Banner,
  Button,
  Card,
  CardHeader,
  CardSection,
  DataTable,
  EmptyState,
  ErrorBanner,
  LinkButton,
  Page,
  PageHeader,
  SkeletonRows,
  type TableColumn,
} from '../ui'
import './TemplatesPage.css'

/* P5 (2026-09-06): Mẫu listing chuyển sang bộ nền Shopify — chỉ đổi cách hiển thị,
 * giữ nguyên biến mẫu, quyền và luồng tạo/sửa/bật-tắt. */

function aspectsToLines(aspects: ListingTemplate['aspects']): string {
  return aspects.map((aspect) => `${aspect.name}=${aspect.value}`).join('\n')
}

function linesToAspects(lines: string): { name: string; value: string }[] {
  return lines.split('\n').map((line) => {
    const [aspectName, ...rest] = line.split('=')
    return { name: aspectName.trim(), value: rest.join('=').trim() }
  }).filter((row) => row.name && row.value)
}

export function TemplatesPage() {
  const { channel, base } = useCatalog()
  const { user } = useAuth()
  const canOperate = user?.role !== 'Accountant'
  const toast = useToast()
  const queryClient = useQueryClient()
  const [editingId, setEditingId] = useState<string | null>(null)
  const isPod = channel === 'Pod'
  const [name, setName] = useState(isPod ? 'Áo thun 2D mặc định' : 'Phụ tùng ô tô mặc định')
  const [podKind, setPodKind] = useState('TShirt2D')
  const [titlePattern, setTitlePattern] = useState(isPod ? '{{title}} {{kind}}' : '{{title}}')
  const [descriptionPattern, setDescriptionPattern] = useState(isPod ? '{{description}}\n\nType: {{kind}}\nSKU: {{sku}}' : '{{description}}\n\nSKU: {{sku}}')
  const [defaultCategoryId, setDefaultCategoryId] = useState('')
  const [aspects, setAspects] = useState(isPod ? 'Brand=Unbranded\nType=T-Shirt' : 'Condition=New\nWarranty=1 Year')
  const [isActive, setIsActive] = useState(true)
  const teams = useQuery({ queryKey: ['teams'], queryFn: () => apiFetch<Team[]>('/api/teams') })
  // Gợi ý danh mục cần token của một cửa hàng đang hoạt động; lấy cửa hàng đầu tiên của team.
  const stores = useQuery({ queryKey: ['ebay-accounts'], queryFn: () => apiFetch<EbayAccount[]>('/api/ebay-accounts') })
  const suggestAccountId = stores.data?.find((store) => store.status === 'Active')?.id ?? stores.data?.[0]?.id
  const [teamId, setTeamId] = useState(user?.teamId ?? '')
  const templates = useQuery({
    queryKey: ['listing-templates', channel, 'all'],
    queryFn: () => apiFetch<ListingTemplate[]>(`/api/listing-templates${channelQuery(channel, 'includeInactive=true')}`),
  })
  // UI-14: cột "Sản phẩm dùng" - đếm product đang áp template (kiểm kê DoctorX)
  const products = useQuery({
    queryKey: ['products', channel],
    queryFn: () => apiFetch<Product[]>(`/api/products${channelQuery(channel)}`),
  })
  const usedByTemplate = new Map<string, number>()
  for (const product of products.data ?? []) {
    if (product.listingTemplateId) usedByTemplate.set(product.listingTemplateId, (usedByTemplate.get(product.listingTemplateId) ?? 0) + 1)
  }
  // UI-14: form thu gọn - mặc định ẩn, mở khi bấm Create template hoặc Edit.
  const [formOpen, setFormOpen] = useState(false)

  function resetForm() {
    setEditingId(null)
    setName(isPod ? 'Áo thun 2D mặc định' : 'Phụ tùng ô tô mặc định')
    setPodKind('TShirt2D')
    setTitlePattern(isPod ? '{{title}} {{kind}}' : '{{title}}')
    setDescriptionPattern(isPod ? '{{description}}\n\nType: {{kind}}\nSKU: {{sku}}' : '{{description}}\n\nSKU: {{sku}}')
    setDefaultCategoryId('')
    setAspects(isPod ? 'Brand=Unbranded\nType=T-Shirt' : 'Condition=New\nWarranty=1 Year')
    setIsActive(true)
  }

  function startEdit(template: ListingTemplate) {
    setFormOpen(true)
    setEditingId(template.id)
    setTeamId(template.teamId)
    setName(template.name)
    setPodKind(template.podKind)
    setTitlePattern(template.titlePattern)
    setDescriptionPattern(template.descriptionPattern)
    setDefaultCategoryId(template.defaultCategoryId ?? '')
    setAspects(aspectsToLines(template.aspects))
    setIsActive(template.isActive)
  }

  const save = useMutation({
    mutationFn: () => apiFetch<ListingTemplate>(editingId ? `/api/listing-templates/${editingId}` : '/api/listing-templates', {
      method: editingId ? 'PUT' : 'POST',
      body: JSON.stringify({
        teamId: teamId || user?.teamId,
        channel,
        // Dropship không có loại POD: server chỉ nhận None.
        podKind: isPod ? podKind : 'None',
        name,
        titlePattern,
        descriptionPattern,
        defaultCategoryId: defaultCategoryId || null,
        aspects: linesToAspects(aspects),
        isActive,
      }),
    }),
    onSuccess: async () => {
      toast.show(editingId ? 'Đã cập nhật mẫu listing.' : 'Đã lưu mẫu listing.')
      resetForm()
      setFormOpen(false)
      await queryClient.invalidateQueries({ queryKey: ['listing-templates'] })
    },
    onError: (error) => toast.show(error instanceof HttpError ? error.message : 'Không thể lưu mẫu.', 'error'),
  })

  const toggleActive = useMutation({
    mutationFn: (template: ListingTemplate) => apiFetch<ListingTemplate>(`/api/listing-templates/${template.id}`, {
      method: 'PUT',
      body: JSON.stringify({
        teamId: template.teamId,
        channel: template.channel,
        podKind: template.podKind,
        name: template.name,
        titlePattern: template.titlePattern,
        descriptionPattern: template.descriptionPattern,
        marketplaceId: template.marketplaceId,
        defaultCategoryId: template.defaultCategoryId,
        aspects: template.aspects,
        isActive: !template.isActive,
      }),
    }),
    onSuccess: async (row) => {
      toast.show(row.isActive ? 'Đã bật lại mẫu.' : 'Đã tắt mẫu; mẫu sẽ ẩn khỏi danh sách áp dụng cho sản phẩm.')
      await queryClient.invalidateQueries({ queryKey: ['listing-templates'] })
    },
    onError: (error) => toast.show(error instanceof HttpError ? error.message : 'Không thể đổi trạng thái mẫu.', 'error'),
  })

  const channelLabel = isPod ? 'POD' : 'Dropship'

  return (
    <Page className="templates-page">
      <PageHeader
        breadcrumbs={[{ label: 'Tổng quan', to: base }, { label: channelLabel }, { label: 'Mẫu listing' }]}
        title={`Mẫu listing ${channelLabel}`}
        info={<InfoPanel title="Hướng dẫn dùng mẫu" sections={isPod ? [
          { h: 'Mẫu listing là gì?', p: 'Bộ quy tắc dùng lại cho tiêu đề, mô tả và thuộc tính của sản phẩm POD (2D/3D/Poster). Áp dụng mẫu cho sản phẩm trước khi tạo bản nháp.' },
          { h: 'Biến trong mẫu', p: 'Hỗ trợ {{title}} {{kind}} {{sku}} {{description}} và thay bằng dữ liệu thật khi áp dụng. Tiêu đề eBay tối đa 80 ký tự.' },
          { h: 'Đúng loại sản phẩm', p: 'Mẫu áo thun 2D chỉ dùng cho sản phẩm 2D. Tắt mẫu sẽ ẩn mẫu khỏi danh sách áp dụng nhưng không thay đổi sản phẩm đã dùng mẫu.' },
        ] : [
          { h: 'Mẫu listing là gì?', p: 'Mỗi dạng hàng (phụ tùng ô tô, đồ gia dụng, dụng cụ…) một mẫu: danh mục eBay mặc định, thuộc tính chung và khung mô tả. Áp dụng mẫu cho sản phẩm crawl về trước khi tạo bản nháp để không phải điền danh mục từng cái.' },
          { h: 'Biến trong mẫu', p: 'Hỗ trợ {{title}} {{sku}} {{description}} và thay bằng dữ liệu thật khi áp dụng. Tiêu đề eBay tối đa 80 ký tự.' },
          { h: 'Thuộc tính crawl vẫn giữ', p: 'Thuộc tính đã có trên sản phẩm (Brand, MPN, UPC…) không bị ghi đè; mẫu chỉ thêm thuộc tính còn thiếu.' },
        ]} />}
        subtitle={`${isPod ? 'Áp dụng quy tắc dùng lại cho áo thun 2D, áo thun 3D hoặc Poster trước khi tạo bản nháp.' : 'Mỗi dạng hàng một mẫu với danh mục eBay mặc định và thuộc tính chung, áp dụng trước khi tạo bản nháp.'} Biến hỗ trợ: {{title}} ${isPod ? '{{kind}} ' : ''}{{sku}} {{description}}.`}
        secondaryActions={<LinkButton to={`${base}/products`}>Áp dụng cho sản phẩm</LinkButton>}
        primaryAction={canOperate ? (
          <Button variant="primary" icon={formOpen ? 'close' : 'plus'} onClick={() => { if (formOpen) { resetForm(); setFormOpen(false) } else { resetForm(); setFormOpen(true) } }}>
            {formOpen ? 'Đóng biểu mẫu' : 'Tạo mẫu mới'}
          </Button>
        ) : undefined}
      />

      {!canOperate ? <Banner tone="info">Kế toán chỉ có quyền xem mẫu listing.</Banner> : null}

      {canOperate && formOpen ? (
        <Card flush>
          <CardHeader icon="palette" iconTone="sage" description="Biến hỗ trợ: {{title}} {{sku}} {{description}}." title={editingId ? 'Sửa mẫu listing' : 'Tạo mẫu listing'} />
          <CardSection>
            <form onSubmit={(event: FormEvent) => {
              event.preventDefault()
              // AppSelect chỉ đánh dấu aria-required, không chặn submit — form tự báo (LOI-CAN-SUA-20260904.md, L1).
              if ((user?.role === 'SystemAdmin' || !user?.teamId) && !teamId) {
                toast.show('Hãy chọn nhóm trước khi lưu mẫu.', 'error')
                return
              }
              save.mutate()
            }}>
              {editingId ? (
                <Banner tone="info" action={<Button variant="plain" size="sm" onClick={resetForm}>Hủy và tạo mẫu mới</Button>}>
                  Đang sửa mẫu <strong>{name}</strong>.
                </Banner>
              ) : null}
              <div className="templates-form-grid">
                {(user?.role === 'SystemAdmin' || !user?.teamId) ? (
                  <label>Nhóm
                    <AppSelect value={teamId} onChange={(event) => setTeamId(event.target.value)} required disabled={Boolean(editingId)}>
                      <option value="">Chọn nhóm</option>
                      {teams.data?.map((team) => <option key={team.id} value={team.id}>{team.name}</option>)}
                    </AppSelect>
                  </label>
                ) : null}
                <label>Tên mẫu<input value={name} onChange={(event) => setName(event.target.value)} required /></label>
                {isPod ? (
                  <label>Loại POD
                    <AppSelect value={podKind} onChange={(event) => setPodKind(event.target.value)}>
                      {POD_KINDS.map((kind) => <option key={kind.id} value={kind.id}>{kind.label}</option>)}
                    </AppSelect>
                  </label>
                ) : null}
                <label>Danh mục eBay mặc định (danh mục lá)<input value={defaultCategoryId} onChange={(event) => setDefaultCategoryId(event.target.value)} placeholder={isPod ? '15724' : '33559'} /></label>
              </div>
              <CategorySuggest accountId={suggestAccountId} defaultQuery={name} onPick={setDefaultCategoryId} />
              <label>Mẫu tiêu đề<input value={titlePattern} onChange={(event) => setTitlePattern(event.target.value)} maxLength={200} /></label>
              <label>Mẫu mô tả<textarea value={descriptionPattern} onChange={(event) => setDescriptionPattern(event.target.value)} rows={5} /></label>
              <label>Thuộc tính mặc định (Tên=Giá trị)<textarea value={aspects} onChange={(event) => setAspects(event.target.value)} rows={3} /></label>
              <label className="check-row"><input type="checkbox" checked={isActive} onChange={(event) => setIsActive(event.target.checked)} /> Đang hoạt động (hiển thị khi áp dụng mẫu cho sản phẩm)</label>
              <Button type="submit" variant="primary" disabled={save.isPending}>
                {save.isPending ? 'Đang lưu…' : editingId ? 'Lưu thay đổi' : 'Tạo mẫu'}
              </Button>
            </form>
          </CardSection>
        </Card>
      ) : null}

      <Card flush>
        <CardHeader icon="listing" iconTone="dark" title="Danh sách mẫu" count={templates.isLoading || templates.isError ? undefined : templates.data?.length ?? 0} />
        {templates.isLoading ? <SkeletonRows rows={5} label="Đang tải mẫu…" /> : null}
        {templates.isError ? <ErrorBanner title="Không tải được mẫu listing" onRetry={() => void templates.refetch()} /> : null}
        {!templates.isLoading && !templates.isError && (templates.data?.length ?? 0) === 0 ? (
          <EmptyState
            icon="listing"
            title="Chưa có mẫu"
            description={isPod ? 'Hãy tạo mẫu cho áo thun 2D, 3D hoặc Poster.' : 'Hãy tạo mẫu cho từng dạng hàng: danh mục eBay mặc định và thuộc tính chung.'}
            action={canOperate && !formOpen ? <Button variant="primary" onClick={() => { resetForm(); setFormOpen(true) }}>Tạo mẫu mới</Button> : undefined}
          />
        ) : null}
        {(templates.data?.length ?? 0) > 0 ? (
          <DataTable
            columns={([
              { key: 'name', label: 'Tên mẫu', sort: (t) => t.name },
              ...(isPod ? [{ key: 'kind', label: 'Loại POD', sort: (t: ListingTemplate) => podKindLabel(t.podKind) }] : []),
              { key: 'pattern', label: 'Mẫu tiêu đề', sort: (t) => t.titlePattern },
              { key: 'category', label: 'Danh mục', sort: (t) => t.defaultCategoryId ?? null },
              { key: 'used', label: 'Sản phẩm đang dùng', align: 'right', sort: (t) => usedByTemplate.get(t.id) ?? 0 },
              { key: 'active', label: 'Trạng thái', sort: (t) => (t.isActive ? 'Hoạt động' : 'Đã tắt') },
              { key: 'actions', width: 118 },
            ] as TableColumn<ListingTemplate>[])}
            rows={templates.data ?? []}
            caption="Bảng mẫu listing"
            renderRow={(template) => (
              <tr key={template.id}>
                <td><strong>{template.name}</strong></td>
                {isPod ? <td><Badge>{podKindLabel(template.podKind)}</Badge></td> : null}
                <td className="id-cell templates-pattern-cell" title={template.titlePattern}>{template.titlePattern}</td>
                <td className="mono">{template.defaultCategoryId || <span className="dot-empty">·</span>}</td>
                <td className="align-r tnum">{(usedByTemplate.get(template.id) ?? 0) > 0 ? usedByTemplate.get(template.id) : <span className="dot-empty">·</span>}</td>
                <td><Badge tone={template.isActive ? 'success' : 'default'}>{template.isActive ? 'Hoạt động' : 'Đã tắt'}</Badge></td>
                <td className="table-actions">
                  {canOperate ? <Button variant="plain" size="sm" onClick={() => startEdit(template)}>Sửa</Button> : null}
                  {canOperate ? <Button variant="plain" size="sm" disabled={toggleActive.isPending} onClick={() => toggleActive.mutate(template)}>
                    {template.isActive ? 'Tắt' : 'Bật'}
                  </Button> : null}
                </td>
              </tr>
            )}
          />
        ) : null}
      </Card>
    </Page>
  )
}
