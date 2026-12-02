import { useEffect } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Link } from 'react-router-dom'
import { apiFetch } from '../api/client'
import { Badge, Card, CardSection, DataTable, ErrorBanner } from '../ui'
import type { BulkJob, BulkJobItem } from '../types'

const kindLabels = { SuggestCategory: 'Gợi ý danh mục', MapAspects: 'Ghép thuộc tính', Reprocess: 'Xử lý lại ảnh/AI' }
const statusLabels = { Queued: 'Đang chờ', Running: 'Đang xử lý', Done: 'Đã hoàn tất', Failed: 'Đã dừng do lỗi' }
const outcomes = { Changed: 'Đã cập nhật', Skipped: 'Bỏ qua', NeedsManual: 'Cần chọn tay', Failed: 'Lỗi' }

export function BulkJobProgress({ jobId, base }: { jobId: string; base: string }) {
  const client = useQueryClient()
  const query = useQuery({
    queryKey: ['product-bulk-job', jobId],
    queryFn: () => apiFetch<BulkJob>(`/api/products/bulk/jobs/${jobId}`),
    refetchInterval: query => query.state.data?.status === 'Done' || query.state.data?.status === 'Failed' ? false : 2000,
  })
  const job = query.data
  const finished = job?.status === 'Done' || job?.status === 'Failed'
  useEffect(() => {
    if (finished) {
      void client.invalidateQueries({ queryKey: ['products'] })
      void client.invalidateQueries({ queryKey: ['product-bulk-recent'] })
    }
  }, [finished, jobId, client])
  return <Card>
    <CardSection>
      <h2>{job ? kindLabels[job.kind] : 'Tiến độ xử lý hàng loạt'}</h2>
      {query.isLoading ? <p role="status">Đang tải tiến độ…</p> : null}
      {query.isError ? <ErrorBanner message="Không tải được tiến độ. Đợt xử lý có thể vẫn đang chạy." onRetry={() => void query.refetch()} /> : null}
      {job ? <>
        <p role="status">{statusLabels[job.status]} · {job.processed}/{job.total} sản phẩm · {job.requestedByName}</p>
        <progress className="bulk-job-progress" aria-label="Tiến độ xử lý" value={job.processed} max={Math.max(1, job.total)} />
        <p>Đã cập nhật {job.changed} · Bỏ qua {job.skipped} · Cần chọn tay {job.needsManual} · Lỗi {job.failed}</p>
        {job.error ? <p role="alert">{job.error}</p> : null}
        {job.items.length > 0 ? <DataTable<BulkJobItem> caption="Kết quả xử lý hàng loạt" rows={job.items} columns={[
          { key: 'sku', label: 'SKU' }, { key: 'before', label: 'Trước' }, { key: 'after', label: 'Sau' },
          { key: 'outcome', label: 'Kết quả' }, { key: 'message', label: 'Chi tiết' },
        ]} renderRow={item => <tr key={item.productId}>
          <td>{item.sku || 'Chưa có SKU'}</td><td>{item.before ?? '·'}</td><td>{item.after ?? '·'}</td>
          <td><Badge tone={item.outcome === 'Changed' ? 'success' : item.outcome === 'Failed' ? 'critical' : item.outcome === 'NeedsManual' ? 'warning' : 'default'}>{outcomes[item.outcome]}</Badge></td>
          <td>{item.message}{item.outcome === 'NeedsManual' || item.outcome === 'Failed' ? <Link className="cell-sub" to={`${base}/products/${item.productId}`}>Mở sản phẩm</Link> : null}</td>
        </tr>} /> : null}
      </> : null}
    </CardSection>
  </Card>
}
