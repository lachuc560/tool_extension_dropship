import { render, screen } from '@testing-library/react'
import { MemoryRouter } from 'react-router-dom'
import { describe, expect, it } from 'vitest'
import { Card, CardHeader, CardSection } from './Card'
import { Page, PageHeader } from './Page'

describe('Page + PageHeader', () => {
  it('breadcrumb có link cho mục trước, mục cuối là trang hiện tại; tiêu đề h1 và nút chính', () => {
    render(
      <MemoryRouter>
        <Page>
          <PageHeader
            breadcrumbs={[{ label: 'Tổng quan', to: '/' }, { label: 'Đơn hàng' }]}
            title="Đơn hàng"
            meta="24 đơn"
            primaryAction={<button type="button">Xuất CSV</button>}
          />
        </Page>
      </MemoryRouter>,
    )
    expect(screen.getByRole('link', { name: 'Tổng quan' })).toHaveAttribute('href', '/')
    expect(screen.getByText('Đơn hàng', { selector: '[aria-current="page"]' })).toBeInTheDocument()
    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent('Đơn hàng')
    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent('24 đơn')
    expect(screen.getByRole('button', { name: 'Xuất CSV' })).toBeInTheDocument()
  })
})

describe('Card', () => {
  it('CardHeader có h2, số đếm và hành động; flush bỏ padding; section nối nhau', () => {
    render(
      <Card flush>
        <CardHeader title="Sản phẩm" count={12} actions={<button type="button">Thêm</button>} />
        <CardSection>Một</CardSection>
        <CardSection flush>Hai</CardSection>
      </Card>,
    )
    expect(screen.getByRole('heading', { level: 2 })).toHaveTextContent('Sản phẩm12')
    expect(screen.getByText('Sản phẩm').closest('.ui-card')).toHaveClass('ui-card--flush')
    expect(screen.getByRole('button', { name: 'Thêm' })).toBeInTheDocument()
    expect(screen.getByText('Hai')).toHaveClass('ui-card__section--flush')
  })
})
