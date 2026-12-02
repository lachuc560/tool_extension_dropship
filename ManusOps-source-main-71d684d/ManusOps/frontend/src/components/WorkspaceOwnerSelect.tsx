import { useQuery } from '@tanstack/react-query'
import { apiFetch } from '../api/client'
import type { User } from '../types'
import { AppSelect } from './AppSelect'

type Props = {
  teamId?: string | null
  value: string
  onChange: (id: string) => void
  defaultLabel: string
}

export function WorkspaceOwnerSelect({ teamId, value, onChange, defaultLabel }: Props) {
  const users = useQuery({ queryKey: ['users'], queryFn: () => apiFetch<User[]>('/api/users') })
  return <AppSelect aria-label="D? li?u c?a t?i kho?n" value={value} onValueChange={onChange}
    options={[
      { value: '', label: defaultLabel },
      ...(users.data ?? []).filter(user => !teamId || !user.teamId || user.teamId === teamId)
        .map(user => ({ value: user.id, label: user.displayName + ' ? ' + user.email })),
    ]} />
}
