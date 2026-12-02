/** AI Studio (AI1): title 3 phương án + mô tả. Khớp DTO của /api/ai-studio. */

export type AiKeyword = { keyword: string; score: number | null; heat: string }
export type AiTitleOption = { title: string; length: number; angle: string | null; keywordsUsed: string[]; keywordsMissing: string[] }
export type AiTitles = { options: AiTitleOption[]; keywords: AiKeyword[]; warnings: string[]; provider: string; model: string; at: string }
export type AiSpec = { name: string; value: string }
export type AiDescriptionDraft = {
  intro: string; features: string[]; package: string[]; specs: AiSpec[]; html: string; warnings: string[]; provider: string; model: string; at: string
}
export type AiStudioRow = { id: string; sku: string; title: string; imageUrl: string | null; hasTitleOptions: boolean; hasDescriptionDraft: boolean; aiAppliedAt: string | null; updatedAt: string }
export type AiStudioRowPage = { items: AiStudioRow[]; total: number; page: number; pageSize: number }
export type AiStudioProduct = {
  id: string; sku: string; title: string; description: string | null; images: string[]; sourceTitle: string | null; sourceUrl: string | null
  specs: AiSpec[]; hasUserEdits: boolean; aiAppliedAt: string | null; titles: AiTitles | null; descriptionDraft: AiDescriptionDraft | null
  photos?: AiStudioPhoto[] | null
}
/** Ảnh sản phẩm; processing "Mockup" = ảnh chính AI Studio dựng (lưu VPS). */
export type AiStudioPhoto = { id: string; url: string; processing: string; sortOrder: number }
export type AiProvider = {
  id: string; label: string; hasKey: boolean; defaultModel: string; keyCommand: string
  /** "app" = dán trong Cài đặt AI, "env" = .env máy chủ. Khóa không bao giờ trả về trình duyệt. */
  keySource: 'app' | 'env' | null; keySavedAt: string | null; canSaveKey: boolean
}
export type SaveAiKeyResult = { settings: AiStudioSettings; check: 'valid' | 'unchecked' }
export type AiStudioSettings = { provider: string; model: string | null; effectiveModel: string; dailyLimit: number; usedToday: number; providers: AiProvider[]; canManage: boolean }

export type AiStudioFilter = 'all' | 'todo' | 'drafts' | 'applied'

export const TITLE_MAX = 80

/** Mỗi dòng một ý, bỏ dòng trống. */
export const toLines = (text: string) => text.split('\n').map((line) => line.trim()).filter(Boolean)

/** Lô AI Studio làm hàng loạt (AI viết title + mô tả chạy nền). */
export type AiBatchItem = { productId: string; title: string; status: 'Queued' | 'Done' | 'Failed'; error: string | null }
export type AiBatch = {
  id: string; status: 'Queued' | 'Running' | 'Done' | 'Canceled'; total: number; done: number; failed: number; titles: boolean; descriptions: boolean
  createdAt: string; finishedAt: string | null; items: AiBatchItem[]
}
export type BulkApplyResult = { applied: number; errors: { productId: string; message: string }[] }
export const MAX_BULK = 50
