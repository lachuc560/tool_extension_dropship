import { render, screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { SourceIdentity } from './SourceIdentity'

describe('SourceIdentity', () => {
  it.each([
    ['Amazon', 'amazon'],
    ['AliExpress', 'aliexpress'],
    ['Walmart', 'walmart'],
    ['Ebay', 'ebay'],
    ['Etsy', 'etsy'],
  ])('shows the full %s identity with a stable source key', (source, key) => {
    render(<SourceIdentity source={source} />)

    const badge = screen.getByText(source === 'Ebay' ? 'eBay' : source).closest('.source-identity')
    expect(badge).toHaveAttribute('data-source', key)
    expect(badge?.querySelector('.source-mark')).toBeInTheDocument()
  })
})

