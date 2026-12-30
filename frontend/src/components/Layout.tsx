import React, { useCallback, useEffect, useState } from 'react'
import { Link, useLocation, useNavigate } from 'react-router-dom'
import { LayoutDashboard, Plus, LogIn, LogOut, ShieldCheck, Pencil, Trash2, Check, X } from 'lucide-react'
import { NoriApi } from '../api/noriApi'
import { useAuth } from '../context/AuthContext'
import type { ProjectSummary } from '../types'

export function Layout({ children }: { children: React.ReactNode }) {
  const { user, logout } = useAuth()
  const location = useLocation()
  const navigate = useNavigate()
  const [projects, setProjects] = useState<ProjectSummary[]>([])
  const [editingId, setEditingId] = useState<string | null>(null)
  const [editingName, setEditingName] = useState('')

  const loadProjects = useCallback((signal?: AbortSignal) => {
    NoriApi.listProjects({ pageSize: 25, sortDir: 'desc', signal })
      .then(setProjects)
      .catch(() => {
        if (!signal?.aborted) setProjects([])
      })
  }, [])

  useEffect(() => {
    const controller = new AbortController()
    loadProjects(controller.signal)
    return () => controller.abort()
  }, [location.pathname, loadProjects])

  const startEdit = (p: ProjectSummary) => {
    setEditingId(p.id)
    setEditingName(p.projectName)
  }

  const saveEdit = async (p: ProjectSummary) => {
    const trimmed = editingName.trim()
    if (!trimmed) return
    try {
      const updated = await NoriApi.updateProject(p.id, trimmed, p.description)
      setProjects((prev) => prev.map((x) => (x.id === p.id ? updated : x)))
      setEditingId(null)
    } catch {
      // keep edit open if request fails
    }
  }

  const handleDelete = async (p: ProjectSummary) => {
    if (!window.confirm(`Delete project "${p.projectName}"? This cannot be undone.`)) return
    try {
      await NoriApi.deleteProject(p.id)
      setProjects((prev) => prev.filter((x) => x.id !== p.id))
      if (location.pathname === `/projects/${p.id}`) navigate('/')
    } catch {
      // ignore error here; user stays on current view
    }
  }

  const navItem = (to: string, label: string, icon: React.ReactNode) => {
    const active = location.pathname === to
    return (
      <Link
        to={to}
        className={`flex items-center gap-2.5 rounded-lg px-3 py-2 text-sm font-medium transition ${
          active
            ? 'bg-emerald-500/15 text-emerald-300 border border-emerald-500/30'
            : 'text-slate-300 hover:bg-slate-800/70 hover:text-white border border-transparent'
        }`}
      >
        {icon}
        <span>{label}</span>
      </Link>
    )
  }

  return (
    <div className="flex min-h-screen bg-[#090D16] text-slate-100">
      <aside className="flex w-64 shrink-0 flex-col border-r border-slate-800 bg-[#0B1120]">
        <div className="flex items-center justify-between border-b border-slate-800 px-4 py-4">
          <Link to="/" className="flex items-center gap-2">
            <img src="/nori-logo.svg" alt="Nori logo" className="h-8 w-auto" />
          </Link>
          <span className="rounded-full bg-slate-800 px-2 py-0.5 text-[10px] font-semibold uppercase tracking-wider text-slate-400">
            v1.0
          </span>
        </div>

        <div className="p-3">
          <Link
            to="/new"
            className="flex w-full items-center justify-center gap-2 rounded-lg bg-emerald-500 px-3 py-2.5 text-sm font-semibold text-slate-950 transition hover:bg-emerald-400"
          >
            <Plus className="h-4 w-4" />
            New Project
          </Link>
        </div>

        <nav className="space-y-1 px-3 py-2">
          {navItem('/', 'Dashboard', <LayoutDashboard className="h-4 w-4" />)}
          {navItem('/new', 'Create Project', <Plus className="h-4 w-4" />)}
        </nav>

        <div className="flex-1 overflow-y-auto px-3 pb-3 pt-2">
          <div className="mb-2 px-2 text-[10px] font-semibold uppercase tracking-wider text-slate-500">
            Projects ({projects.length})
          </div>
          {projects.length === 0 ? (
            <div className="px-2 text-xs text-slate-500">No projects yet.</div>
          ) : (
            <div className="space-y-1.5">
              {projects.map((p) => {
                const isActive = location.pathname === `/projects/${p.id}`
                const isEditing = editingId === p.id
                return (
                  <div
                    key={p.id}
                    className={`rounded-lg border px-2.5 py-2 transition ${
                      isActive
                        ? 'border-emerald-500/40 bg-emerald-500/10'
                        : 'border-slate-800/80 bg-slate-950/40 hover:bg-slate-800/50'
                    }`}
                  >
                    {isEditing ? (
                      <div className="flex items-center gap-1">
                        <input
                          value={editingName}
                          onChange={(e) => setEditingName(e.target.value)}
                          onKeyDown={(e) => {
                            if (e.key === 'Enter') void saveEdit(p)
                            if (e.key === 'Escape') setEditingId(null)
                          }}
                          autoFocus
                          className="min-w-0 flex-1 rounded border border-emerald-500/50 bg-slate-900 px-1.5 py-0.5 text-xs text-white outline-none"
                        />
                        <button
                          type="button"
                          onClick={() => void saveEdit(p)}
                          title="Save name"
                          className="rounded p-1 text-emerald-300 hover:bg-emerald-500/20"
                        >
                          <Check className="h-3 w-3" />
                        </button>
                        <button
                          type="button"
                          onClick={() => setEditingId(null)}
                          title="Cancel"
                          className="rounded p-1 text-slate-400 hover:bg-slate-800"
                        >
                          <X className="h-3 w-3" />
                        </button>
                      </div>
                    ) : (
                      <div
                        role="button"
                        tabIndex={0}
                        onClick={() => navigate(`/projects/${p.id}`)}
                        onKeyDown={(e) => {
                          if (e.key === 'Enter' || e.key === ' ') navigate(`/projects/${p.id}`)
                        }}
                        className="flex cursor-pointer items-start justify-between gap-1.5"
                      >
                        <div className="min-w-0 flex-1">
                          <div className="truncate text-xs font-medium text-slate-100">{p.projectName}</div>
                          <div className="mt-0.5 text-[10px] text-slate-400">{p.status}</div>
                        </div>
                        <div className="flex shrink-0 items-center gap-0.5">
                          <button
                            type="button"
                            onClick={(e) => {
                              e.stopPropagation()
                              startEdit(p)
                            }}
                            title="Rename project"
                            aria-label={`Rename ${p.projectName}`}
                            className="rounded p-1 text-slate-400 hover:bg-slate-800 hover:text-white"
                          >
                            <Pencil className="h-3 w-3" />
                          </button>
                          <button
                            type="button"
                            onClick={(e) => {
                              e.stopPropagation()
                              void handleDelete(p)
                            }}
                            title="Delete project"
                            aria-label={`Delete ${p.projectName}`}
                            className="rounded p-1 text-slate-400 hover:bg-rose-500/20 hover:text-rose-300"
                          >
                            <Trash2 className="h-3 w-3" />
                          </button>
                        </div>
                      </div>
                    )}
                  </div>
                )
              })}
            </div>
          )}
        </div>

        <div className="border-t border-slate-800 p-3">
          {user ? (
            <div className="flex items-center justify-between gap-2 rounded-lg bg-slate-900/70 px-3 py-2">
              <div className="min-w-0">
                <div className="truncate text-xs font-semibold text-white">{user.name}</div>
                <div className="truncate text-[11px] text-slate-400 flex items-center gap-1">
                  <ShieldCheck className="h-3 w-3 text-emerald-400" /> {user.role}
                </div>
              </div>
              <button
                onClick={logout}
                title="Sign out"
                className="rounded p-1.5 text-slate-400 hover:bg-slate-800 hover:text-white"
              >
                <LogOut className="h-4 w-4" />
              </button>
            </div>
          ) : (
            <Link
              to="/auth"
              className="flex w-full items-center justify-center gap-2 rounded-lg border border-slate-700 px-3 py-2 text-xs font-medium text-slate-200 hover:bg-slate-800"
            >
              <LogIn className="h-3.5 w-3.5" />
              Sign In (JWT)
            </Link>
          )}
        </div>
      </aside>

      <main className="flex-1 overflow-auto">
        {children}
      </main>
    </div>
  )
}
