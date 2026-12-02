import type { CatalogFragment } from './core'

declare const TemplateReader: {
  readTemplate(buffer: ArrayBuffer, filename: string): Promise<{ fragment?: CatalogFragment; error?: string }>
}

export default TemplateReader
