import { useState } from 'react'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { apiFetch, HttpError } from '../api/client'
import { useAuth } from '../auth/AuthContext'
import { AppSelect } from '../components/AppSelect'
import { Icon } from '../components/Icon'
import { useToast } from '../components/Toast'
import type { Team, User, UserRole } from '../types'
import { Badge, Button, Card } from '../ui'
import { canManageMember, memberRoles, roleIds } from './roleDefinitions'
import './MemberRoles.css'

export function MemberRoleCards() {
  const [expanded, setExpanded] = useState(true)
  return <section aria-label="Bốn vai trò">
    <Card className="staff-roles">
      {roleIds.map(id => {
        const role = memberRoles[id]
        return <article key={id} className="staff-role" aria-label={role.label}>
          <header><h2>{role.label}</h2><Badge>{role.badge}</Badge></header>
          {expanded && <ul>{role.grants.map(grant => <li key={grant}><Icon name="check" size={13} />{grant}</li>)}</ul>}
          {expanded && role.restriction && <p>{role.restriction}</p>}
        </article>
      })}
    </Card>
    <div className="staff-roles-toggle">
      <Button variant="plain" size="sm" onClick={() => setExpanded(value => !value)} aria-expanded={expanded}>
        {expanded ? 'Thu gọn mô tả vai trò' : 'Xem chi tiết từng vai trò'}
      </Button>
    </div>
  </section>
}

export function MemberRoleEditor({ member, teams }: { member: User; teams: Team[] }) {
  const { user } = useAuth()
  const toast = useToast()
  const cache = useQueryClient()
  const [needsTeam, setNeedsTeam] = useState<UserRole | null>(null)
  const [teamId, setTeamId] = useState('')

  const change = useMutation({
    mutationFn: (patch: { role: UserRole; teamId?: string }) =>
      apiFetch<User>(`/api/users/${member.id}`, { method: 'PUT', body: JSON.stringify(patch) }),
    onSuccess: async updated => {
      setNeedsTeam(null)
      setTeamId('')
      cache.setQueryData<User[]>(['users'], rows => rows?.map(row => row.id === updated.id ? updated : row))
      toast.show(`Đã đổi vai trò của ${updated.displayName} thành ${memberRoles[updated.role].label}.`)
      await Promise.all(['users', 'teams', 'ebay-accounts', 'staff-performance'].map(key => cache.invalidateQueries({ queryKey: [key] })))
    },
  })

  if (!canManageMember(user, member)) return <Badge>{memberRoles[member.role].label}</Badge>

  function choose(role: UserRole) {
    change.reset()
    setTeamId('')
    if (role === member.role) {
      setNeedsTeam(null)
    } else if (!member.teamId && role !== 'SystemAdmin') {
      setNeedsTeam(role)
    } else {
      setNeedsTeam(null)
      change.mutate({ role })
    }
  }

  return <div className="staff-role-editor">
    <AppSelect compact aria-label={`Vai trò của ${member.displayName}`}
      value={needsTeam ?? member.role} onValueChange={role => choose(role as UserRole)}
      disabled={change.isPending}
      options={roleIds.filter(id => id !== 'SystemAdmin' || user?.role === 'SystemAdmin')
        .map(id => ({ value: id, label: memberRoles[id].label }))} />
    {needsTeam && <>
      <label>Team của {member.displayName}
        <AppSelect compact aria-label={`Team của ${member.displayName}`} value={teamId}
          onValueChange={setTeamId} disabled={change.isPending}
          options={[{ value: '', label: 'Chọn team' }, ...teams.filter(team => team.isActive).map(team => ({ value: team.id, label: team.name }))]} />
      </label>
      {!teams.some(team => team.isActive) && <small>Cần có team đang hoạt động để lưu vai trò này.</small>}
      <div className="inline-links">
        <Button size="sm" disabled={!teamId || change.isPending} onClick={() => change.mutate({ role: needsTeam, teamId })}>Lưu vai trò</Button>
        <Button size="sm" variant="plain" disabled={change.isPending} onClick={() => { setNeedsTeam(null); change.reset() }}>Hủy</Button>
      </div>
    </>}
    {change.isError && <span className="field-error" role="alert">
      {change.error instanceof HttpError ? change.error.message : 'Chưa lưu được vai trò. Vui lòng thử lại.'}
    </span>}
  </div>
}
