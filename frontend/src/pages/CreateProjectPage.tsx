import React, { useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { Sparkles } from 'lucide-react'
import { NoriApi, extractApiError } from '../api/noriApi'

const SAMPLE_PROMPT =
  'Build an Employee Management System where an administrator can add employees, edit employee information, delete employees, view all employees, search employees by name, and filter employees by department.'

export function CreateProjectPage() {
  const [name, setName] = useState('Employee Management System')
  const [description, setDescription] = useState(SAMPLE_PROMPT)
  const [loading, setLoading] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const navigate = useNavigate()

  const handleCreate = async (e: React.FormEvent) => {
    e.preventDefault()
    setLoading(true)
    setError(null)
    try {
      const project = await NoriApi.createProject(name, description)
      navigate(`/projects/${project.id}`)
    } catch (err) {
      setError(extractApiError(err))
    } finally {
      setLoading(false)
    }
  }

  return (
    <div className="mx-auto max-w-2xl px-6 py-10">
      <div className="rounded-2xl border border-slate-800 bg-[#0F172A] p-7">
        <div className="mb-4 inline-flex items-center gap-2 rounded-full bg-emerald-500/10 px-3 py-1 text-xs font-medium text-emerald-300">
          <Sparkles className="h-3.5 w-3.5" /> New Nori Project
        </div>
        <h1 className="text-xl font-bold text-white">Describe what you want to build</h1>
        <p className="mt-1 text-xs text-slate-400">
          Start with a plain-English idea. Nori will analyze ambiguities and ask clarifying questions before creating any code.
        </p>

        <form onSubmit={handleCreate} className="mt-6 space-y-4">
          <div>
            <label className="mb-1.5 block text-xs font-medium text-slate-300">Project Name</label>
            <input
              value={name}
              onChange={(e) => setName(e.target.value)}
              required
              placeholder="e.g. Employee Management System"
              className="w-full rounded-lg border border-slate-700 bg-slate-950 px-3.5 py-2.5 text-sm text-white outline-none focus:border-emerald-500"
            />
          </div>

          <div>
            <label className="mb-1.5 block text-xs font-medium text-slate-300">Initial Requirement Prompt</label>
            <textarea
              value={description}
              onChange={(e) => setDescription(e.target.value)}
              rows={5}
              required
              className="w-full rounded-lg border border-slate-700 bg-slate-950 px-3.5 py-2.5 text-sm text-white outline-none focus:border-emerald-500"
            />
            <button
              type="button"
              onClick={() => {
                setName('Employee Management System')
                setDescription(SAMPLE_PROMPT)
              }}
              className="mt-1.5 text-xs text-sky-400 hover:underline"
            >
              Load sample Employee Management prompt
            </button>
          </div>

          {error && <div className="rounded-lg border border-rose-500/30 bg-rose-500/10 p-3 text-xs text-rose-300">{error}</div>}

          <button
            disabled={loading}
            className="w-full rounded-lg bg-emerald-500 py-2.5 text-sm font-semibold text-slate-950 transition hover:bg-emerald-400 disabled:opacity-50"
          >
            {loading ? 'Creating project...' : 'Create Project & Start Stage 1'}
          </button>
        </form>
      </div>
    </div>
  )
}
