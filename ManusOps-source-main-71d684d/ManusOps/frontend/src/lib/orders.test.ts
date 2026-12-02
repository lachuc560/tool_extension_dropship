import { describe, expect, it } from 'vitest'
import type { Order } from '../types'
import { buyerDisplayName, buyerPlace, netBreakdown, orderStatusSummary, shipToLines, shippingServiceLabel } from './orders'

const HOUR = 3_600_000
const now = Date.parse('2026-09-25T08:00:00Z')

function order(partial: Partial<Order>): Order {
  return {
    id: 'o', teamId: 't', ebayAccountId: 's', ebayOrderId: '12-1', total: 30, currency: 'USD', paymentStatus: 'PAID',
    fulfillmentStatus: 'NOT_STARTED', orderDate: new Date(now - 20 * HOUR).toISOString(), pipelineStatus: 'Unprocessed', lines: [],
    ...partial,
  } as Order
}

const dm = (iso: string) => new Date(iso).toLocaleDateString('vi-VN', { day: '2-digit', month: '2-digit' })

describe('orderStatusSummary (O2: một cột Tình trạng theo giai đoạn)', () => {
  it('chưa gửi, còn dưới 24 giờ: viên cam + dòng phụ "Gửi trước …"', () => {
    const s = orderStatusSummary(order({ shipByDate: new Date(now + 18 * HOUR).toISOString() }), now)
    expect(s.label).toBe('Còn 18 giờ')
    expect(s.tone).toBe('warning')
    expect(s.sub).toMatch(/^Gửi trước /)
    expect(s.rank).toBe(1)
  })

  it('quá hạn: viên đỏ, dòng phụ là hạn, xếp đầu', () => {
    const s = orderStatusSummary(order({ shipByDate: new Date(now - 3 * HOUR).toISOString() }), now)
    expect(s.label).toBe('Quá hạn 3 giờ')
    expect(s.tone).toBe('critical')
    expect(s.sub).toMatch(/^Hạn /)
    expect(s.rank).toBe(0)
  })

  it('đã gửi: "Đã gửi" + ngày giao dự kiến ở dòng phụ, không nhắc hạn gửi', () => {
    const deliverBy = new Date(now + 96 * HOUR).toISOString()
    const s = orderStatusSummary(order({ fulfillmentStatus: 'FULFILLED', pipelineStatus: 'Shipped', shipByDate: new Date(now - 30 * HOUR).toISOString(), deliverByDate: deliverBy }), now)
    expect(s.label).toBe('Đã gửi')
    expect(s.sub).toBe(`Giao dự kiến ${dm(deliverBy)}`)
    expect(s.rank).toBe(3)
  })

  it('đã qua ngày giao dự kiến: "Đã giao" (suy từ ngày, tooltip nói eBay không xác nhận)', () => {
    const deliverBy = new Date(now - 24 * HOUR).toISOString()
    const s = orderStatusSummary(order({ fulfillmentStatus: 'FULFILLED', pipelineStatus: 'Shipped', deliverByDate: deliverBy }), now)
    expect(s.label).toBe('Đã giao')
    expect(s.sub).toBe(`Dự kiến ${dm(deliverBy)}`)
    expect(s.title).toMatch(/eBay không xác nhận/)
  })

  it('đã hủy / hoàn tiền: nhãn sàn, không dòng phụ, xếp cuối', () => {
    const cancelled = orderStatusSummary(order({ cancelState: 'CANCELED', shipByDate: new Date(now - 3 * HOUR).toISOString() }), now)
    expect(cancelled).toMatchObject({ label: 'Đã hủy', tone: 'critical', rank: 4 })
    expect(cancelled.sub).toBeUndefined()
    expect(orderStatusSummary(order({ paymentStatus: 'FULLY_REFUNDED' }), now).label).toBe('Đã hoàn tiền')
  })

  it('khách xin hủy: viên cam, xếp đầu để xử lý trước khi gửi', () => {
    const s = orderStatusSummary(order({ cancelState: 'CANCEL_REQUESTED', shipByDate: new Date(now + 10 * HOUR).toISOString() }), now)
    expect(s).toMatchObject({ label: 'Khách xin hủy', tone: 'warning', rank: 0 })
  })
})

describe('buyerDisplayName / buyerPlace (người mua = tên + ZIP thành phố, không username)', () => {
  it('có tên thì chỉ hiện tên, không kèm username', () => {
    expect(buyerDisplayName(order({ buyerName: 'Ed Austin', buyerUsername: 'epop1000' }))).toBe('Ed Austin')
  })

  it('thiếu tên thì dùng username, thiếu cả hai thì chữ mặc định', () => {
    expect(buyerDisplayName(order({ buyerName: '  ', buyerUsername: 'epop1000' }))).toBe('epop1000')
    expect(buyerDisplayName(order({ buyerName: null, buyerUsername: null }))).toBe('Người mua')
  })

  it('nơi nhận: ZIP Thành phố, Bang', () => {
    expect(buyerPlace(order({ shipToPostalCode: '92656-1219', shipToCity: 'Aliso Viejo', shipToState: 'CA' }))).toBe('92656-1219 Aliso Viejo, CA')
  })

  it('thiếu phần nào bỏ phần đó, không để dấu thừa', () => {
    expect(buyerPlace(order({ shipToPostalCode: '92656', shipToCity: 'Aliso Viejo', shipToState: null }))).toBe('92656 Aliso Viejo')
    expect(buyerPlace(order({ shipToPostalCode: '92656', shipToCity: null, shipToState: null }))).toBe('92656')
    expect(buyerPlace(order({ shipToPostalCode: null, shipToCity: 'Aliso Viejo', shipToState: 'CA' }))).toBe('Aliso Viejo, CA')
    expect(buyerPlace(order({}))).toBe('')
  })
})

describe('OD.5 địa chỉ + dịch vụ vận chuyển', () => {
  it('địa chỉ theo nhãn gửi hàng Mỹ, bỏ dòng trống, chỉ ghi quốc gia khi không phải US', () => {
    expect(shipToLines({ addressLine1: '1 Main St', addressLine2: ' ', city: 'Harbor City', stateOrProvince: 'CA', postalCode: '90710-2620', countryCode: 'US' }))
      .toEqual(['1 Main St', 'Harbor City, CA 90710-2620'])
    expect(shipToLines({ addressLine1: '5 King St', city: 'Toronto', stateOrProvince: 'ON', postalCode: 'M5H', countryCode: 'CA' }))
      .toEqual(['5 King St', 'Toronto, ON M5H', 'CA'])
  })

  it('mã dịch vụ eBay đọc được, mã lạ tách chữ hoa, trống thì null', () => {
    expect(shippingServiceLabel('USPSGroundAdvantage')).toBe('USPS Ground Advantage')
    expect(shippingServiceLabel('ShippingMethodStandard')).toBe('Standard Shipping')
    expect(shippingServiceLabel('DHLExpressWorldwide')).toBe('DHL Express Worldwide')
    expect(shippingServiceLabel('  ')).toBeNull()
    expect(shippingServiceLabel(null)).toBeNull()
  })
})

describe('dòng phụ Thực nhận đọc như phép trừ', () => {
  const money = { totalSellerReceives: 32.98, buyerPaid: 32.98, sellingFee: 5.88, adFee: 1.81, net: 25.29, feeSource: 'Settled', netSource: 'Settled', productionCostSource: 'None' } as const

  it('tổng − phí − QC; cột riêng đang bật thì bỏ phần đó', () => {
    const o = order({ money })
    expect(netBreakdown(o).sub).toBe('$32.98 − $5.88 phí − $1.81 QC')
    expect(netBreakdown(o).title).toBe('Tổng $32.98 − $5.88 phí − $1.81 QC = $25.29')
    expect(netBreakdown(o, { fee: true, ads: true }).sub).toBe('$32.98')
    expect(netBreakdown(o, { subtotal: true, fee: true, ads: true }).sub).toBeNull()
    expect(netBreakdown(order({ money: { ...money, adFee: 0, net: 27.1 } })).sub).toBe('$32.98 − $5.88 phí')
  })

  it('tạm tính ghi rõ; đơn hoàn tiền chỉ ghi số đã hoàn, phép tính đủ (có khoản hoàn) ở tooltip', () => {
    expect(netBreakdown(order({ money: { ...money, netSource: 'Estimated' } })).sub).toBe('tạm tính $32.98 − $5.88 phí − $1.81 QC')
    const refunded = order({
      money: { ...money, totalSellerReceives: 35.98, sellingFee: 6.19, adFee: 0.03, refundBySeller: 29.77, net: -0.01 },
      settlement: { refundAmount: -29.77, refundFeeCredit: 6.21, currency: 'USD' },
    })
    expect(netBreakdown(refunded).sub).toBe('đã hoàn $35.98')
    expect(netBreakdown(refunded).title).toBe('Tổng $35.98 − $6.19 phí − $0.03 QC − $29.77 hoàn = −$0.01')
  })
})
