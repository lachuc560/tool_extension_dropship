import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { apiFetch } from '../api/client'
import { useAuth } from '../auth/AuthContext'
import { AppSelect } from '../components/AppSelect'
import { ConfigStep } from '../features/ebayCsv/ConfigStep'
import { ExportStep } from '../features/ebayCsv/ExportStep'
import { ImportStep } from '../features/ebayCsv/ImportStep'
import { ReviewStep } from '../features/ebayCsv/ReviewStep'
import Core from '../features/ebayCsv/core'
import { errorText, useEbayCsv } from '../features/ebayCsv/useEbayCsv'
import '../features/ebayCsv/ebayCsv.css'
import type { Team } from '../types'
import { Banner, Button, Card, CardSection, EmptyState, ErrorBanner, Page, PageHeader, SkeletonRows, Tabs } from '../ui'

type Step = 'import' | 'config' | 'review' | 'export'

/** Xuất CSV eBay: nhập dữ liệu crawl, cấu hình, duyệt và sửa từng sản phẩm, tải file để upload ở Seller Hub. */
export function EbayCsvPage() {
  const { user } = useAuth()
  const isSystemAdmin = user?.role === 'SystemAdmin'
  const teams = useQuery({ queryKey: ['teams'], queryFn: () => apiFetch<Team[]>('/api/teams'), enabled: isSystemAdmin })
  const [pickedTeam, setPickedTeam] = useState<string | null>(null)
  const teamId = pickedTeam ?? user?.teamId ?? (isSystemAdmin ? teams.data?.[0]?.id ?? null : null)

  const [ownerId, setOwnerId] = useState<string | null>(null)
  const canSelectOwner = !!user && user.role !== 'Employee'
  const owners = useQuery({
    queryKey: ['ebay-csv', 'owners', user?.id, teamId],
    queryFn: () => apiFetch<{ id: string; displayName: string }[]>('/api/ebay-csv/owners?teamId=' + teamId),
    enabled: !!teamId && canSelectOwner,
  })
  const selectedOwner = canSelectOwner ? ownerId : user?.id ?? null

  return (
    <Page width="full" className="csv-page">
      <PageHeader
        title="Xuất CSV eBay"
        subtitle="Biến dữ liệu crawl thành file upload lên Seller Hub. Không đăng gì lên eBay cho đến khi bạn tự upload file."
        secondaryActions={<>
          {isSystemAdmin && teams.data?.length ? (
          <AppSelect aria-label="Team" value={teamId} onValueChange={(id) => { setPickedTeam(id); setOwnerId(null) }} options={teams.data.map((team) => ({ value: team.id, label: team.name }))} />
          ) : null}
          {canSelectOwner && teamId ? <AppSelect aria-label="Dữ liệu CSV của tài khoản" value={ownerId ?? 'legacy'}
            onValueChange={(id) => setOwnerId(id === 'legacy' ? null : id)}
            options={[{ value: 'legacy', label: 'Dữ liệu team chưa gán' }, ...(owners.data ?? []).map((u) => ({ value: u.id, label: u.displayName }))]} /> : null}
        </>}
      />
      {teamId ? <Workspace key={[user?.id, teamId, selectedOwner].join('/')} ownerId={selectedOwner} teamId={teamId} canEdit={user?.role !== 'Accountant'} /> : (
        <Card><CardSection><EmptyState title="Chưa có team" description="Tài khoản cần thuộc một team để dùng tính năng này." /></CardSection></Card>
      )}
    </Page>
  )
}

function Workspace({ teamId, ownerId, canEdit }: { teamId: string; ownerId: string | null; canEdit: boolean }) {
  const csv = useEbayCsv(teamId, ownerId)
  const [step, setStep] = useState<Step>('import')
  const [reviewErrorsOnly, setReviewErrorsOnly] = useState(false)

  if (csv.loading) return <Card><CardSection><SkeletonRows rows={6} /></CardSection></Card>
  if (csv.loadError) return <ErrorBanner message={errorText(csv.loadError, 'Không tải được dữ liệu CSV.')} />

  const errorCount = csv.analysed.filter((x) => x.status === 'error').length
  const passCount = csv.analysed.filter((x) => x.status === 'ready' || x.status === 'warn').length
  const configCount = Core.configIssues(csv.cfg).length

  return (
    <div className="csv-stack">
      <div className="csv-steps">
        <Tabs<Step>
          ariaLabel="Các bước xuất CSV"
          variant="segmented"
          value={step}
          onChange={setStep}
          items={[
            { id: 'import', label: '1. Nhập', count: csv.products.length },
            { id: 'config', label: '2. Cấu hình', count: configCount || undefined, tone: configCount ? 'warning' : 'default' },
            { id: 'review', label: '3. Duyệt', count: errorCount || undefined, tone: errorCount ? 'critical' : 'default' },
            { id: 'export', label: '4. Xuất', count: passCount },
          ]}
        />
        <span className="csv-hint" role="status">
          {csv.saveState === 'saving' ? 'Đang lưu...' : csv.saveState === 'error' ? null : csv.products.length ? 'Đã lưu' : null}
        </span>
      </div>

      {!canEdit ? <Banner tone="info">Vai trò Kế toán chỉ xem, không sửa được dữ liệu.</Banner> : null}
      {csv.saveState === 'error' ? (
        <Banner tone="critical" title="Chưa lưu được phần vừa sửa" action={<Button size="sm" onClick={() => void csv.retrySave()}>Thử lại</Button>}>
          Kiểm tra kết nối rồi bấm Thử lại. Đừng đóng trang kẻo mất phần chưa lưu.
        </Banner>
      ) : null}
      {csv.conflicts > 0 ? (
        <Banner tone="warning" title={`${csv.conflicts} sản phẩm vừa được người khác sửa`} action={<Button size="sm" onClick={() => void csv.reload()}>Tải bản mới</Button>}>
          Phần bạn sửa trên các sản phẩm này chưa được lưu. Tải bản mới rồi sửa lại.
        </Banner>
      ) : null}

      {step === 'import' ? <ImportStep csv={csv} canEdit={canEdit} onNext={() => setStep('config')} /> : null}
      {step === 'config' ? <ConfigStep csv={csv} canEdit={canEdit} onNext={() => setStep('review')} /> : null}
      {step === 'review' ? <ReviewStep csv={csv} canEdit={canEdit} initialStatus={reviewErrorsOnly ? 'error' : 'all'} /> : null}
      {step === 'export' ? <ExportStep csv={csv} onConfig={() => setStep('config')} onShowErrors={() => { setReviewErrorsOnly(true); setStep('review') }} /> : null}
    </div>
  )
}
