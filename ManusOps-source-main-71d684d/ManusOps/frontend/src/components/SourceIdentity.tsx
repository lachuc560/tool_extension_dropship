import { sourceBadgeClass, sourceLabel } from '../lib/catalog'
import './SourceIdentity.css'

type SourceIdentityProps = {
  source: string
  className?: string
}

export function SourceIdentity({ source, className = '' }: SourceIdentityProps) {
  const label = sourceLabel(source)
  const sourceKey = sourceBadgeClass(source)


  return (
    <span
      className={`source-identity source-${sourceKey}${className ? ` ${className}` : ''}`}
      data-source={sourceKey}
    >
      <span className="source-mark" aria-hidden="true" />
      <span className="source-name">{label}</span>
    </span>
  )
}
