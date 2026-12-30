import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import { ArrowRight, FolderOpen, Plus, Search, Sparkles, ShieldCheck, Code2, Trash2 } from 'lucide-react'
import { NoriApi, extractApiError } from '../api/noriApi'
import { StatusBadge } from '../components/StatusBadge'
import { useDebounce } from '../hooks/useDebounce'
import type { ProjectSummary } from '../types'

const STATUS_OPTIONS = ['All', 'Draft', 'Clarifying', 'SpecReady', 'SpecApproved', 'Built', 'BuildFailed', 'EnterpriseUpgraded']

export function DashboardPage() {
  const [projects, setProjects] = useState<ProjectSummary[]>([])
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState<string | null>(null)
  const [search, setSearch] = useState('')
  const [statusFilter, setStatusFilter] = useState('All')
  const [deletingId, setDeletingId] = useState<string | null>(null)

  const handleDelete = async (id: string, name: string) => {
    if (!window.confirm(`Delete project "${name}"? This cannot be undone.`)) return
    setDeletingId(id)
    setError(null)
    try {
      await NoriApi.deleteProject(id)
      setProjects((prev) => prev.filter((p) => p.id !== id))
    } catch (e) {
      setError(extractApiError(e))
    } finally {
      setDeletingId(null)
    }
  }

  const debouncedSearch = useDebounce(search, 300)

  useEffect(() => {
    const controller = new AbortController()
    setLoading(true)
    setError(null)
    NoriApi.listProjects({
      search: debouncedSearch || undefined,
      status: statusFilter === 'All' ? undefined : statusFilter,
      pageSize: 50,
      sortDir: 'desc',
      signal: controller.signal,
    })
      .then(setProjects)
      .catch((e) => {
        if (!controller.signal.aborted) setError(extractApiError(e))
      })
      .finally(() => {
        if (!controller.signal.aborted) setLoading(false)
      })
    return () => controller.abort()
  }, [debouncedSearch, statusFilter])

  return (
    <div className="mx-auto max-w-6xl px-6 py-8">
      <div className="mb-8 flex flex-wrap items-center justify-between gap-4">
        <div>
          <h1 className="text-2xl font-bold tracking-tight text-white">Welcome to Nori</h1>
          <p className="mt-1 text-sm text-slate-400">
            Turn plain-language business ideas into confirmed plans, working apps, and launch-ready systems.
          </p>
        </div>
        <Link
          to="/new"
          className="inline-flex items-center gap-2 rounded-lg bg-emerald-500 px-4 py-2.5 text-sm font-semibold text-slate-950 transition hover:bg-emerald-400"
        >
          <Plus className="h-4 w-4" />
          New Application
        </Link>
      </div>

      <div className="mb-8 grid gap-4 md:grid-cols-3">
        <div className="rounded-xl border border-slate-800 bg-[#0F172A] p-4">
          <Sparkles className="mb-2 h-5 w-5 text-sky-400" />
          <div className="text-sm font-semibold text-white">Stage 1 · Understand</div>
          <p className="mt-1 text-xs text-slate-400">Share your idea, answer simple business questions, and confirm the plan before anything is built.</p>
        </div>
        <div className="rounded-xl border border-slate-800 bg-[#0F172A] p-4">
          <Code2 className="mb-2 h-5 w-5 text-emerald-400" />
          <div className="text-sm font-semibold text-white">Stage 2 · Working App</div>
          <p className="mt-1 text-xs text-slate-400">See your interactive app live right away, try adding and editing records, and request changes anytime.</p>
        </div>
        <div className="rounded-xl border border-slate-800 bg-[#0F172A] p-4">
          <ShieldCheck className="mb-2 h-5 w-5 text-violet-400" />
          <div className="text-sm font-semibold text-white">Stage 3 · Ready for Business</div>
          <p className="mt-1 text-xs text-slate-400">Upgrade with user access controls, reliable data storage, safety checks, audit tracking, and full ownership.</p>
        </div>
      </div>

      <div className="rounded-xl border border-slate-800 bg-[#0F172A]">
        <div className="flex flex-wrap items-center justify-between gap-3 border-b border-slate-800 px-5 py-3.5">
          <div className="flex items-center gap-3">
            <h2 className="text-sm font-semibold text-white">Recent Projects</h2>
            <span className="text-xs text-slate-400">{projects.length} shown</span>
          </div>
          <div className="flex flex-wrap items-center gap-2">
            <div className="relative">
              <Search className="absolute left-2.5 top-2 h-3.5 w-3.5 text-slate-500" />
              <input
                value={search}
                onChange={(e) => setSearch(e.target.value)}
                placeholder="Search projects..."
                aria-label="Search projects"
                className="rounded-lg border border-slate-700 bg-slate-950 pl-8 pr-3 py-1.5 text-xs text-white outline-none focus:border-emerald-500"
              />
            </div>
            <select
              value={statusFilter}
              onChange={(e) => setStatusFilter(e.target.value)}
              aria-label="Filter projects by status"
              className="rounded-lg border border-slate-700 bg-slate-950 px-2.5 py-1.5 text-xs text-white outline-none focus:border-emerald-500"
            >
              {STATUS_OPTIONS.map((s) => (
                <option key={s} value={s}>
                  {s === 'All' ? 'All Statuses' : s}
                </option>
              ))}
            </select>
          </div>
        </div>

        {loading ? (
          <div className="p-8 text-center text-sm text-slate-400">Loading projects...</div>
        ) : error ? (
          <div className="p-6 text-sm text-rose-300">{error}</div>
        ) : projects.length === 0 ? (
          <div className="p-10 text-center">
            <FolderOpen className="mx-auto mb-3 h-10 w-10 text-slate-600" />
            <div className="text-sm font-medium text-slate-200">No projects found</div>
            <p className="mt-1 text-xs text-slate-400">
              {search || statusFilter !== 'All'
                ? 'Try clearing your search or status filter.'
                : 'Create your first project to start Stage 1 requirement analysis.'}
            </p>
            {!search && statusFilter === 'All' && (
              <Link
                to="/new"
                className="mt-4 inline-flex items-center gap-2 rounded-lg border border-emerald-500/40 bg-emerald-500/10 px-4 py-2 text-xs font-semibold text-emerald-300 hover:bg-emerald-500/20"
              >
                Create Your First Project
                <ArrowRight className="h-3.5 w-3.5" />
              </Link>
            )}
          </div>
        ) : (
          <div className="divide-y divide-slate-800">
            {projects.map((p) => (
              <div key={p.id} className="flex flex-wrap items-center justify-between gap-4 px-5 py-4 hover:bg-slate-800/30">
                <div className="min-w-0 flex-1">
                  <div className="flex items-center gap-2.5">
                    <span className="text-sm font-semibold text-white">{p.projectName}</span>
                    <StatusBadge status={p.status} />
                    {p.latestVersion > 0 && (
                      <span className="rounded bg-slate-800 px-1.5 py-0.5 text-[10px] font-mono text-slate-300">
                        v{p.latestVersion}
                      </span>
                    )}
                  </div>
                  <p className="mt-1 truncate text-xs text-slate-400">{p.description || 'No description provided.'}</p>
                </div>
                <div className="flex items-center gap-4">
                  <span className="text-xs text-slate-500">{new Date(p.createdAt).toLocaleString()}</span>
                  <Link
                    to={`/projects/${p.id}`}
                    className="inline-flex items-center gap-1.5 rounded-lg border border-slate-700 bg-slate-800 px-3 py-1.5 text-xs font-medium text-white hover:bg-slate-700"
                  >
                    Open Project
                    <ArrowRight className="h-3.5 w-3.5" />
                  </Link>
                  <button
                    type="button"
                    disabled={deletingId === p.id}
                    onClick={() => void handleDelete(p.id, p.projectName)}
                    title="Delete project"
                    aria-label={`Delete ${p.projectName}`}
                    className="inline-flex items-center gap-1 rounded-lg border border-rose-500/30 bg-rose-500/10 px-2.5 py-1.5 text-xs font-medium text-rose-300 hover:bg-rose-500/20 disabled:opacity-50"
                  >
                    <Trash2 className="h-3.5 w-3.5" />
                  </button>
                </div>
              </div>
            ))}
          </div>
        )}
      </div>
    </div>
  )
}
