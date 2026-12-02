import type { Product } from '../../types'

export type ProductCatalogFilters = {
  search: string
  podKinds: string[]
  enrichment: string
  sources: string[]
}

export function filterProducts(products: Product[], filters: ProductCatalogFilters): Product[] {
  const needle = filters.search.trim().toLocaleLowerCase('vi')
  const selectedSources = new Set(filters.sources.map((source) => source.toLocaleLowerCase('vi')))

  return products.filter((product) => {
    if (filters.podKinds.length > 0 && !filters.podKinds.includes(product.podKind ?? '')) return false
    if (filters.enrichment && product.enrichmentStatus !== filters.enrichment) return false
    if (selectedSources.size > 0 && (!product.source || !selectedSources.has(product.source.toLocaleLowerCase('vi')))) return false
    if (!needle) return true

    return `${product.title} ${product.sku} ${product.source ?? ''}`.toLocaleLowerCase('vi').includes(needle)
  })
}

export function productSourceOptions(products: Product[]): string[] {
  return [...new Set(products.map((product) => product.source?.trim()).filter((source): source is string => Boolean(source)))]
    .sort((left, right) => left.localeCompare(right, 'vi', { sensitivity: 'base' }))
}
