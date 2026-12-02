import { useMemo, useState } from 'react'
import type { AlertChannel, AlertRule, AlertRuleOptions } from '../types'
import { AppSelect } from './AppSelect'
import { Drawer } from './Drawer'
import { Icon } from './Icon'
import './AlertRuleEditor.css'

export type AlertRuleInput = {
  teamId?: string
  eventKey: string
  thresholdHours?: number | null
  thresholdCount?: number | null
  channel: AlertChannel
  template: string
  isActive: boolean
}

export function AlertRuleEditor({
  rule,
  options,
  teamId,
  saving,
  error,
  onClose,
  onSave,
}: {
  rule?: AlertRule | null
  options: AlertRuleOptions
  teamId?: string
  saving: boolean
  error?: string
  onClose: () => void
  onSave: (input: AlertRuleInput) => void
}) {
  const firstEvent = options.events[0]
  const initialEvent = options.events.find((item) => item.key === rule?.eventKey) ?? firstEvent
  const [eventKey, setEventKey] = useState(initialEvent?.key ?? '')
  const [channel, setChannel] = useState<AlertChannel>(rule?.channel ?? 'InApp')
  const [threshold, setThreshold] = useState(String(rule?.thresholdHours ?? rule?.thresholdCount ?? initialEvent?.defaultThreshold ?? ''))
  const [template, setTemplate] = useState(rule?.template ?? initialEvent?.defaultTemplate ?? '')
  const [isActive, setIsActive] = useState(rule?.isActive ?? true)
  const dirty = eventKey !== (initialEvent?.key ?? '') || channel !== (rule?.channel ?? 'InApp')
    || threshold !== String(rule?.thresholdHours ?? rule?.thresholdCount ?? initialEvent?.defaultThreshold ?? '')
    || template !== (rule?.template ?? initialEvent?.defaultTemplate ?? '') || isActive !== (rule?.isActive ?? true)
  const selectedEvent = useMemo(
    () => options.events.find((item) => item.key === eventKey) ?? firstEvent,
    [eventKey, options.events, firstEvent],
  )

  if (!selectedEvent) return null

  function changeEvent(nextKey: string) {
    const nextEvent = options.events.find((item) => item.key === nextKey)
    setEventKey(nextKey)
    setThreshold(String(nextEvent?.defaultThreshold ?? ''))
    setTemplate(nextEvent?.defaultTemplate ?? '')
  }

  function submit(event: React.FormEvent) {
    event.preventDefault()
    const parsedThreshold = threshold ? Number(threshold) : null
    onSave({
      teamId,
      eventKey,
      channel,
      thresholdHours: selectedEvent.thresholdKind === 'Hours' ? parsedThreshold : null,
      thresholdCount: selectedEvent.thresholdKind === 'Count' ? parsedThreshold : null,
      template,
      isActive,
    })
  }

  return (
    <Drawer
      open
      onClose={onClose}
      className="alert-rule-editor"
      kicker="Quy tắc cảnh báo"
      title={rule ? 'Chỉnh sửa quy tắc' : 'Tạo quy tắc mới'}
      description="Cấu hình sự kiện và ngưỡng để hiện thông báo trên website."
      closeLabel="Đóng trình chỉnh sửa"
      dirty={dirty}
      busy={saving}
    >
      {({ requestClose }) => (
        <form className="alert-rule-form" onSubmit={submit}>
          {error ? <div className="banner error"><Icon name="alert" size={16} /><span>{error}</span></div> : null}
          <label>
            Sự kiện
            <AppSelect value={eventKey} onChange={(event) => changeEvent(event.target.value)}>
              {options.events.map((item) => <option key={item.key} value={item.key}>{item.label}</option>)}
            </AppSelect>
            <small>{selectedEvent.description}</small>
          </label>

          {selectedEvent.thresholdKind !== 'None' ? (
            <label>
              {selectedEvent.thresholdKind === 'Hours' ? 'Ngưỡng thời gian (giờ)' : 'Ngưỡng số lượng'}
              <input
                type="number"
                min="1"
                max={selectedEvent.thresholdKind === 'Hours' ? 8760 : 10000}
                required
                value={threshold}
                onChange={(event) => setThreshold(event.target.value)}
              />
              <small>{selectedEvent.thresholdKind === 'Hours' ? 'Thông báo khi sự kiện chạm số giờ này.' : 'Thông báo khi số lỗi đạt ngưỡng trong cùng một đợt.'}</small>
            </label>
          ) : null}

          <fieldset className="channel-fieldset">
            <legend>Kênh nhận cảnh báo</legend>
            <div className="channel-choice-grid">
              {options.channels.map((item) => (
                <label key={item.key} className={`channel-choice channel-${item.key.toLowerCase()}${channel === item.key ? ' selected' : ''}`}>
                  <input type="radio" name="channel" value={item.key} checked={channel === item.key} onChange={() => setChannel(item.key)} />
                  <span><strong>{item.label}</strong><small>{item.description}</small></span>
                </label>
              ))}
            </div>
          </fieldset>

          <label>
            Mẫu nội dung
            <textarea rows={7} maxLength={4000} value={template} onChange={(event) => setTemplate(event.target.value)} />
            <small>Dùng biến như <code>{'{{order_id}}'}</code>, <code>{'{{shop_name}}'}</code>, <code>{'{{url}}'}</code>. Hệ thống chỉ lưu mẫu, không hiển thị khóa bí mật.</small>
          </label>

          <label className="check-row alert-active-check">
            <input type="checkbox" checked={isActive} onChange={(event) => setIsActive(event.target.checked)} />
            <span><strong>Bật quy tắc sau khi lưu</strong><small>Có thể tạm dừng nhanh từ danh sách.</small></span>
          </label>

          <div className="drawer-actions">
            <button type="button" className="btn ghost" disabled={saving} onClick={requestClose}>Hủy</button>
            <button type="submit" className="btn accent" disabled={saving || !teamId}>{saving ? 'Đang lưu…' : 'Lưu quy tắc'}</button>
          </div>
        </form>
      )}
    </Drawer>
  )
}
