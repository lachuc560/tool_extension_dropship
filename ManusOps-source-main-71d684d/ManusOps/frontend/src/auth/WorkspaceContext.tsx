/* oxlint-disable react/only-export-components */
import { createContext, useContext, useEffect, useMemo, useState, type ReactNode } from 'react'
import { useLocation } from 'react-router-dom'

export type WorkspaceId = 'pod' | 'ds'

const KEY = 'em.workspace'

type WorkspaceContextValue = {
  workspace: WorkspaceId
  setWorkspace: (next: WorkspaceId) => void
}

const WorkspaceContext = createContext<WorkspaceContextValue | null>(null)

function fromPath(pathname: string): WorkspaceId | null {
  if (pathname.startsWith('/pod')) return 'pod'
  if (pathname.startsWith('/dropship')) return 'ds'
  return null
}

export function WorkspaceProvider({ children }: { children: ReactNode }) {
  const location = useLocation()
  const [picked, setPicked] = useState<WorkspaceId>(() => (localStorage.getItem(KEY) === 'pod' ? 'pod' : 'ds'))
  const pathTeam = fromPath(location.pathname)
  if (pathTeam && pathTeam !== picked) {
    setPicked(pathTeam)
  }
  const workspace = pathTeam ?? picked

  useEffect(() => {
    localStorage.setItem(KEY, workspace)
    document.body.classList.remove('team-pod', 'team-ds')
    document.body.classList.add(workspace === 'pod' ? 'team-pod' : 'team-ds')
    return () => {
      document.body.classList.remove('team-pod', 'team-ds')
    }
  }, [workspace])

  const value = useMemo<WorkspaceContextValue>(() => ({
    workspace,
    setWorkspace: (next) => {
      localStorage.setItem(KEY, next)
      setPicked(next)
    },
  }), [workspace])

  return <WorkspaceContext.Provider value={value}>{children}</WorkspaceContext.Provider>
}

export function useWorkspace(): WorkspaceContextValue {
  const context = useContext(WorkspaceContext)
  if (!context) {
    throw new Error('useWorkspace must be used within WorkspaceProvider')
  }
  return context
}
