export type CsvVariant = {
  sku: string | null
  size: string | null
  color: string | null
  extra: Record<string, string> | null
  price: number | null
  compareAt: number | null
  currency: string | null
  inStock: boolean | null
  stockQty: number | null
  upc: string | null
  image: string | null
}

export type AiSuggestions = {
  titles: string[]
  description: string
  aspects: { name: string; value: string; source: 'stated' | 'inferred' }[]
  at: number
  categoryId: string | null
}

export type CsvEdits = {
  title?: string
  brand?: string
  department?: string
  material?: string
  description?: string
  categoryId?: string
  categoryName?: string
  categorySource?: string
  images?: string[]
  aspects?: Record<string, string>
  requiredAspects?: string[]
  skippedVariants?: string[]
  sizeMap?: Record<string, string>
  colorMap?: Record<string, string>
  priceMap?: Record<string, string>
  ai?: AiSuggestions
}

export type CsvProduct = {
  id: string
  site: string | null
  url: string | null
  productId: string | null
  crawledAt: string | null
  brand: string | null
  title: string | null
  breadcrumb: string[]
  department: string | null
  description: string | null
  attributes: { material: string | null; fit: string | null; care: string | null; origin: string | null; dimensions: string | null }
  images: string[]
  variants: CsvVariant[]
  flags: { personalized: boolean; madeToOrder: boolean; finalSale: boolean; priceEstimated: boolean }
  shippingNote: string | null
  returnNote: string | null
  excluded: boolean
  excludeReason: string | null
  edits: CsvEdits
}

export type AspectDef = {
  name: string
  required: boolean
  usage?: string
  mode: string
  variation?: boolean
  values: string[]
  sizesByType?: Record<string, string[]>
}

export type CatalogCategory = { id: string; path: string; aspects: AspectDef[] }

export type CsvCatalog = {
  templates: string[]
  headers: string[]
  categories: Record<string, CatalogCategory>
  policies: { shipping: string[]; returns: string[]; payment: string[] } | null
}

export type CatalogFragment = Omit<CsvCatalog, 'templates'> & { name: string }

export type CsvConfig = Record<string, unknown> & { catalog?: CsvCatalog | null }

export type CsvView = {
  title: string | null
  titleCut: boolean
  brand: string | null
  department: string | null
  material: string | null
  description: string | null
  categoryId: string | null
  categoryName: string | null
  aspectDefs: AspectDef[] | null
  images: string[]
  skippedVariants: string[]
  categorySource: string | null
  aspects: Record<string, string>
  requiredAspects: string[]
}

export type CsvIssue = { level: 'error' | 'warn'; code: string; text: string }
export type CsvStatus = 'ready' | 'warn' | 'error' | 'excluded'
export type CategoryOption = { categoryId: string; categoryName: string; label: string }

export type CsvExport = {
  headers: string[]
  files: string[]
  map: unknown[]
  preview: string[][]
  rowCount: number
  listingCount: number
  duplicates: string[]
}

declare const Core: {
  TITLE_MAX: number
  PHOTO_MAX: number
  DEFAULT_CONFIG: CsvConfig
  CONFIG_FIELDS: [string, string][]
  parseImport(content: string, filename: string): {
    products: CsvProduct[]
    siteErrors: { site: string; error: string; at: string | null }[]
    error: string | null
    mergedDuplicates: number
  }
  mergeCatalog(current: CsvCatalog | null | undefined, fragment: CatalogFragment): { catalog?: CsvCatalog; error?: string }
  catalogCategory(cfg: CsvConfig, id: string): CatalogCategory | null
  catalogCategories(cfg: CsvConfig): CategoryOption[]
  categoryLabel(path: string | null): string
  suggestFromCatalog(p: CsvProduct, cfg: CsvConfig): { categoryId: string; categoryName: string } | null
  editsForCategory(p: CsvProduct, category: { categoryId: string; categoryName: string }, defs: AspectDef[], source: string): CsvEdits
  configIssues(cfg: CsvConfig): { key: string; text: string }[]
  resolve(p: CsvProduct, cfg: CsvConfig): CsvView
  validate(p: CsvProduct, cfg: CsvConfig): CsvIssue[]
  statusOf(p: CsvProduct, issues: CsvIssue[]): CsvStatus
  sellableVariants(p: CsvProduct, v: CsvView): CsvVariant[]
  variantKey(v: CsvVariant): string
  aspectDef(v: CsvView, name: string): AspectDef | null
  aspectValue(p: CsvProduct, v: CsvView, name: string): string | null
  isVariationAspect(name: string): boolean
  isFieldAspect(name: string): boolean
  allowedSizes(p: CsvProduct, v: CsvView): string[] | null
  ebaySize(p: CsvProduct, v: CsvView, raw: string | null): string | null
  ebayColor(p: CsvProduct, raw: string | null): string | null
  variantSellPrice(p: CsvProduct, x: CsvVariant, cfg: CsvConfig): string | null
  buildExport(products: CsvProduct[], cfg: CsvConfig): CsvExport
  buildSkuMapCsv(map: unknown[]): string
}

export default Core
