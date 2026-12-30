import React, { useEffect, useState } from 'react'
import { Link, useLocation } from 'react-router-dom'
import { LayoutDashboard, Plus, LogIn, LogOut, ShieldCheck, Cpu, Database, Server } from 'lucide-react'
import { NoriApi } from '../api/noriApi'
import { useAuth } from '../context/AuthContext'
import type { SystemStatus } from '../types'

export function Layout({ children }: { children: React.ReactNode }) {
  const { user, logout } = useAuth()
  const location = useLocation()
  const [status, setStatus] = useState<SystemStatus | null>(null)

  useEffect(() => {
    const controller = new AbortController()
    NoriApi.getStatus(controller.signal)
      .then(setStatus)
      .catch(() => {
        if (!controller.signal.aborted) setStatus(null)
      })
    return () => controller.abort()
  }, [])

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

        <nav className="flex-1 space-y-1 px-3 py-2">
          {navItem('/', 'Dashboard', <LayoutDashboard className="h-4 w-4" />)}
          {navItem('/new', 'Create Project', <Plus className="h-4 w-4" />)}
        </nav>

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
