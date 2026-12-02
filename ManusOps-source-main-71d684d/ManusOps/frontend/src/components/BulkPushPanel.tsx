import { Fragment, useEffect, useRef, useState } from 'react'
import { Link } from 'react-router-dom'
import { useMutation, useQueries, useQuery } from '@tanstack/react-query'
import { HttpError, apiFetch } from '../api/client'
import { useAuth } from '../auth/AuthContext'
import { DataTable } from '../ui/DataTable'
import { AppSelect } from './AppSelect'
import { Icon } from './Icon'
import { CategorySuggest } from './CategorySuggest'
import { useToast } from './Toast'
import type { BulkCreateListingsResponse, EbayAccount, EbayListingSetup, EbayNamedOption, Product } from '../types'
import './BulkPushPanel.css'

type ProductPricing = Pick<Product, 'salePrice' | 'currency' | 'quantity' | 'title'>
type PriceMode = 'Product' | 'Set' | 'Percent' | 'Delta'

export type ShopTarget = {
  priceMode: PriceMode
  priceValue: number | null
  quantity: number | null
  categoryId: string
  ebayAccountId: string
  itemLocation: string
  merchantLocationKey: string
  fulfillmentPolicyId: string
  paymentPolicyId: string
  returnPolicyId: string
}

function decimalParts(value: number): [bigint, bigint] | null {
  if (!Number.isFinite(value)) return null
  const [digits, exponent = '0'] = value.toString().split('e')
  const scale = (digits.split('.')[1]?.length ?? 0) - Number(exponent)
  const numerator = BigInt(digits.replace('.', ''))
  return scale >= 0 ? [numerator, 10n ** BigInt(scale)] : [numerator * 10n ** BigInt(-scale), 1n]
}

function fitsDecimal(value: number): boolean {
  const parts = decimalParts(value)
  return Boolean(parts && (parts[0] < 0n ? -parts[0] : parts[0]) <= 79228162514264337593543950335n * parts[1])
}

function calculatedPrice(target: ShopTarget, product?: ProductPricing): number {
  const base = decimalParts(product?.salePrice ?? 0)
  const change = decimalParts(target.priceValue ?? 0)
  if (!base || !change) return NaN
  // Tính bằng phân số thập phân trước khi làm tròn để 10,02 tăng 25% khớp decimal backend: 12,53.
  let [amount, scale] = base
  if (target.priceMode === 'Set') [amount, scale] = change
  else if (target.priceMode === 'Percent') {
    amount *= 100n * change[1] + change[0]
    scale *= 100n * change[1]
  } else if (target.priceMode === 'Delta') {
    amount = amount * change[1] + change[0] * scale
    scale *= change[1]
  }
  const absolute = amount < 0n ? -amount : amount
  const cents = (absolute * 200n + scale) / (scale * 2n)
  return Number(amount < 0n ? -cents : cents) / 100
}

function explicitUsdPrice(target: ShopTarget): boolean {
  return target.priceMode === 'Set' && target.priceValue !== null && Number.isFinite(target.priceValue) && calculatedPrice(target) > 0
}

function previewPrice(target: ShopTarget, product?: ProductPricing): string {
  if (target.priceMode !== 'Set' && !product) return 'Chưa có giá sản phẩm đầu tiên.'
  if (target.priceMode !== 'Set' && product?.currency.trim().toUpperCase() !== 'USD')
    return `Giá nguồn là ${product?.currency}; chọn Đặt giá để nhập giá bán USD.`
  if (target.priceMode !== 'Product' && target.priceValue === null) return 'Nhập giá trị để xem trước.'
  const price = calculatedPrice(target, product)
  if (!Number.isFinite(price) || price <= 0) return 'Giá sau điều chỉnh phải lớn hơn 0'
  return `≈ ${formatMoney(price, 'USD')} cho sản phẩm đầu tiên`
}

function formatMoney(price: number, currency: string): string {
  return new Intl.NumberFormat('en-US', { style: 'currency', currency }).format(price)
}

function firstEnabled(options: EbayNamedOption[] | undefined): string {
  return options?.find((option) => option.enabled !== false)?.id ?? ''
}

function optionLabel(option: EbayNamedOption): string {
  return option.detail ? `${option.name} · ${option.detail}` : option.name
}

function storeName(store: EbayAccount): string {
  return store.displayName || store.storeName || store.username || 'Cửa hàng eBay'
}

/** Cửa hàng chưa hoạt động: eBay sẽ từ chối tải chính sách và tạo listing → cảnh báo ngay khi tick. */
function storeBlockReason(store: EbayAccount): string | null {
  if (store.status === 'NeedsReconnect') return 'Cần kết nối lại'
  if (store.status === 'Expired') return 'Token đã hết hạn'
  if (store.status === 'Disconnected') return 'Đã ngắt kết nối'
  return null
}

function setupQuery(storeId: string) {
  return {
    queryKey: ['listing-setup', storeId],
    queryFn: () => apiFetch<EbayListingSetup>(`/api/ebay-accounts/${storeId}/listing-setup?marketplaceId=EBAY_US`),
  }
}

const TARGET_FIELDS: { key: 'merchantLocationKey' | 'fulfillmentPolicyId' | 'paymentPolicyId' | 'returnPolicyId'; label: string }[] = [
  { key: 'merchantLocationKey', label: 'vị trí kho' },
  { key: 'fulfillmentPolicyId', label: 'chính sách giao hàng' },
  { key: 'paymentPolicyId', label: 'chính sách thanh toán' },
  { key: 'returnPolicyId', label: 'chính sách đổi trả' },
]

function missingFields(target: ShopTarget, setup?: EbayListingSetup): string[] {
  const options = [setup?.locations, setup?.fulfillmentPolicies, setup?.paymentPolicies, setup?.returnPolicies]
  // Lựa chọn được nhớ có thể đã bị xóa trên eBay; phải chọn lại trước khi tạo thay vì gửi policy hết hiệu lực.
  return TARGET_FIELDS.filter((field, index) => !target[field.key] || (options[index] && !options[index]?.some(option => option.id === target[field.key] && option.enabled !== false))).map(field => field.label)
}

// Khởi tạo cả shop ở trang bảng khác; chọn tất cả không được buộc người dùng mở từng trang để nhận chính sách mặc định.
function ShopTargetDefaults({ setup, target, onChange }: {
  setup?: EbayListingSetup
  target: ShopTarget
  onChange: (next: ShopTarget) => void
}) {
  /* oxlint-disable react/set-state-in-effect -- Chỉ khởi tạo lựa chọn khi tải chính sách để người dùng không phải chọn lại. */
  useEffect(() => {
    if (!setup || target.merchantLocationKey) return
    const locationId = firstEnabled(setup.locations)
    const location = setup.locations.find((row) => row.id === locationId)
    onChange({
      ...target,
      merchantLocationKey: locationId,
      itemLocation: location?.detail || location?.name || '',
      fulfillmentPolicyId: firstEnabled(setup.fulfillmentPolicies),
      paymentPolicyId: firstEnabled(setup.paymentPolicies),
      returnPolicyId: firstEnabled(setup.returnPolicies),
    })
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [setup])
  /* oxlint-enable react/set-state-in-effect */

  return null
}

function ShopTargetRow({ store, target, firstProduct, disabled, onChange, onApplyAll }: {
  firstProduct?: ProductPricing
  onApplyAll: () => void
  store: EbayAccount
  target: ShopTarget
  disabled: boolean
  onChange: (next: ShopTarget) => void
}) {
  const setup = useQuery(setupQuery(store.id))

  const missing = setup.data ? missingFields(target, setup.data) : []

  return (
    <div className="shop-target" role="group" aria-label={`Cấu hình ${storeName(store)}`}>
      <strong>{storeName(store)}</strong>
      <fieldset className="shop-pricing" disabled={disabled}>
        <legend>Giá bán và danh mục cho cửa hàng này</legend>
        <div className="shop-pricing-grid">
          <label>Giá bán USD<AppSelect aria-label="Chế độ giá" value={target.priceMode} disabled={disabled} onChange={event => onChange({ ...target, priceMode: event.target.value as PriceMode })}>
            <option value="Product">Theo sản phẩm</option><option value="Set">Đặt giá</option><option value="Percent">Tăng/giảm %</option><option value="Delta">Cộng/trừ số tiền</option>
          </AppSelect></label>
          <label>Giá trị {target.priceMode === 'Percent' ? '(%)' : '(USD)'}<input type="number" step="any" aria-label="Giá trị" disabled={target.priceMode === 'Product'} value={target.priceValue ?? ''} placeholder={target.priceMode === 'Product' ? 'Dùng giá sản phẩm' : 'Nhập giá trị'} onChange={event => onChange({ ...target, priceValue: event.target.value === '' ? null : Number(event.target.value) })} /></label>
          <label>Số lượng<input type="number" step="1" min="0" max="2147483647" aria-label="Số lượng" value={target.quantity ?? ''} placeholder="Theo từng sản phẩm" onChange={event => onChange({ ...target, quantity: event.target.value === '' ? null : Number(event.target.value) })} /></label>
          <label>Danh mục eBay<input aria-label="Danh mục eBay" value={target.categoryId} placeholder="Dùng danh mục chung hoặc mẫu" onChange={event => onChange({ ...target, categoryId: event.target.value })} /></label>
        </div>
        <p className="shop-price-preview" role="status">{previewPrice(target, firstProduct)}</p>
        <CategorySuggest accountId={store.id} defaultQuery={firstProduct?.title} onPick={categoryId => onChange({ ...target, categoryId })} />
        <button type="button" className="btn sm ghost" onClick={onApplyAll}>Áp dụng cho tất cả shop đang chọn</button>
        <small className="cell-sub">Áp dụng giá, số lượng và danh mục. Vị trí kho và chính sách vẫn theo từng cửa hàng.</small>
      </fieldset>
      {setup.isLoading ? <span className="muted" role="status">Đang tải chính sách…</span> : null}
      {setup.isError ? <span className="danger-text">Không tải được chính sách — cửa hàng phải ở trạng thái hoạt động. <Link to="/ebay-accounts">Mở Quản lý cửa hàng</Link></span> : null}
      {setup.data ? (
        <div className="shop-target-grid">
          <AppSelect disabled={disabled} aria-label="Vị trí kho" value={target.merchantLocationKey} onChange={(event) => {
            const key = event.target.value
            const location = setup.data.locations.find((row) => row.id === key)
            onChange({ ...target, merchantLocationKey: key, itemLocation: location?.detail || location?.name || '' })
          }}>
            <option value="">Vị trí kho…</option>
            {setup.data.locations.map((location) => <option key={location.id} value={location.id} disabled={!location.enabled}>{optionLabel(location)}</option>)}
          </AppSelect>
          <AppSelect disabled={disabled} aria-label="Chính sách giao hàng" value={target.fulfillmentPolicyId} onChange={(event) => onChange({ ...target, fulfillmentPolicyId: event.target.value })}>
            <option value="">Chính sách giao hàng…</option>
            {setup.data.fulfillmentPolicies.map((policy) => <option key={policy.id} value={policy.id} disabled={policy.enabled === false}>{optionLabel(policy)}</option>)}
          </AppSelect>
          <AppSelect disabled={disabled} aria-label="Chính sách thanh toán" value={target.paymentPolicyId} onChange={(event) => onChange({ ...target, paymentPolicyId: event.target.value })}>
            <option value="">Chính sách thanh toán…</option>
            {setup.data.paymentPolicies.map((policy) => <option key={policy.id} value={policy.id} disabled={policy.enabled === false}>{optionLabel(policy)}</option>)}
          </AppSelect>
          <AppSelect disabled={disabled} aria-label="Chính sách đổi trả" value={target.returnPolicyId} onChange={(event) => onChange({ ...target, returnPolicyId: event.target.value })}>
            <option value="">Chính sách đổi trả…</option>
            {setup.data.returnPolicies.map((policy) => <option key={policy.id} value={policy.id} disabled={policy.enabled === false}>{optionLabel(policy)}</option>)}
          </AppSelect>
        </div>
      ) : null}
      {missing.length > 0 ? (
        <p className="shop-target-missing" role="status"><Icon name="alert" size={13} /> Thiếu hoặc không còn dùng được: {missing.join(', ')}{setup.data && setup.data.fulfillmentPolicies.length + setup.data.paymentPolicies.length + setup.data.returnPolicies.length === 0 ? ' — cửa hàng chưa có chính sách bán hàng, hãy tạo trong eBay Seller Hub.' : '.'}</p>
      ) : null}
    </div>
  )
}

type PrecheckItem = {
  productId: string
  ebayAccountId: string
  outcome: 'Ok' | 'Duplicate' | 'ProductNotReady' | 'StoreNotActive' | 'TeamMismatch' | 'CurrencyMismatch' | 'MissingAspects' | 'NoCategory'
  missingAspects: string[]
  warnings: string[]
}
const OUTCOMES = {
  Ok: { label: 'Sẵn sàng', color: 'ok' },
  Duplicate: { label: 'Trùng SKU', color: 'mute' },
  ProductNotReady: { label: 'Chưa sẵn sàng', color: 'err' },
  StoreNotActive: { label: 'Cửa hàng không hoạt động', color: 'err' },
  TeamMismatch: { label: 'Khác team', color: 'err' },
  CurrencyMismatch: { label: 'Cần giá USD', color: 'warn' },
  MissingAspects: { label: 'Thiếu thuộc tính', color: 'warn' },
  NoCategory: { label: 'Chưa có danh mục', color: 'category-warn' },
} as const

function restoreTarget(accountId: string): ShopTarget {
  const target: ShopTarget = { priceMode: 'Product', priceValue: null, quantity: null, categoryId: '', ebayAccountId: accountId, itemLocation: '', merchantLocationKey: '', fulfillmentPolicyId: '', paymentPolicyId: '', returnPolicyId: '' }
  try {
    const saved = JSON.parse(localStorage.getItem(`bulkpush.target.${accountId}`) ?? 'null')
    for (const key of ['itemLocation', 'categoryId', ...TARGET_FIELDS.map(field => field.key)] as const) {
      if (typeof saved?.[key] === 'string') target[key] = saved[key]
    }
    if (['Product', 'Set', 'Percent', 'Delta'].includes(saved?.priceMode)) target.priceMode = saved.priceMode
    for (const key of ['priceValue', 'quantity'] as const) {
      if (typeof saved?.[key] === 'number' && Number.isFinite(saved[key])) target[key] = saved[key]
    }
  } catch { /* Dữ liệu cũ hoặc trình duyệt chặn lưu trữ không được làm hỏng bảng chọn shop. */ }
  return target
}

export function BulkPushPanel({ productIds: inputIds, productLabels = {}, productData = {}, stores, base, onClose }: {
  productIds: string[]
  productLabels?: Record<string, string>
  productData?: Record<string, ProductPricing>
  stores: EbayAccount[]
  base: string
  onClose: () => void
}) {
  const toast = useToast()
  const { user } = useAuth()
  const productIds = [...new Set(inputIds)]
  const [variantMode, setVariantMode] = useState<'none' | 'ai'>('none')
  const [categoryId, setCategoryId] = useState('')
  const [targets, setTargets] = useState<Record<string, ShopTarget>>({})
  const [search, setSearch] = useState('')
  const [assignee, setAssignee] = useState<string | null>(null)
  const [environment, setEnvironment] = useState('')
  const [team, setTeam] = useState('')
  const [hideInactive, setHideInactive] = useState(true)
  const [result, setResult] = useState<(BulkCreateListingsResponse & { shopIds: string[] }) | null>(null)
  const [checked, setChecked] = useState<{ key: string; items: PrecheckItem[] } | null>(null)
  const revision = useRef(0)
  const selected = Object.keys(targets).filter(id => stores.some(store => store.id === id))
  const selectionKey = JSON.stringify([productIds, selected, selected.map(id => stores.find(store => store.id === id)?.status), categoryId, selected.map(id => targets[id].categoryId)])
  /* oxlint-disable react/set-state-in-effect -- Đổi sản phẩm, trạng thái shop hoặc danh mục phải hủy cả kết quả cũ lẫn phản hồi đang chờ. */
  useEffect(() => {
    revision.current += 1
    setChecked(null)
  }, [selectionKey])
  /* oxlint-enable react/set-state-in-effect */
  const effectiveAssignee = assignee ?? (stores.some(store => store.assignedUsers.some(person => person.id === user?.id)) ? user?.id ?? '' : '')
  const people = [...new Map(stores.flatMap(store => store.assignedUsers).map(person => [person.id, person])).values()]
  const teams = [...new Map(stores.map(store => [store.teamId, store.teamName || 'Team chưa đặt tên'])).entries()]
  const filtered = stores.filter(store =>
    (!effectiveAssignee || store.assignedUsers.some(person => person.id === effectiveAssignee)) &&
    (!environment || store.environment === environment) &&
    (user?.role !== 'SystemAdmin' || !team || store.teamId === team) &&
    (!hideInactive || store.status === 'Active') &&
    (!search.trim() || [store.displayName, store.storeName, store.username].some(name => name?.toLocaleLowerCase('vi').includes(search.trim().toLocaleLowerCase('vi')))),
  )
  const pairs = productIds.length * selected.length
  const withinLimit = pairs > 0 && pairs <= 500
  const setups = useQueries({ queries: selected.map(id => ({ ...setupQuery(id), enabled: stores.find(store => store.id === id)?.status === 'Active' })) })
  const currentCheck = checked?.key === selectionKey ? checked : null
  const pairResults = new Map(currentCheck?.items.map(item => [JSON.stringify([item.productId, item.ebayAccountId]), item]))
  const complete = Boolean(currentCheck) && pairs > 0 && productIds.every(productId => selected.every(accountId => pairResults.has(JSON.stringify([productId, accountId]))))
  // Thiếu danh mục/thuộc tính chỉ ngăn đăng sau này; vẫn giữ các cặp này trong số nháp và payload tạo nháp.
  const candidateItems = [...pairResults.values()].filter(item => item.outcome === 'Ok' || item.outcome === 'CurrencyMismatch' || item.outcome === 'MissingAspects' || item.outcome === 'NoCategory')
  const okItems = candidateItems.filter(item => item.outcome !== 'CurrencyMismatch' || explicitUsdPrice(targets[item.ebayAccountId]))
  const unpricedItems = candidateItems.filter(item => item.outcome === 'CurrencyMismatch' && !explicitUsdPrice(targets[item.ebayAccountId]))
  const duplicates = [...pairResults.values()].filter(item => item.outcome === 'Duplicate').length
  const redItems = [...pairResults.values()].filter(item => item.outcome !== 'Duplicate' && !candidateItems.includes(item))
  // Một sản phẩm có thể thiếu thuộc tính ở nhiều shop, nhưng dòng nhắc chỉ đếm sản phẩm đó một lần.
  const missingAspectProducts = new Set(candidateItems.filter(item => item.outcome === 'MissingAspects').map(item => item.productId)).size
  const productLabel = (id: string) => productLabels[id] || `Sản phẩm ${productIds.indexOf(id) + 1}`

  function invalidateCheck() {
    revision.current += 1
    setChecked(null)
  }
  function updateCategory(next: string) {
    if (next !== categoryId) invalidateCheck()
    setCategoryId(next)
  }
  function toggleShop(store: EbayAccount) {
    invalidateCheck()
    setTargets(current => {
      const next = { ...current }
      if (next[store.id]) delete next[store.id]
      else next[store.id] = restoreTarget(store.id)
      return next
    })
  }
  function toggleFiltered() {
    invalidateCheck()
    const all = filtered.every(store => Boolean(targets[store.id]))
    setTargets(current => {
      const next = { ...current }
      for (const store of filtered) {
        if (all) delete next[store.id]
        else next[store.id] ??= restoreTarget(store.id)
      }
      return next
    })
  }
  function updateTarget(next: ShopTarget) {
    // Hủy ngay cả khi đổi danh mục rồi đổi lại, để phản hồi mạng cũ không làm bật nút tạo nháp.
    if (targets[next.ebayAccountId]?.categoryId !== next.categoryId) invalidateCheck()
    setTargets(current => current[next.ebayAccountId] ? { ...current, [next.ebayAccountId]: next } : current)
    try { localStorage.setItem(`bulkpush.target.${next.ebayAccountId}`, JSON.stringify(next)) }
    catch { /* Khi trình duyệt chặn lưu trữ, lựa chọn vẫn dùng được trong phiên đang mở. */ }
  }

  function applyPricingToAll(source: ShopTarget) {
    // Policy/location thuộc tài khoản eBay riêng nên chỉ sao chép các trường giá, số lượng và danh mục của L3.
    for (const id of selected) updateTarget({ ...targets[id], priceMode: source.priceMode, priceValue: source.priceValue, quantity: source.quantity, categoryId: source.categoryId })
    toast.show(`Đã áp dụng giá, số lượng và danh mục cho ${selected.length} cửa hàng.`)
  }

  const precheck = useMutation({
    mutationFn: async (snapshot: { key: string; revision: number; productIds: string[]; ebayAccountIds: string[]; categoryId: string; targets: Pick<ShopTarget, 'ebayAccountId' | 'categoryId'>[] }) => ({
      ...snapshot,
      items: await apiFetch<PrecheckItem[]>('/api/listings/precheck', { method: 'POST', body: JSON.stringify({ productIds: snapshot.productIds, ebayAccountIds: snapshot.ebayAccountIds, categoryId: snapshot.categoryId, marketplaceId: 'EBAY_US', targets: snapshot.targets }) }),
    }),
    onSuccess: response => {
      // Bỏ phản hồi cũ nếu người dùng đã đổi lựa chọn trong khi mạng đang trả kết quả.
      if (response.revision === revision.current) setChecked({ key: response.key, items: response.items })
    },
    onError: error => toast.show(error instanceof HttpError ? error.message : 'Không kiểm tra được cửa hàng. Vui lòng thử lại.', 'error'),
  })
  const push = useMutation({
    mutationFn: async () => {
      const shopIds = [...selected]
      const items: BulkCreateListingsResponse['items'] = (currentCheck?.items ?? []).filter(item => item.outcome === 'Duplicate').map(item => ({
        ...item, outcome: 'SkippedDuplicate', sku: productLabel(item.productId), message: 'SKU đã có listing trên cửa hàng này.',
      }))
      // API bulk nhận hình chữ nhật sản phẩm × shop; nhóm các shop cùng tập sản phẩm hợp lệ để bỏ đúng từng cặp trùng mà giữ hợp đồng cũ.
      const groups = new Map<string, { productIds: string[]; targets: ShopTarget[] }>()
      for (const shopId of shopIds) {
        // Cảnh báo tiền tệ không chặn cả đợt; backend trả lỗi riêng nếu shop đó chưa có giá Set.
        const eligible = productIds.filter(id => candidateItems.some(item => item.productId === id && item.ebayAccountId === shopId))
        if (!eligible.length) continue
        const key = JSON.stringify(eligible)
        const group = groups.get(key) ?? { productIds: eligible, targets: [] }
        // Bỏ giá trị không dùng để dữ liệu lưu cũ quá lớn không làm API từ chối cả nhóm ngay khi đọc JSON.
        group.targets.push({ ...targets[shopId], priceValue: targets[shopId].priceMode === 'Product' ? null : targets[shopId].priceValue })
        groups.set(key, group)
      }
      let stopped = false
      for (const group of groups.values()) {
        try {
          if (stopped) throw new Error('Chưa thực hiện vì lượt trước bị gián đoạn. Kiểm tra lại trước khi tạo tiếp.')
          const response = await apiFetch<BulkCreateListingsResponse>('/api/listings/bulk', {
            method: 'POST', body: JSON.stringify({ ...group, marketplaceId: 'EBAY_US', categoryId, variantMode }),
          })
          items.push(...response.items)
        } catch (error) {
          const message = stopped ? (error as Error).message : error instanceof HttpError ? error.message : 'Chưa xác nhận được kết quả do mất kết nối. Kiểm tra lại trước khi tạo tiếp.'
          stopped = true
          // Không gửi lại tự động khi mất phản hồi: lượt trước có thể đã tạo bản nháp thành công.
          items.push(...group.productIds.flatMap(productId => group.targets.map(target => ({ productId, ebayAccountId: target.ebayAccountId, sku: productLabel(productId), outcome: 'Error' as const, message }))))
        }
      }
      return { shopIds, items, created: items.filter(item => item.outcome === 'Created').length, skipped: items.filter(item => item.outcome === 'SkippedDuplicate').length, failed: items.filter(item => item.outcome === 'Error').length }
    },
    onSuccess: response => {
      setResult(response)
      invalidateCheck()
      toast.show(`Đã tạo ${response.created} bản nháp, bỏ qua ${response.skipped} trùng, lỗi ${response.failed}.`, response.failed ? 'error' : undefined)
    },
    onError: () => { invalidateCheck(); toast.show('Không tạo được bản nháp. Kiểm tra lại trước khi thử tiếp.', 'error') },
    retry: false,
  })
  const problems = selected.flatMap((shopId, index) => {
    const store = stores.find(row => row.id === shopId)!
    const setup = setups[index]
    const blocked = storeBlockReason(store)
    if (blocked) return [{ shopId, name: storeName(store), text: blocked, fix: true }]
    // Shop chỉ có cặp trùng sẽ không gửi đi nên không bắt điền lại chính sách của shop đó.
    if (complete && !candidateItems.some(item => item.ebayAccountId === shopId)) return []
    if (setup.isPending) return [{ shopId, name: storeName(store), text: 'Đang tải chính sách…', fix: false }]
    if (setup.isError) return [{ shopId, name: storeName(store), text: 'Không tải được chính sách từ eBay', fix: true }]
    if (targets[shopId].priceMode !== 'Product' && targets[shopId].priceValue !== null && !fitsDecimal(targets[shopId].priceValue!))
      return [{ shopId, name: storeName(store), text: 'Giá trị vượt giới hạn cho phép. Nhập số nhỏ hơn.', fix: false }]
    if (targets[shopId].quantity !== null && (!Number.isInteger(targets[shopId].quantity) || targets[shopId].quantity! < 0 || targets[shopId].quantity! > 2147483647))
      return [{ shopId, name: storeName(store), text: 'Số lượng phải là số nguyên từ 0 đến 2.147.483.647 hoặc để trống.', fix: false }]
    const missing = missingFields(targets[shopId], setup.data)
    return missing.length ? [{ shopId, name: storeName(store), text: `Thiếu hoặc không còn dùng được: ${missing.join(', ')}`, fix: false }] : []
  })
  const canCreate = withinLimit && complete && redItems.length === 0 && okItems.length > 0 && problems.length === 0 && !precheck.isPending && !push.isPending
  const hiddenSelected = selected.filter(id => !filtered.some(store => store.id === id))

  return (
    <div className="stack-form bulk-push-panel" aria-busy={push.isPending}>
      <div className="panel-head bulk-push-head">
        <div><span className="section-kicker">Chỉ tạo bản nháp · không tự đăng eBay</span><h2>Chọn cửa hàng để tạo listing nháp</h2></div>
        <button type="button" className="btn sm ghost" disabled={push.isPending} onClick={onClose}>Đóng</button>
      </div>
      <div className="listing-equation" aria-live="polite">
        <span><b>{productIds.length}</b> sản phẩm</span><strong aria-hidden="true">×</strong><span><b>{selected.length}</b> cửa hàng</span><strong aria-hidden="true">=</strong><span className="result"><b>{pairs}</b> cặp cần kiểm tra</span>
      </div>
      <div className="form-grid">
        <label>Danh mục eBay dùng chung, phải là danh mục lá (để trống nếu sản phẩm/mẫu đã có)
          <input disabled={push.isPending} value={categoryId} onChange={event => updateCategory(event.target.value)} placeholder="Ví dụ: 33559" />
        </label>
      </div>
      <label>Biến thể nội dung<AppSelect aria-label="Biến thể nội dung" value={variantMode} disabled={push.isPending} onChange={event => setVariantMode(event.target.value as 'none' | 'ai')}>
        <option value="none">Dùng nguyên nội dung sản phẩm</option>
        <option value="ai">AI sinh tiêu đề + mô tả khác nhau cho từng cửa hàng</option>
      </AppSelect></label>
      <CategorySuggest accountId={selected[0] ?? stores.find(store => store.status === 'Active')?.id} onPick={updateCategory} />
      <div className="bulk-shop-filters">
        <label>Tìm cửa hàng<input aria-label="Tìm cửa hàng" placeholder="Tên nội bộ, tên shop, tài khoản…" value={search} disabled={push.isPending} onChange={event => setSearch(event.target.value)} /></label>
        <label>Người phụ trách<AppSelect aria-label="Người phụ trách" value={effectiveAssignee} disabled={push.isPending} onChange={event => setAssignee(event.target.value)}>
          <option value="">Tất cả người phụ trách</option>
          {people.map(person => <option key={person.id} value={person.id}>{person.id === user?.id ? `Tôi · ${person.displayName}` : person.displayName}</option>)}
        </AppSelect></label>
        <label>Môi trường<AppSelect aria-label="Môi trường" value={environment} disabled={push.isPending} onChange={event => setEnvironment(event.target.value)}>
          <option value="">Tất cả môi trường</option><option value="Sandbox">Sandbox</option><option value="Production">Production</option>
        </AppSelect></label>
        {user?.role === 'SystemAdmin' ? <label>Team<AppSelect aria-label="Team" value={team} disabled={push.isPending} onChange={event => setTeam(event.target.value)}>
          <option value="">Tất cả team</option>{teams.map(([id, name]) => <option key={id} value={id}>{name}</option>)}
        </AppSelect></label> : null}
        <label className="bulk-shop-active"><input type="checkbox" checked={hideInactive} disabled={push.isPending} onChange={event => setHideInactive(event.target.checked)} />Ẩn shop không Active</label>
      </div>
      {hiddenSelected.length ? <div className="bulk-hidden-selected" role="status">
        <span>{hiddenSelected.length} cửa hàng đã chọn đang ẩn bởi bộ lọc:</span>
        {hiddenSelected.map(id => <button type="button" className="btn sm ghost" key={id} disabled={push.isPending} onClick={() => toggleShop(stores.find(store => store.id === id)!)}>Bỏ chọn {storeName(stores.find(store => store.id === id)!)}</button>)}
        <button type="button" className="btn sm ghost" disabled={push.isPending} onClick={() => { setSearch(''); setAssignee(''); setEnvironment(''); setTeam(''); setHideInactive(false) }}>Hiện tất cả cửa hàng</button>
      </div> : null}
      {selected.map((shopId, index) => <ShopTargetDefaults key={shopId} setup={setups[index].data} target={targets[shopId]} onChange={updateTarget} />)}
      <DataTable caption="Chọn cửa hàng tạo bản nháp" rows={filtered} columns={[
        { key: 'select', header: <input type="checkbox" aria-label="Chọn tất cả đang lọc" disabled={push.isPending || filtered.length === 0} checked={filtered.length > 0 && filtered.every(store => Boolean(targets[store.id]))} onChange={toggleFiltered} /> },
        { key: 'name', label: 'Tên nội bộ', sort: storeName },
        { key: 'environment', label: 'Môi trường' },
        { key: 'status', label: 'Trạng thái' },
        { key: 'people', label: 'Người phụ trách' },
        { key: 'listings', label: 'Listing đang có', sort: store => store.listingCount, align: 'right' },
        { key: 'orders', label: 'Đơn 30 ngày', sort: store => store.orderCount30d, align: 'right' },
        { key: 'check', label: 'Kết quả precheck' },
      ]} renderRow={store => <Fragment key={store.id}>
        <tr className={targets[store.id] ? 'is-selected' : undefined}>
          <td><input type="checkbox" aria-label={`Chọn ${storeName(store)}`} checked={Boolean(targets[store.id])} disabled={push.isPending} onChange={() => toggleShop(store)} /></td>
          <td><strong>{storeName(store)}</strong><small className="cell-sub">{store.storeName || store.username || 'Chưa có tên shop'}</small>{store.storeName && store.username ? <small className="cell-sub">{store.username}</small> : null}</td>
          <td><span className={`pill ${store.environment === 'Production' ? 'err' : 'mute'}`}>{store.environment}</span></td>
          <td><span className={`pill ${store.status === 'Active' ? 'ok' : 'err'}`}>{storeBlockReason(store) || 'Active'}</span><small className="cell-sub">Hết hạn: {new Date(store.accessTokenExpiresAt).toLocaleDateString('vi-VN')}</small></td>
          <td>{store.assignedUsers.slice(0, 2).map(person => <span className="cell-sub" key={person.id}>{person.displayName}</span>)}{store.assignedUsers.length > 2 ? <span title={store.assignedUsers.slice(2).map(person => person.displayName).join(', ')}>+{store.assignedUsers.length - 2}</span> : null}{store.assignedUsers.length === 0 ? <span className="muted">Chưa giao</span> : null}</td>
          <td className="align-r">{store.listingCount ?? '—'}</td><td className="align-r">{store.orderCount30d ?? '—'}</td>
          <td><div className="bulk-pair-results">{targets[store.id] ? productIds.map(productId => {
            const item = pairResults.get(JSON.stringify([productId, store.id]))
            // Vẫn cho tạo Draft khi taxonomy gián đoạn, nhưng không báo xanh như đã kiểm tra đầy đủ thuộc tính.
            const state = item?.outcome === 'CurrencyMismatch' && explicitUsdPrice(targets[store.id]) ? { label: 'Đã đặt giá USD', color: 'warn' } : item?.outcome === 'Ok' && item.warnings?.length ? { label: 'Cần kiểm tra thuộc tính', color: 'warn' } : item ? OUTCOMES[item.outcome] : undefined
            const tooltip = [item?.outcome === 'MissingAspects' ? item.missingAspects?.slice(0, 5).join(', ') : undefined, ...(item?.warnings ?? [])].filter(Boolean).join('\n') || undefined
            return <div className="bulk-pair" key={productId}><span title={productLabel(productId)}>{productLabel(productId)}</span><span className={`pill ${state?.color ?? 'mute'}`} title={tooltip}>{state?.label ?? 'Chưa kiểm tra'}</span></div>
          }) : <span className="muted">Chưa chọn</span>}</div></td>
        </tr>
        {targets[store.id] && store.status === 'Active' ? <tr><td colSpan={8}><ShopTargetRow store={store} target={targets[store.id]} firstProduct={productData[productIds[0]]} disabled={push.isPending} onChange={updateTarget} onApplyAll={() => applyPricingToAll(targets[store.id])} /></td></tr> : null}
      </Fragment>} />
      {filtered.length === 0 ? <p className="muted">Không có cửa hàng phù hợp bộ lọc.</p> : null}
      {problems.length ? <ul className="bulk-missing" role="status">{problems.map(problem => <li key={problem.shopId}><strong>{problem.name}</strong><span>{problem.text}</span>{problem.fix ? <Link to="/ebay-accounts">Mở Quản lý cửa hàng</Link> : null}</li>)}</ul> : null}
      {missingAspectProducts > 0 ? <p className="bulk-aspect-warning" role="status">{missingAspectProducts} sản phẩm còn thiếu thuộc tính bắt buộc — sẽ không đăng được cho tới khi bổ sung</p> : null}
      <div className="inline-form">
        <button type="button" className="btn" disabled={!withinLimit || precheck.isPending || push.isPending} onClick={() => {
          invalidateCheck()
          // Chỉ gửi danh mục cần kiểm tra; giá/SL đang nhập không được làm lỗi precheck hoặc đổi luồng CurrencyMismatch.
          precheck.mutate({ key: selectionKey, revision: revision.current, productIds, ebayAccountIds: selected, categoryId, targets: selected.map(id => ({ ebayAccountId: id, categoryId: targets[id].categoryId })) })
        }}>{precheck.isPending ? 'Đang kiểm tra…' : `Kiểm tra ${productIds.length} × ${selected.length}`}</button>
        <button type="button" className="btn accent" disabled={!canCreate} onClick={() => { if (canCreate) push.mutate() }}>{push.isPending ? 'Đang tạo…' : `Tạo ${okItems.length} bản nháp`}</button>
      </div>
      <p className="fine-print" role="status" aria-live="polite">{pairs > 500 ? 'Tối đa 500 cặp sản phẩm × cửa hàng. Giảm số lựa chọn để kiểm tra.' : currentCheck && !complete ? 'Kiểm tra không trả đủ các cặp đã chọn. Tải lại danh sách cửa hàng và kiểm tra lại.' : redItems.length ? `Có ${redItems.length} cặp lỗi đỏ. Xử lý sản phẩm hoặc bỏ chọn cửa hàng bị lỗi trước khi tạo.` : complete ? `${okItems.length} cặp sẵn sàng; ${duplicates} cặp trùng sẽ tự bỏ qua.${unpricedItems.length ? ` ${unpricedItems.length} cặp cần đặt giá USD; sẽ báo lỗi riêng nếu tiếp tục.` : ''}` : 'Bấm Kiểm tra để biết cặp nào sẵn sàng, trùng SKU hoặc cần xử lý.'}</p>
      {result ? <>
        <Link className="tlink" to={`${base}/listings?${new URLSearchParams({ shopId: result.shopIds.join(',') })}`}>Mở trang Listing</Link>
        <div className="tbl-wrap bulk-result"><table className="tbl2 tbl--fluid">
          <caption className="sr-only">Kết quả tạo listing nháp theo từng cặp sản phẩm × cửa hàng</caption>
          <thead><tr><th scope="col">SKU</th><th scope="col">Cửa hàng</th><th scope="col">Giá</th><th scope="col">SL</th><th scope="col">Danh mục</th><th scope="col">Tiêu đề biến thể</th><th scope="col">Kết quả</th><th scope="col"><span className="sr-only">Mở</span></th></tr></thead>
          <tbody>{result.items.map((item, index) => <tr key={`${item.productId}-${item.ebayAccountId}-${index}`}>
            <td className="id-cell">{item.sku || productLabel(item.productId)}</td><td>{item.storeName || storeName(stores.find(store => store.id === item.ebayAccountId) ?? { displayName: 'Cửa hàng đã chọn' } as EbayAccount)}</td>
            <td>{item.price != null && item.currency ? <>{formatMoney(item.price, item.currency)}<small className="cell-sub">{item.currency}</small></> : '—'}</td>
            <td>{item.quantity ?? '—'}</td><td>{item.categoryId || '—'}</td>
            <td>{item.variantTitle || 'Dùng nội dung sản phẩm'}{item.variantSource ? <small className="cell-sub">{item.variantSource === 'ai' ? 'AI' : 'Heuristic'}</small> : null}{item.variantWarning ? <small className="cell-sub danger-text">{item.variantWarning}</small> : null}</td>
            <td>{item.outcome === 'Created' ? <span className="pill ok">Đã tạo bản nháp</span> : item.outcome === 'SkippedDuplicate' ? <span className="pill mute">Bỏ qua — đã tồn tại</span> : <><span className="pill err">Lỗi</span><small className="cell-sub danger-text">{item.message}</small></>}</td>
            <td>{item.listingId ? <Link className="tlink" to={`${base}/listings/${item.listingId}`}>Mở bản nháp</Link> : null}</td>
          </tr>)}</tbody>
        </table></div>
      </> : null}
    </div>
  )
}
