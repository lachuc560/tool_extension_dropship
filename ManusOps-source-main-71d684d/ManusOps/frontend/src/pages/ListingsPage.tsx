import { useEffect, useMemo, useRef, useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Link, useSearchParams } from 'react-router-dom'
import { HttpError, apiFetch } from '../api/client'
import { AppSelect } from '../components/AppSelect'
import { CategorySuggest } from '../components/CategorySuggest'
import { InfoPanel } from '../components/InfoPanel'
import { useToast } from '../components/Toast'
import { useAuth } from '../auth/AuthContext'
import { money, timeAgo } from '../lib/format'
import { LISTING_STATUSES, channelQuery, listingStatusClass, listingStatusLabel, useCatalog } from '../lib/catalog'
import { useParamListState, useParamSearch, useParamState } from '../lib/useListParams'
import { useAppConfig } from '../lib/appConfig'
import {
  Badge,
  Banner,
  BulkBar,
  Button,
  Card,
  CardHeader,
  CardSection,
  ConfirmDialog,
  DataTable,
  EmptyState,
  ErrorBanner,
  FilterChip,
  Filters,
  KpiStrip,
  LinkButton,
  Money,
  Page,
  PageHeader,
  SkeletonRows,
  SkeletonValue,
  Tabs,
  badgeToneFromLegacy,
  type KpiItem,
  type TabItem,
  type TableColumn,
} from '../ui'
import type { BulkDeleteListingsResponse, BulkPublishResponse, EbayAccount, EbayListingSetup, EbayNamedOption, Listing, ListingCheckItem, ListingCheckResponse, Product } from '../types'
import './ListingsPage.css'

/* P5 (2026-09-06): Listing chuyển sang bộ nền Shopify (HANDOFF-UI-SHOPIFY-20260905.md mục 2-4).
 * Giữ nguyên dữ liệu, quyền, kiểm tra và đăng hàng loạt; chỉ đổi cách hiển thị: Page/PageHeader,
 * tab trạng thái trong thẻ bảng, hàng lọc chuẩn, badge xám nhạt, thanh hàng loạt nổi ở đáy. */

type StatusTab = '' | (typeof LISTING_STATUSES)[number]

function firstEnabled(options: EbayNamedOption[] | undefined): string {
  return options?.find((option) => option.enabled)?.id ?? options?.[0]?.id ?? ''
}

function optionLabel(option: EbayNamedOption): string {
  return option.detail ? `${option.name} · ${option.detail}` : option.name
}

/** Chỉ bản nháp và listing lỗi mới đăng được — Đã đăng/Đang đăng/Kết thúc không chọn để đăng. */
function canPublish(listing: Listing): boolean {
  return listing.status === 'Draft' || listing.status === 'Failed'
}

/** Chỉ xóa bản nháp hoặc listing lỗi chưa lên eBay (không có eBay ID). */
function canDelete(listing: Listing): boolean {
  return (listing.status === 'Draft' || listing.status === 'Failed') && !listing.ebayListingId
}

const FIELD_LABELS: Record<string, string> = {
  environment: 'Môi trường',
  ebayAccountId: 'Cửa hàng',
  sku: 'SKU',
  title: 'Tiêu đề',
  quantity: 'Số lượng',
  price: 'Giá',
  currency: 'Tiền tệ',
  description: 'Mô tả',
  images: 'Ảnh',
  categoryId: 'Danh mục',
  itemLocation: 'Vị trí hàng',
  merchantLocationKey: 'Vị trí tồn kho',
  fulfillmentPolicyId: 'Chính sách giao hàng',
  paymentPolicyId: 'Chính sách thanh toán',
  returnPolicyId: 'Chính sách đổi trả',
  aspects: 'Thuộc tính',
  status: 'Trạng thái',
}

function describeErrors(errors: Record<string, string[]>): string {
  return Object.entries(errors).map(([field, messages]) => `${FIELD_LABELS[field] ?? field}: ${messages.join(' ')}`).join(' · ')
}

export function ListingsPage() {
  const { user } = useAuth()
  const canOperate = user?.role !== 'Accountant'
  const canViewFinance = user?.role !== 'Employee'
  const { channel, base, label } = useCatalog()
  const toast = useToast()
  const queryClient = useQueryClient()
  const [params] = useSearchParams()
  const listings = useQuery({ queryKey: ['listings', channel], queryFn: () => apiFetch<Listing[]>(`/api/listings${channelQuery(channel)}`) })
  const products = useQuery({ queryKey: ['products', channel], queryFn: () => apiFetch<Product[]>(`/api/products${channelQuery(channel)}`) })
  const stores = useQuery({ queryKey: ['ebay-accounts'], queryFn: () => apiFetch<EbayAccount[]>('/api/ebay-accounts') })
  const [productId, setProductId] = useState(params.get('productId') ?? '')
  const [ebayAccountId, setEbayAccountId] = useState(params.get('shopId')?.split(',')[0] ?? '')
  const [categoryId, setCategoryId] = useState('')
  const [merchantLocationKey, setMerchantLocationKey] = useState('')
  const [itemLocation, setItemLocation] = useState('')
  const [fulfillmentPolicyId, setFulfillmentPolicyId] = useState('')
  const [paymentPolicyId, setPaymentPolicyId] = useState('')
  const [returnPolicyId, setReturnPolicyId] = useState('')
  const [variantMode, setVariantMode] = useState<'none' | 'ai'>('none')
  const [draftPrice, setDraftPrice] = useState('')
  const [draftQuantity, setDraftQuantity] = useState('')
  const [draftFieldErrors, setDraftFieldErrors] = useState<Record<string, string[]>>({})
  // Bộ lọc phản ánh vào URL (replace): status, shopId (danh sách phẩy), q.
  const [status, setStatus] = useParamState('status')
  const [shopFilter, setShopFilter] = useParamListState('shopId')
  const [search, setSearch] = useParamSearch('q')
  const [showCreate, setShowCreate] = useState(Boolean(params.get('productId')))
  // Duyệt hàng loạt: tick từng dòng hoặc tất cả dòng đang lọc (theo cửa hàng/trạng thái), kiểm tra rồi mới đăng.
  const [selected, setSelected] = useState<Set<string>>(new Set())
  const [checks, setChecks] = useState<Map<string, ListingCheckItem>>(new Map())
  const [confirmBulkPublish, setConfirmBulkPublish] = useState(false)

  const setup = useQuery({
    queryKey: ['listing-setup', ebayAccountId],
    queryFn: () => apiFetch<EbayListingSetup>(`/api/ebay-accounts/${ebayAccountId}/listing-setup?marketplaceId=EBAY_US`),
    enabled: Boolean(ebayAccountId),
  })

  /* oxlint-disable react/set-state-in-effect -- shop setup initializes editable policy fields */
  useEffect(() => {
    if (!setup.data) return
    const locationId = firstEnabled(setup.data.locations)
    const location = setup.data.locations.find((row) => row.id === locationId)
    setMerchantLocationKey(locationId)
    setItemLocation(location?.detail || location?.name || '')
    setFulfillmentPolicyId(firstEnabled(setup.data.fulfillmentPolicies))
    setPaymentPolicyId(firstEnabled(setup.data.paymentPolicies))
    setReturnPolicyId(firstEnabled(setup.data.returnPolicies))
  }, [setup.data])
  /* oxlint-enable react/set-state-in-effect */

  /**
   * AppSelect chỉ đánh dấu aria-required, không chặn submit. Form tự kiểm tra và báo bằng toast
   * để không lặp lại lỗi "bấm nút không thấy gì" (xem LOI-CAN-SUA-20260904.md, mục L1).
   */
  const selectedProduct = products.data?.find((product) => product.id === productId)
  const selectedProductId = selectedProduct?.id ?? ''
  const selectedProductCategoryId = selectedProduct?.categoryId?.trim() ?? ''
  const categoryTouchedRef = useRef(false)

  /* oxlint-disable react/set-state-in-effect -- hydrate default categoryId from selected product until edited */
  useEffect(() => {
    if (!selectedProductId || categoryTouchedRef.current) return
    setCategoryId(selectedProductCategoryId)
  }, [selectedProductId, selectedProductCategoryId])
  /* oxlint-enable react/set-state-in-effect */

  function validateDraft(): boolean {
    const missing = [
      { value: productId, label: 'Sản phẩm' },
      { value: ebayAccountId, label: 'Cửa hàng eBay' },
      { value: merchantLocationKey, label: 'Vị trí tồn kho' },
      { value: fulfillmentPolicyId, label: 'Chính sách giao hàng' },
      { value: paymentPolicyId, label: 'Chính sách thanh toán' },
      { value: returnPolicyId, label: 'Chính sách đổi trả' },
    ].filter((field) => !field.value)
    const errors: Record<string, string[]> = {}
    const parsedPrice = Number(draftPrice)
    const parsedQuantity = Number(draftQuantity)
    if (!draftPrice.trim() && selectedProduct && selectedProduct.currency !== 'USD') {
      errors.price = [`Giá bán USD là bắt buộc khi giá vốn là ${selectedProduct.currency}.`]
    } else if (draftPrice.trim() && (!Number.isFinite(parsedPrice) || parsedPrice <= 0)) {
      errors.price = ['Giá bán USD phải là số lớn hơn 0.']
    }
    if (draftQuantity.trim() && (!Number.isFinite(parsedQuantity) || !Number.isInteger(parsedQuantity) || parsedQuantity < 0 || parsedQuantity > 2147483647)) {
      errors.quantity = ['Số lượng phải là số nguyên từ 0 đến 2147483647.']
    }
    setDraftFieldErrors(errors)
    if (missing.length > 0) toast.show(`Còn thiếu: ${missing.map((field) => field.label).join(', ')}.`, 'error')
    return missing.length === 0 && Object.keys(errors).length === 0
  }

  const create = useMutation({
    mutationFn: () => apiFetch<Listing>('/api/listings', {
      method: 'POST',
      body: JSON.stringify({
        productId,
        variantMode,
        ebayAccountId,
        marketplaceId: 'EBAY_US',
        categoryId,
        itemLocation,
        merchantLocationKey,
        fulfillmentPolicyId,
        paymentPolicyId,
        returnPolicyId,
        price: draftPrice.trim() ? Number(draftPrice) : null,
        quantity: draftQuantity.trim() ? Number(draftQuantity) : null,
      }),
    }),
    onSuccess: async (result) => {
      if (result.variantWarning) toast.show(result.variantWarning, 'error')
      toast.show('Đã tạo bản nháp listing. Nhân viên vẫn phải tự duyệt và đăng.')
      await queryClient.invalidateQueries({ queryKey: ['listings'] })
      setShowCreate(false)
    },
    onError: (error) => {
      if (error instanceof HttpError && error.fieldErrors) setDraftFieldErrors(error.fieldErrors)
      toast.show(error instanceof HttpError ? error.message : 'Không thể tạo bản nháp listing.', 'error')
    },
  })

  const act = useMutation({
    mutationFn: (path: string) => apiFetch<Listing>(path, { method: 'POST' }),
    onSuccess: async (row) => {
      toast.show(`Listing: ${listingStatusLabel(row.status)}.`)
      await queryClient.invalidateQueries({ queryKey: ['listings'] })
    },
    onError: (error) => toast.show(error instanceof HttpError ? error.message : 'Không thể thực hiện thao tác listing.', 'error'),
  })

  const check = useMutation({
    mutationFn: (listingIds: string[]) => apiFetch<ListingCheckResponse>('/api/listings/check', { method: 'POST', body: JSON.stringify({ listingIds }) }),
    onSuccess: (result) => {
      setChecks((current) => {
        const next = new Map(current)
        for (const item of result.items) next.set(item.listingId, item)
        return next
      })
      toast.show(result.notReady === 0 ? `${result.ready} listing sẵn sàng đăng.` : `${result.ready} sẵn sàng, ${result.notReady} còn thiếu — xem cột Kiểm tra.`, result.notReady === 0 ? undefined : 'error')
    },
    onError: (error) => toast.show(error instanceof HttpError ? error.message : 'Không kiểm tra được listing.', 'error'),
  })

  const bulkPublish = useMutation({
    mutationFn: (listingIds: string[]) => apiFetch<BulkPublishResponse>('/api/listings/bulk-publish', { method: 'POST', body: JSON.stringify({ listingIds }) }),
    onSuccess: async (result) => {
      setChecks((current) => {
        const next = new Map(current)
        for (const item of result.items) {
          next.set(item.listingId, { listingId: item.listingId, sku: item.sku, storeName: item.storeName, status: item.outcome, ready: item.outcome === 'Queued', errors: item.outcome === 'Skipped' ? { status: [item.message ?? 'Đã bỏ qua.'] } : item.errors })
        }
        return next
      })
      setSelected(new Set())
      const parts = [`Đã đưa ${result.queued} listing vào hàng đợi đăng`]
      if (result.failed > 0) parts.push(`${result.failed} chưa đủ điều kiện`)
      if (result.skipped > 0) parts.push(`${result.skipped} bỏ qua`)
      toast.show(`${parts.join(', ')}.`, result.failed > 0 ? 'error' : undefined)
      await queryClient.invalidateQueries({ queryKey: ['listings'] })
    },
    onError: (error) => toast.show(error instanceof HttpError ? error.message : 'Không đăng được listing.', 'error'),
  })

  const retryAllFailed = useMutation({
    mutationFn: async () => {
      const failedRows = (listings.data ?? []).filter((row) => row.status === 'Failed')
      let ok = 0
      let fail = 0
      for (const row of failedRows) {
        try {
          await apiFetch<Listing>(`/api/listings/${row.id}/retry`, { method: 'POST' })
          ok += 1
        } catch {
          fail += 1
        }
      }
      return { ok, fail }
    },
    onSuccess: async ({ ok, fail }) => {
      toast.show(fail === 0 ? `Đã đưa ${ok} listing lỗi vào hàng đợi thử lại.` : `Đã thử lại ${ok}/${ok + fail}; còn ${fail} listing chưa đạt kiểm tra, hãy mở chi tiết để xử lý.`, fail === 0 ? undefined : 'error')
      await queryClient.invalidateQueries({ queryKey: ['listings'] })
    },
  })

  const remove = useMutation({
    mutationFn: (id: string) => apiFetch<void>(`/api/listings/${id}`, { method: 'DELETE' }),
    onSuccess: async (_result, id) => {
      setSelected((current) => {
        if (!current.has(id)) return current
        const next = new Set(current)
        next.delete(id)
        return next
      })
      setChecks((current) => {
        if (!current.has(id)) return current
        const next = new Map(current)
        next.delete(id)
        return next
      })
      toast.show('Đã xóa bản nháp.')
      await queryClient.invalidateQueries({ queryKey: ['listings'] })
    },
    onError: (error) => toast.show(error instanceof HttpError ? error.message : 'Không thể xóa bản nháp.', 'error'),
  })

  const bulkRemove = useMutation({
    mutationFn: (listingIds: string[]) => apiFetch<BulkDeleteListingsResponse>('/api/listings/bulk-delete', {
      method: 'POST',
      body: JSON.stringify({ listingIds }),
    }),
    onSuccess: async (result, listingIds) => {
      setSelected(new Set())
      setChecks((current) => {
        const next = new Map(current)
        for (const id of listingIds) next.delete(id)
        return next
      })
      toast.show(
        result.skipped > 0
          ? `Đã xóa ${result.deleted} bản nháp, bỏ qua ${result.skipped} listing.`
          : `Đã xóa ${result.deleted} bản nháp.`,
      )
      await queryClient.invalidateQueries({ queryKey: ['listings'] })
    },
    onError: (error) => toast.show(error instanceof HttpError ? error.message : 'Không thể xóa bản nháp đã chọn.', 'error'),
  })

  const rows = listings.data ?? []
  const { isProduction } = useAppConfig()
  const productionNote = isProduction ? ' Máy chủ đang chạy eBay PRODUCTION: listing lên sàn thật, có thể phát sinh phí eBay.' : ''
  const [pendingPublish, setPendingPublish] = useState<Listing | null>(null)
  const [pendingDelete, setPendingDelete] = useState<Listing | null>(null)
  const [confirmBulkDelete, setConfirmBulkDelete] = useState(false)
  const [confirmRetryAll, setConfirmRetryAll] = useState(false)
  const counts = useMemo(() => {
    const items = listings.data ?? []
    const next: Record<string, number> = { '': items.length }
    for (const item of LISTING_STATUSES) next[item] = 0
    for (const row of items) next[row.status] = (next[row.status] ?? 0) + 1
    return next
  }, [listings.data])
  const filtered = useMemo(() => {
    const items = listings.data ?? []
    const needle = search.trim().toLowerCase()
    return items.filter((row) => {
      if (status && row.status !== status) return false
      if (shopFilter.length > 0 && !shopFilter.includes(row.ebayAccountId)) return false
      if (!needle) return true
      return `${row.productTitle} ${row.sku} ${row.ebayListingId ?? ''} ${row.storeName ?? ''}`.toLowerCase().includes(needle)
    })
  }, [listings.data, status, shopFilter, search])
  const publishable = useMemo(() => filtered.filter(canPublish), [filtered])
  const allChecked = publishable.length > 0 && publishable.every((row) => selected.has(row.id))
  const selectedIds = useMemo(() => publishable.filter((row) => selected.has(row.id)).map((row) => row.id), [publishable, selected])
  const deletableSelectedIds = useMemo(() => publishable.filter((row) => selected.has(row.id) && canDelete(row)).map((row) => row.id), [publishable, selected])
  const selectedStores = useMemo(() => new Set(publishable.filter((row) => selected.has(row.id)).map((row) => row.storeName || 'Cửa hàng eBay')), [publishable, selected])

  function toggle(id: string) {
    setSelected((current) => {
      const next = new Set(current)
      if (next.has(id)) next.delete(id)
      else next.add(id)
      return next
    })
  }

  function toggleAll() {
    setSelected(allChecked ? new Set() : new Set(publishable.map((row) => row.id)))
  }

  function readinessCell(listing: Listing) {
    const result = checks.get(listing.id)
    if (!result) return <span className="dot-empty">·</span>
    if (result.ready) return <Badge tone="success" title="Đủ điều kiện đăng">{result.status === 'Queued' ? 'Đã vào hàng đợi' : 'Sẵn sàng'}</Badge>
    const text = describeErrors(result.errors)
    return <Badge tone="critical" className="listing-check-pill" title={text}>Thiếu: {text}</Badge>
  }

  const tabItems: TabItem<StatusTab>[] = [
    { id: '', label: 'Tất cả', count: counts[''] },
    ...LISTING_STATUSES.map((id) => ({ id, label: listingStatusLabel(id), count: counts[id], tone: id === 'Failed' ? 'critical' as const : undefined })),
  ]
  const kpiItems: KpiItem[] = [
    { key: 'total', label: 'Tổng số', icon: 'listing', iconTone: 'dark', value: listings.isLoading ? <SkeletonValue /> : listings.isError ? '·' : rows.length },
    { key: 'published', label: 'Đã đăng', icon: 'check', iconTone: 'green', value: listings.isLoading ? <SkeletonValue /> : listings.isError ? '·' : counts.Published ?? 0, tone: 'success' },
    { key: 'draft', label: 'Bản nháp', icon: 'note', iconTone: 'dark', value: listings.isLoading ? <SkeletonValue /> : listings.isError ? '·' : counts.Draft ?? 0 },
    { key: 'failed', label: 'Bị lỗi', icon: 'alert', iconTone: 'sage', value: listings.isLoading ? <SkeletonValue /> : listings.isError ? '·' : counts.Failed ?? 0, tone: (counts.Failed ?? 0) > 0 ? 'critical' : 'default' },
    { key: 'ended', label: 'Đã kết thúc', icon: 'clock', iconTone: 'sage', value: listings.isLoading ? <SkeletonValue /> : listings.isError ? '·' : counts.Ended ?? 0 },
  ]

  return (
    <Page>
      <PageHeader
        breadcrumbs={[{ label: 'Tổng quan', to: base }, { label }, { label: 'Listing' }]}
        title={`Listing ${label}`}
        info={<InfoPanel title="Hướng dẫn listing" sections={[
          { h: 'Tạo nháp trước, con người đăng sau', p: 'Hệ thống chỉ tạo BẢN NHÁP. Đăng lên eBay, chỉnh sửa hoặc kết thúc listing luôn cần nhân viên bấm xác nhận; hệ thống không tự đăng.' },
          { h: 'Listing bị lỗi', p: 'Listing bị eBay từ chối sẽ chuyển sang Lỗi và hiển thị nguyên nhân. Hãy sửa sản phẩm hoặc chính sách rồi bấm Thử lại.' },
          { h: 'Phạm vi theo dõi', p: 'Hệ thống chỉ theo dõi listing được tạo từ đây. Listing đã có sẵn trên shop không được kéo vào, nhưng đơn hàng, tin nhắn và tài chính vẫn đồng bộ bình thường.' },
        ]} />}
        subtitle={channel === 'Pod' ? 'Tạo bản nháp từ sản phẩm đã áp dụng mẫu; nhân viên là người duyệt và bấm đăng.' : 'Tạo bản nháp từ sản phẩm đã chỉnh nội dung SEO; AI không bao giờ tự đăng.'}
        secondaryActions={<>
          {canOperate && (counts.Failed ?? 0) > 0 ? (
            <Button loading={retryAllFailed.isPending} onClick={() => setConfirmRetryAll(true)}>
              {retryAllFailed.isPending ? 'Đang thử lại…' : `Thử lại ${counts.Failed} listing lỗi`}
            </Button>
          ) : null}
          <LinkButton to={`${base}/products`}>Chọn sản phẩm</LinkButton>
        </>}
        primaryAction={canOperate ? (
          <Button variant="primary" onClick={() => setShowCreate((value) => !value)}>{showCreate ? 'Đóng biểu mẫu' : 'Tạo bản nháp'}</Button>
        ) : undefined}
      />
      {!canOperate ? <Banner tone="info">Kế toán chỉ có quyền xem listing.</Banner> : null}
      <ConfirmDialog
        open={pendingPublish !== null}
        title={isProduction ? 'Đăng listing lên eBay PRODUCTION?' : 'Đăng listing lên eBay?'}
        description={pendingPublish ? `SKU ${pendingPublish.sku}${pendingPublish.storeName ? ` · ${pendingPublish.storeName}` : ''} sẽ được đưa vào hàng đợi đăng lên eBay. Hành động này tạo listing thật trên sàn.${productionNote}` : ''}
        confirmLabel={isProduction ? 'Đăng lên eBay Production' : 'Đăng lên eBay'}
        danger={isProduction}
        busy={act.isPending}
        onCancel={() => setPendingPublish(null)}
        onConfirm={() => { if (pendingPublish) { act.mutate(`/api/listings/${pendingPublish.id}/publish`); setPendingPublish(null) } }}
      />
      <ConfirmDialog
        open={confirmBulkPublish}
        title={isProduction ? `Đăng ${selectedIds.length} listing lên eBay PRODUCTION?` : `Đăng ${selectedIds.length} listing lên eBay?`}
        description={`${selectedIds.length} listing đã chọn (${[...selectedStores].join(', ')}) sẽ được kiểm tra lại rồi đưa vào hàng đợi đăng; listing còn thiếu sẽ báo riêng, không đăng. Hành động này tạo listing thật trên sàn.${productionNote}`}
        confirmLabel={isProduction ? 'Đăng lên eBay Production' : 'Đăng lên eBay'}
        danger={isProduction}
        busy={bulkPublish.isPending}
        onCancel={() => setConfirmBulkPublish(false)}
        onConfirm={() => { bulkPublish.mutate(selectedIds); setConfirmBulkPublish(false) }}
      />
      <ConfirmDialog
        open={confirmRetryAll}
        title={`Thử lại ${counts.Failed ?? 0} listing lỗi?`}
        description={`Mỗi listing lỗi sẽ được kiểm tra lại và đưa vào hàng đợi đăng lên eBay.${productionNote}`}
        confirmLabel="Thử lại tất cả"
        danger={isProduction}
        busy={retryAllFailed.isPending}
        onCancel={() => setConfirmRetryAll(false)}
        onConfirm={() => { retryAllFailed.mutate(); setConfirmRetryAll(false) }}
      />
      <ConfirmDialog
        open={pendingDelete !== null}
        title="Xóa bản nháp?"
        description={pendingDelete ? `SKU ${pendingDelete.sku}${pendingDelete.storeName ? ` · ${pendingDelete.storeName}` : ''} sẽ bị xóa khỏi danh sách listing. Sản phẩm gốc trong kho vẫn được giữ nguyên.` : ''}
        confirmLabel="Xóa bản nháp"
        danger
        busy={remove.isPending}
        onCancel={() => setPendingDelete(null)}
        onConfirm={() => { if (pendingDelete) { remove.mutate(pendingDelete.id); setPendingDelete(null) } }}
      />
      <ConfirmDialog
        open={confirmBulkDelete}
        title={`Xóa ${deletableSelectedIds.length} bản nháp?`}
        description={`${deletableSelectedIds.length} bản nháp/listing lỗi đã chọn sẽ bị xóa khỏi danh sách. Sản phẩm gốc trong kho và các listing đã đăng vẫn được giữ nguyên.`}
        confirmLabel="Xóa đã chọn"
        danger
        busy={bulkRemove.isPending}
        onCancel={() => setConfirmBulkDelete(false)}
        onConfirm={() => { bulkRemove.mutate(deletableSelectedIds); setConfirmBulkDelete(false) }}
      />
      <KpiStrip items={kpiItems} ariaLabel="Số liệu listing" />

      <Card flush>
        <CardHeader icon="listing" iconTone="dark" title="Danh sách listing" count={listings.isLoading || listings.isError ? undefined : rows.length} description="Nhân viên là người duyệt và bấm đăng." />
        <Tabs items={tabItems} value={status as StatusTab} onChange={setStatus} ariaLabel="Lọc theo trạng thái listing" />

        <Filters
          search={{ value: search, onChange: setSearch, placeholder: 'Tiêu đề, SKU, ID listing eBay…', label: 'Tìm listing' }}
        >
          <FilterChip label="Cửa hàng" selected={shopFilter} onChange={setShopFilter}
            options={(stores.data ?? []).map((store) => ({ id: store.id, label: store.storeName || store.username || 'Cửa hàng eBay' }))} />
        </Filters>

        {canOperate && showCreate ? (
          <CardSection>
            <form onSubmit={(event) => { event.preventDefault(); if (!validateDraft()) return; create.mutate() }}>
              <CardHeader icon="note" iconTone="sage" title="Tạo bản nháp listing" actions={<Badge tone="warning">Không tự động đăng</Badge>} />
              <div className="listings-form-grid">
                <label>Sản phẩm
                  <AppSelect aria-label="Sản phẩm" value={productId} onChange={(event) => {
                    const nextId = event.target.value
                    const nextProduct = products.data?.find((product) => product.id === nextId)
                    categoryTouchedRef.current = false
                    setProductId(nextId)
                    setCategoryId(nextProduct?.categoryId?.trim() ?? '')
                    setDraftPrice('')
                    setDraftQuantity('')
                    setDraftFieldErrors({})
                  }} required>
                    <option value="">Chọn sản phẩm</option>
                    {products.data?.map((product) => <option key={product.id} value={product.id}>{product.sku} · {product.title}</option>)}
                  </AppSelect>
                </label>
                <label>Cửa hàng eBay
                  <AppSelect aria-label="Cửa hàng eBay" value={ebayAccountId} onChange={(event) => setEbayAccountId(event.target.value)} required>
                    <option value="">Chọn cửa hàng</option>
                    {stores.data?.map((store) => <option key={store.id} value={store.id}>{store.storeName || store.username}</option>)}
                  </AppSelect>
                </label>
                <div className="listings-form-field">
                  <label htmlFor="listing-draft-price">Giá bán USD</label>
                  <input
                    id="listing-draft-price"
                    type="number"
                    inputMode="decimal"
                    step="any"
                    value={draftPrice}
                    placeholder={selectedProduct?.currency === 'USD' ? `Để trống: $${selectedProduct.salePrice.toFixed(2)}` : 'Nhập giá USD'}
                    onChange={(event) => {
                      setDraftPrice(event.target.value)
                      setDraftFieldErrors((current) => { const { price: _price, ...rest } = current; return rest })
                    }}
                    aria-invalid={draftFieldErrors.price ? 'true' : undefined}
                    aria-required={selectedProduct && selectedProduct.currency !== 'USD' ? 'true' : undefined}
                    aria-describedby={draftFieldErrors.price ? 'listing-price-error' : selectedProduct && selectedProduct.currency !== 'USD' ? 'listing-price-warning' : undefined}
                  />
                  {draftFieldErrors.price ? <span id="listing-price-error" className="field-error" role="alert">{draftFieldErrors.price.join(' ')}</span> : null}
                </div>
                <div className="listings-form-field">
                  <label htmlFor="listing-draft-quantity">Số lượng</label>
                  <input
                    id="listing-draft-quantity"
                    type="number"
                    inputMode="numeric"
                    value={draftQuantity}
                    placeholder={selectedProduct ? `Để trống: ${selectedProduct.quantity}` : 'Theo sản phẩm'}
                    onChange={(event) => {
                      setDraftQuantity(event.target.value)
                      setDraftFieldErrors((current) => { const { quantity: _quantity, ...rest } = current; return rest })
                    }}
                    aria-invalid={draftFieldErrors.quantity ? 'true' : undefined}
                    aria-describedby={draftFieldErrors.quantity ? 'listing-quantity-error' : undefined}
                  />
                  {draftFieldErrors.quantity ? <span id="listing-quantity-error" className="field-error" role="alert">{draftFieldErrors.quantity.join(' ')}</span> : null}
                </div>
                <label>ID danh mục (danh mục lá)<input value={categoryId} onChange={(event) => { categoryTouchedRef.current = true; setCategoryId(event.target.value) }} required placeholder="Ví dụ: 33559" /></label>
                <label>Vị trí tồn kho
                  <AppSelect
                    aria-label="Vị trí tồn kho"
                    value={merchantLocationKey}
                    onChange={(event) => {
                      const key = event.target.value
                      setMerchantLocationKey(key)
                      const location = setup.data?.locations.find((row) => row.id === key)
                      setItemLocation(location?.detail || location?.name || '')
                    }}
                    required
                    disabled={!ebayAccountId || setup.isLoading}
                  >
                    <option value="">{setup.isLoading ? 'Đang tải vị trí…' : 'Chọn vị trí'}</option>
                    {setup.data?.locations.map((location) => (
                      <option key={location.id} value={location.id} disabled={!location.enabled}>{optionLabel(location)}</option>
                    ))}
                  </AppSelect>
                </label>
                <label>Chính sách giao hàng
                  <AppSelect aria-label="Chính sách giao hàng" value={fulfillmentPolicyId} onChange={(event) => setFulfillmentPolicyId(event.target.value)} required disabled={!ebayAccountId || setup.isLoading}>
                    <option value="">{setup.isLoading ? 'Đang tải chính sách…' : 'Chọn chính sách giao hàng'}</option>
                    {setup.data?.fulfillmentPolicies.map((policy) => (
                      <option key={policy.id} value={policy.id}>{optionLabel(policy)}</option>
                    ))}
                  </AppSelect>
                </label>
                <label>Chính sách thanh toán
                  <AppSelect aria-label="Chính sách thanh toán" value={paymentPolicyId} onChange={(event) => setPaymentPolicyId(event.target.value)} required disabled={!ebayAccountId || setup.isLoading}>
                    <option value="">{setup.isLoading ? 'Đang tải chính sách…' : 'Chọn chính sách thanh toán'}</option>
                    {setup.data?.paymentPolicies.map((policy) => (
                      <option key={policy.id} value={policy.id}>{optionLabel(policy)}</option>
                    ))}
                  </AppSelect>
                </label>
                <label>Chính sách đổi trả
                  <AppSelect aria-label="Chính sách đổi trả" value={returnPolicyId} onChange={(event) => setReturnPolicyId(event.target.value)} required disabled={!ebayAccountId || setup.isLoading}>
                    <option value="">{setup.isLoading ? 'Đang tải chính sách…' : 'Chọn chính sách đổi trả'}</option>
                    {setup.data?.returnPolicies.map((policy) => (
                      <option key={policy.id} value={policy.id}>{optionLabel(policy)}</option>
                    ))}
                  </AppSelect>
                </label>
              </div>
              {selectedProduct && selectedProduct.currency !== 'USD' ? (
                <div id="listing-price-warning" className="listing-currency-warning" role="status">Giá vốn đang là {selectedProduct.currency}, nhập giá bán USD</div>
              ) : null}
              <CategorySuggest
                key={`${ebayAccountId}:${productId}`}
                accountId={ebayAccountId || undefined}
                defaultQuery={products.data?.find((product) => product.id === productId)?.title ?? ''}
                onPick={(pickedId) => { categoryTouchedRef.current = true; setCategoryId(pickedId) }}
              />
              {setup.isError ? (
                <Banner tone="critical">Không lấy được chính sách hoặc vị trí từ eBay. Cửa hàng phải đang hoạt động; nếu là cửa hàng mới, hãy tạo chính sách bán hàng trong Seller Hub.</Banner>
              ) : null}
              {setup.data && setup.data.fulfillmentPolicies.length + setup.data.paymentPolicies.length + setup.data.returnPolicies.length === 0 ? (
                <Banner tone="critical">Cửa hàng chưa có chính sách bán hàng. Hãy tạo chính sách Giao hàng / Thanh toán / Đổi trả trong eBay Seller Hub rồi chọn lại cửa hàng.</Banner>
              ) : null}
              <label className="inline-form"><input type="checkbox" checked={variantMode === 'ai'} disabled={create.isPending} onChange={event => setVariantMode(event.target.checked ? 'ai' : 'none')} />AI sinh tiêu đề/mô tả khác bản gốc</label>
              <div className="listings-form-actions">
                <Button type="submit" variant="primary" disabled={create.isPending || setup.isLoading}>{create.isPending ? 'Đang tạo…' : 'Tạo bản nháp'}</Button>
                <span className="fine-print">Bản nháp chưa lên eBay. Bạn sẽ bấm Đăng riêng sau khi kiểm tra.</span>
              </div>
            </form>
          </CardSection>
        ) : null}

        {listings.isLoading ? <SkeletonRows rows={6} thumb label="Đang tải listing…" /> : null}
        {listings.isError ? <ErrorBanner title="Không tải được listing" onRetry={() => void listings.refetch()} /> : null}
        {!listings.isLoading && rows.length === 0 ? (
          <EmptyState
            icon="listing"
            title="Chưa có listing"
            description="Hãy chuyển dữ liệu crawl vào kho sản phẩm, chỉnh tiêu đề/SKU/giá rồi tạo bản nháp. Đăng lên eBay luôn cần nhân viên xác nhận."
            action={<div className="inline-links"><Link to={`${base}/products`}>Mở kho sản phẩm</Link><Link to={`${base}/source-products`}>Mở dữ liệu đã crawl</Link></div>}
          />
        ) : null}
        {!listings.isLoading && rows.length > 0 && filtered.length === 0 ? (
          <EmptyState icon="search" title="Không có listing phù hợp bộ lọc" />
        ) : null}

        {filtered.length > 0 ? (
          <DataTable
            columns={([
              ...(canOperate ? [{ key: 'check', width: 36, header: <input type="checkbox" checked={allChecked} disabled={publishable.length === 0} onChange={toggleAll} aria-label="Chọn tất cả listing đăng được" /> }] : []),
              { key: 'title', label: 'Sản phẩm', sort: (l) => l.effectiveTitle || l.productTitle || l.sku },
              { key: 'sku', label: 'SKU', sort: (l) => l.sku },
              { key: 'store', label: 'Cửa hàng', sort: (l) => l.storeName ?? null },
              ...(canViewFinance ? [{ key: 'price', label: 'Giá', align: 'right' as const, sort: (l: Listing) => l.price }] : []),
              { key: 'qty', label: 'SL', align: 'right', sort: (l) => l.quantity },
              { key: 'status', label: 'Trạng thái', sort: (l) => listingStatusLabel(l.status) },
              { key: 'readiness', label: 'Kiểm tra', sort: (l) => checks.get(l.id)?.ready === undefined ? null : checks.get(l.id)?.ready ? 1 : 0 },
              { key: 'ebayId', label: 'eBay ID', sort: (l) => l.ebayListingId ?? null },
              { key: 'actions' },
            ] as TableColumn<Listing>[])}
            rows={filtered}
            rowHeight="lg"
            caption="Bảng listing"
            renderRow={(listing) => (
                  <tr key={listing.id} className={selected.has(listing.id) ? 'is-selected' : undefined}>
                    {canOperate ? <td><input type="checkbox" checked={selected.has(listing.id)} disabled={!canPublish(listing)} onChange={() => toggle(listing.id)} aria-label={`Chọn ${listing.sku}`} /></td> : null}
                    <td className="listing-title-cell">
                      <div className="prod-title">
                        {listing.productImageUrl ? <img src={listing.productImageUrl} alt="" /> : <div className="prod-thumb" />}
                        <div>
                          <Link to={`${base}/listings/${listing.id}`}><strong>{listing.effectiveTitle || listing.productTitle || listing.sku}</strong></Link>{listing.title ? <Badge>Riêng</Badge> : null}
                          {listing.lastError ? <small className="danger-text">{listing.lastError}</small> : <small>{timeAgo(listing.updatedAt)}</small>}
                        </div>
                      </div>
                    </td>
                    <td className="id-cell">{listing.sku}</td>
                    <td>{listing.storeName || '·'}</td>
                    {canViewFinance ? <td className="align-r"><Money amount={listing.price}>{money(listing.price, listing.currency)}</Money></td> : null}
                    <td className="align-r tnum">{listing.quantity}</td>
                    <td><Badge tone={badgeToneFromLegacy(listingStatusClass(listing.status))}>{listingStatusLabel(listing.status)}</Badge></td>
                    <td className="listing-check-cell">{readinessCell(listing)}</td>
                    <td>{listing.ebayListingId ? <code>{listing.ebayListingId}</code> : '·'}</td>
                    <td className="table-actions">
                      <Link to={`${base}/listings/${listing.id}`} className="tlink">Chi tiết</Link>
                      {canOperate && listing.status === 'Draft' ? (
                        <Button size="sm" disabled={act.isPending} onClick={() => setPendingPublish(listing)}>Đăng</Button>
                      ) : null}
                      {canOperate && listing.status === 'Failed' ? (
                        <Button size="sm" disabled={act.isPending} onClick={() => act.mutate(`/api/listings/${listing.id}/retry`)}>Thử lại</Button>
                      ) : null}
                      {canOperate && canDelete(listing) ? (
                        <Button size="sm" variant="critical" disabled={remove.isPending} onClick={() => setPendingDelete(listing)} aria-label={`Xóa ${listing.sku}`}>Xóa</Button>
                      ) : null}
                    </td>
                  </tr>
            )}
          />
        ) : null}
      </Card>

      {canOperate && selectedIds.length > 0 ? (
        <BulkBar count={selectedIds.length} noun="listing" onClear={() => setSelected(new Set())}>
          <Button size="sm" disabled={check.isPending} onClick={() => check.mutate(selectedIds)}>{check.isPending ? 'Đang kiểm tra…' : `Kiểm tra ${selectedIds.length}`}</Button>
          <Button size="sm" variant="primary" disabled={bulkPublish.isPending || check.isPending} onClick={() => setConfirmBulkPublish(true)}>Đăng {selectedIds.length} lên eBay</Button>
          {deletableSelectedIds.length > 0 ? (
            <Button size="sm" variant="critical" disabled={bulkRemove.isPending || bulkPublish.isPending} onClick={() => setConfirmBulkDelete(true)}>
              {bulkRemove.isPending ? 'Đang xóa…' : `Xóa ${deletableSelectedIds.length}`}
            </Button>
          ) : null}
        </BulkBar>
      ) : null}
    </Page>
  )
}
