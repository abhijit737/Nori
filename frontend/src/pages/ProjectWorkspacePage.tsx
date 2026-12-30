import React, { useEffect, useMemo, useRef, useState } from 'react'
import { useParams } from 'react-router-dom'
import {
  CheckCircle2,
  Code2,
  Download,
  ExternalLink,
  FileCode2,
  History,
  Loader2,
  MessageSquare,
  Play,
  RefreshCw,
  Send,
  ShieldAlert,
  ShieldCheck,
  Sparkles,
  X,
} from 'lucide-react'
import { NoriApi, extractApiError } from '../api/noriApi'
import { StatusBadge } from '../components/StatusBadge'
import { buildPreviewHtml } from '../utils/buildPreviewHtml'
import type {
  AnalyzeRequirementResponse,
  EnterpriseUpgradeReport,
  GeneratedFileDto,
  ProjectDetail,
} from '../types'

type TabKey = 'stage1' | 'spec' | 'workspace' | 'enterprise' | 'history'

export function ProjectWorkspacePage() {
  const { id } = useParams<{ id: string }>()
  const [project, setProject] = useState<ProjectDetail | null>(null)
  const [tab, setTab] = useState<TabKey>('stage1')
  const [loading, setLoading] = useState(true)
  const [busy, setBusy] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [notice, setNotice] = useState<string | null>(null)

  // Stage 1 state
  const [prompt, setPrompt] = useState('')
  const [analysis, setAnalysis] = useState<AnalyzeRequirementResponse | null>(null)
  const [answers, setAnswers] = useState<Record<string, string>>({})
  const [extraNotes, setExtraNotes] = useState('')
  const [specDraft, setSpecDraft] = useState('')

  // Stage 2 state
  const [files, setFiles] = useState<GeneratedFileDto[]>([])
  const [activeFilePath, setActiveFilePath] = useState<string | null>(null)
  const [previewKey, setPreviewKey] = useState(0)
  const [followUp, setFollowUp] = useState('')

  // Stage 3 state
  const [upgradeReport, setUpgradeReport] = useState<EnterpriseUpgradeReport | null>(null)
  const autoTriggeredForRef = useRef<string | null>(null)
  const autoRepairStateRef = useRef<{ version: number; count: number; lastErr: string }>({
    version: -1,
    count: 0,
    lastErr: '',
  })

  const refreshProject = async (preserveTab = true) => {
    if (!id) return
    const p = await NoriApi.getProject(id)
    setProject(p)
    setPrompt((prev) => prev || p.description)
    if (p.latestSpecification) {
      setSpecDraft(p.latestSpecification.specificationJson)
    }
    if (p.upgrades.length > 0) {
      try {
        setUpgradeReport(JSON.parse(p.upgrades[0].reportJson))
      } catch {
        // ignore parse error
      }
    }
    if (p.latestVersion > 0) {
      const f = await NoriApi.getFiles(id)
      setFiles(f)
      setActiveFilePath((prev) => (prev && f.some((x) => x.filePath === prev) ? prev : f[0]?.filePath ?? null))
    }
    if (!preserveTab) {
      if (p.latestVersion > 0) setTab('workspace')
      else if (p.latestSpecification) setTab('spec')
      else setTab('stage1')
    }
  }

  useEffect(() => {
    setLoading(true)
    setError(null)
    setNotice(null)
    setAnalysis(null)
    setAnswers({})
    setPrompt('')
    setSpecDraft('')
    setFiles([])
    setActiveFilePath(null)
    setUpgradeReport(null)
    autoRepairStateRef.current = { version: -1, count: 0, lastErr: '' }
    refreshProject(false)
      .catch((e) => setError(extractApiError(e)))
      .finally(() => setLoading(false))
  }, [id])

  const runAction = async (label: string, fn: () => Promise<void>) => {
    setBusy(label)
    setError(null)
    setNotice(null)
    try {
      await fn()
    } catch (e) {
      setError(extractApiError(e))
    } finally {
      setBusy(null)
    }
  }

  const handleAnalyze = () =>
    runAction('Analyzing requirements with AI...', async () => {
      if (!id) return
      const res = await NoriApi.analyzeRequirement(id, prompt)
      setAnalysis(res)
      setAnswers({})
      setNotice(`AI identified ${res.questions.length} clarification question(s). Answer them below, then generate the specification.`)
      await refreshProject()
    })

  const handleGenerateSpec = () =>
    runAction('Saving clarification answers and generating specification...', async () => {
      if (!id) return
      if (analysis) {
        const items = analysis.questions.map((q) => ({
          questionId: q.id,
          question: q.question,
          answer: answers[q.id] || q.suggestedOptions[0] || 'Standard default',
        }))
        await NoriApi.clarifyRequirement(id, items)
      }
      const spec = await NoriApi.generateSpecification(id, extraNotes || undefined)
      setSpecDraft(spec.specificationJson)
      setNotice('Specification generated! Review or edit it, then click "Confirm Specification" to unlock code generation.')
      await refreshProject()
      setTab('spec')
    })

  const handleSaveSpec = () =>
    runAction('Saving edited specification...', async () => {
      if (!project?.latestSpecification) return
      await NoriApi.updateSpecification(project.latestSpecification.id, specDraft)
      setNotice('Specification saved. Please confirm it to proceed.')
      await refreshProject()
    })

  const handleApproveSpec = () =>
    runAction('Confirming plan and generating your app...', async () => {
      if (!project?.latestSpecification || !id) return
      await NoriApi.approveSpecification(project.latestSpecification.id)
      autoTriggeredForRef.current = id
      setTab('workspace')
      const res = await NoriApi.generateApp(id)
      setFiles(res.files)
      setActiveFilePath(res.files[0]?.filePath ?? null)
      setPreviewKey((k) => k + 1)
      setNotice(res.message)
      await refreshProject()
    })

  const handleGenerateApp = () =>
    runAction('Generating React prototype, building, and launching live preview...', async () => {
      if (!id) return
      const res = await NoriApi.generateApp(id)
      setFiles(res.files)
      setActiveFilePath(res.files[0]?.filePath ?? null)
      setPreviewKey((k) => k + 1)
      setNotice(res.message)
      await refreshProject()
    })

  const handleFollowUp = (e: React.FormEvent) => {
    e.preventDefault()
    if (!followUp.trim()) return
    void runAction('Applying follow-up modification and rebuilding...', async () => {
      if (!id) return
      const res = await NoriApi.followUp(id, followUp.trim())
      setFiles(res.files)
      setFollowUp('')
      setPreviewKey((k) => k + 1)
      setNotice(res.message)
      await refreshProject()
    })
  }

  const handleRebuild = () =>
    runAction('Rebuilding project preview...', async () => {
      if (!id) return
      const res = await NoriApi.buildProject(id)
      setPreviewKey((k) => k + 1)
      setNotice(`Build ${res.buildStatus} (${res.executionMode}).`)
      await refreshProject()
    })

  const handleEnterpriseUpgrade = () =>
    runAction('Generating enterprise upgrade package & security report...', async () => {
      if (!id) return
      const report = await NoriApi.enterpriseUpgrade(id)
      setUpgradeReport(report)
      setNotice('Enterprise upgrade package generated! Review the checklist below and download the ZIP repository.')
      await refreshProject()
    })

  useEffect(() => {
    if (
      tab === 'workspace' &&
      project &&
      project.latestSpecification?.isApproved &&
      project.latestVersion === 0 &&
      !busy &&
      autoTriggeredForRef.current !== project.id
    ) {
      autoTriggeredForRef.current = project.id
      void handleGenerateApp()
    }
  }, [tab, project, busy])

  useEffect(() => {
    const onMessage = (event: MessageEvent) => {
      const data = event.data as { type?: string; error?: string } | null
      if (!data || data.type !== 'NORI_PREVIEW_ERROR' || !data.error || !id || !project) return
      if (project.latestVersion === 0 || busy) return

      const state = autoRepairStateRef.current
      if (state.version !== project.latestVersion) {
        state.version = project.latestVersion
        state.count = 0
        state.lastErr = ''
      }
      // Guard against infinite repair loops: max 2 automatic repairs per error sequence.
      if (state.count >= 2 || state.lastErr === data.error) return

      state.count += 1
      state.lastErr = data.error
      const errMsg = data.error.slice(0, 600)

      void runAction('Detected an issue in your app — fixing it automatically...', async () => {
        const res = await NoriApi.followUp(
          id,
          `Fix this runtime/preview error without removing existing features or breaking validations:\n${errMsg}`,
        )
        setFiles(res.files)
        setPreviewKey((k) => k + 1)
        setNotice('Issue detected and fixed automatically!')
        await refreshProject()
      })
    }

    window.addEventListener('message', onMessage)
    return () => window.removeEventListener('message', onMessage)
  }, [id, project, busy])

  const parsedSpec = useMemo(() => {
    if (!specDraft) return null
    try {
      return JSON.parse(specDraft) as {
        applicationName?: string
        description?: string
        users?: string[]
        screens?: string[]
        features?: string[]
        businessRules?: string[]
      }
    } catch {
      return null
    }
  }, [specDraft])

  const previewSrcDoc = useMemo(
    () => (files.length > 0 ? buildPreviewHtml(files) : ''),
    [files],
  )

  const activeFile = useMemo(
    () => files.find((f) => f.filePath === activeFilePath) ?? files[0],
    [files, activeFilePath],
  )

  if (loading) return <div className="p-8 text-sm text-slate-400">Loading project workspace...</div>
  if (!project) return <div className="p-8 text-sm text-rose-300">{error || 'Project not found.'}</div>

  const specApproved = Boolean(project.latestSpecification?.isApproved)

  const tabButton = (key: TabKey, label: string, icon: React.ReactNode) => (
    <button
      onClick={() => setTab(key)}
      className={`inline-flex items-center gap-2 border-b-2 px-4 py-2.5 text-xs font-semibold transition ${
        tab === key
          ? 'border-emerald-400 text-emerald-300'
          : 'border-transparent text-slate-400 hover:text-slate-200'
      }`}
    >
      {icon}
      {label}
    </button>
  )

  return (
    <div className="flex h-screen flex-col">
      {/* Header */}
      <div className="border-b border-slate-800 bg-[#0B1120] px-6 pt-4">
        <div className="flex flex-wrap items-center justify-between gap-3 pb-3">
          <div>
            <div className="flex items-center gap-2.5">
              <h1 className="text-lg font-bold text-white">{project.projectName}</h1>
              <StatusBadge status={project.status} />
              {project.latestVersion > 0 && (
                <span className="rounded bg-slate-800 px-2 py-0.5 text-[11px] font-mono text-slate-300">
                  v{project.latestVersion}
                </span>
              )}
            </div>
            <p className="mt-0.5 max-w-3xl truncate text-xs text-slate-400">{project.description}</p>
          </div>
          <button
            onClick={() => setTab('enterprise')}
            className="inline-flex items-center gap-2 rounded-lg border border-violet-500/40 bg-violet-500/15 px-3.5 py-2 text-xs font-semibold text-violet-200 hover:bg-violet-500/25"
          >
            <ShieldCheck className="h-4 w-4" />
            Upgrade to Enterprise
          </button>
        </div>

        <div className="flex gap-1 overflow-x-auto">
          {tabButton('stage1', '1. Prompt & Clarify', <Sparkles className="h-3.5 w-3.5" />)}
        </div>
      </div>

      {/* Feedback Banner */}
      {(busy || error || notice) && (
        <div className="border-b border-slate-800 px-6 py-2.5 text-xs">
          {busy && (
            <div className="flex items-center gap-2 text-sky-300">
              <Loader2 className="h-3.5 w-3.5 animate-spin" /> {busy}
            </div>
          )}
          {error && (
            <div className="flex items-start justify-between gap-3 rounded-lg border border-rose-500/30 bg-rose-500/10 p-2.5 text-rose-300">
              <span className="whitespace-pre-wrap">{error}</span>
              <button
                type="button"
                onClick={() => setError(null)}
                aria-label="Dismiss error"
                title="Dismiss"
                className="shrink-0 rounded p-0.5 text-rose-300 hover:bg-rose-500/20 hover:text-white"
              >
                <X className="h-3.5 w-3.5" />
              </button>
            </div>
          )}
          {notice && !error && !busy && (
            <div className="flex items-start justify-between gap-3 rounded-lg border border-emerald-500/30 bg-emerald-500/10 p-2.5 text-emerald-300">
              <span>{notice}</span>
              <button
                type="button"
                onClick={() => setNotice(null)}
                aria-label="Dismiss notification"
                title="Dismiss"
                className="shrink-0 rounded p-0.5 text-emerald-300 hover:bg-emerald-500/20 hover:text-white"
              >
                <X className="h-3.5 w-3.5" />
              </button>
            </div>
          )}
        </div>
      )}

      {/* Content */}
      <div className="flex-1 overflow-auto">
        {tab === 'stage1' && (
          <div className="mx-auto max-w-4xl space-y-6 p-6">
            <div className="rounded-xl border border-slate-800 bg-[#0F172A] p-5">
              <h2 className="text-sm font-semibold text-white">Stage 1: Requirement Analysis</h2>
              <p className="mt-1 text-xs text-slate-400">
                Describe your app in plain English. Nori calls AI to surface ambiguities and ask targeted clarifying questions.
              </p>
              <textarea
                value={prompt}
                onChange={(e) => setPrompt(e.target.value)}
                rows={4}
                className="mt-3 w-full rounded-lg border border-slate-700 bg-slate-950 p-3 text-sm text-white outline-none focus:border-emerald-500"
              />
              <div className="mt-3 flex gap-3">
                <button
                  disabled={Boolean(busy)}
                  onClick={handleAnalyze}
                  className="inline-flex items-center gap-2 rounded-lg bg-emerald-500 px-4 py-2 text-xs font-semibold text-slate-950 hover:bg-emerald-400 disabled:opacity-50"
                >
                  <Sparkles className="h-3.5 w-3.5" />
                  Analyze Requirement
                </button>
                <button
                  disabled={Boolean(busy)}
                  onClick={handleGenerateSpec}
                  className="inline-flex items-center gap-2 rounded-lg border border-slate-700 bg-slate-800 px-4 py-2 text-xs font-semibold text-white hover:bg-slate-700 disabled:opacity-50"
                >
                  Generate Specification
                </button>
              </div>
            </div>

            {analysis && (
              <div className="rounded-xl border border-slate-800 bg-[#0F172A] p-5 space-y-4">
                <div>
                  <h3 className="text-sm font-semibold text-white">Clarification Questions</h3>
                  <p className="mt-1 text-xs text-slate-400">{analysis.summary}</p>
                </div>

                {analysis.ambiguities.length > 0 && (
                  <div className="rounded-lg border border-amber-500/20 bg-amber-500/5 p-3">
                    <div className="text-[11px] font-semibold uppercase tracking-wider text-amber-300">Ambiguities Found</div>
                    <ul className="mt-1.5 list-disc space-y-1 pl-4 text-xs text-amber-100/80">
                      {analysis.ambiguities.map((a, i) => (
                        <li key={i}>{a}</li>
                      ))}
                    </ul>
                  </div>
                )}

                <div className="space-y-4">
                  {analysis.questions.map((q) => (
                    <div key={q.id} className="rounded-lg border border-slate-800 bg-slate-950/60 p-4">
                      <div className="text-xs font-semibold text-white">{q.question}</div>
                      <div className="mt-0.5 text-[11px] text-slate-400">{q.rationale}</div>
                      <input
                        value={answers[q.id] || ''}
                        onChange={(e) => setAnswers((prev) => ({ ...prev, [q.id]: e.target.value }))}
                        placeholder="Type your answer..."
                        className="mt-2.5 w-full rounded-lg border border-slate-700 bg-slate-900 px-3 py-2 text-xs text-white outline-none focus:border-emerald-500"
                      />
                      {q.suggestedOptions.length > 0 && (
                        <div className="mt-2 flex flex-wrap gap-1.5">
                          {q.suggestedOptions.map((opt) => {
                            const selectedList = (answers[q.id] || '')
                              .split(',')
                              .map((s) => s.trim())
                              .filter(Boolean)
                            const isSelected = selectedList.some(
                              (s) => s.toLowerCase() === opt.toLowerCase(),
                            )
                            return (
                              <button
                                key={opt}
                                type="button"
                                onClick={() => {
                                  const next = isSelected
                                    ? selectedList.filter((s) => s.toLowerCase() !== opt.toLowerCase())
                                    : [...selectedList, opt]
                                  setAnswers((prev) => ({ ...prev, [q.id]: next.join(', ') }))
                                }}
                                className={`rounded-full border px-2.5 py-1 text-[11px] transition ${
                                  isSelected
                                    ? 'border-emerald-400 bg-emerald-500/20 text-emerald-200 font-medium'
                                    : 'border-slate-700 bg-slate-900 text-slate-300 hover:border-emerald-500/50 hover:text-emerald-300'
                                }`}
                              >
                                {opt}
                              </button>
                            )
                          })}
                        </div>
                      )}
                    </div>
                  ))}
                </div>

                <div>
                  <label className="mb-1 block text-xs font-medium text-slate-300">Extra Notes (Optional)</label>
                  <input
                    value={extraNotes}
                    onChange={(e) => setExtraNotes(e.target.value)}
                    placeholder="Any additional constraints or preferences..."
                    className="w-full rounded-lg border border-slate-700 bg-slate-950 px-3 py-2 text-xs text-white outline-none focus:border-emerald-500"
                  />
                </div>

                <button
                  disabled={Boolean(busy)}
                  onClick={handleGenerateSpec}
                  className="inline-flex items-center gap-2 rounded-lg bg-emerald-500 px-4 py-2 text-xs font-semibold text-slate-950 hover:bg-emerald-400 disabled:opacity-50"
                >
                  Save Answers & Generate Specification
                </button>
              </div>
            )}
          </div>
        )}

        {tab === 'spec' && (
          <div className="mx-auto max-w-5xl p-6 space-y-4">
            <div className="flex flex-wrap items-center justify-between gap-3">
              <div>
                <h2 className="text-sm font-semibold text-white">Specification Review & Approval Gate</h2>
                <p className="text-xs text-slate-400">
                  Edit the JSON specification below. Code generation is blocked until you explicitly confirm.
                </p>
              </div>
              <div className="flex items-center gap-2">
                {specApproved ? (
                  <span className="inline-flex items-center gap-1.5 rounded-full bg-emerald-500/15 px-3 py-1 text-xs font-semibold text-emerald-300 border border-emerald-500/30">
                    <CheckCircle2 className="h-3.5 w-3.5" /> Confirmed
                  </span>
                ) : (
                  <span className="rounded-full bg-amber-500/15 px-3 py-1 text-xs font-semibold text-amber-300 border border-amber-500/30">
                    Awaiting Confirmation
                  </span>
                )}
              </div>
            </div>

            {project.latestSpecification && parsedSpec ? (
              <>
                <div className="space-y-4 rounded-xl border border-slate-800 bg-[#0F172A] p-6">
                  <div>
                    <h3 className="text-base font-bold text-white">{parsedSpec.applicationName || project.projectName}</h3>
                    <p className="mt-1 text-xs text-slate-300">{parsedSpec.description}</p>
                  </div>

                  <div className="grid gap-4 md:grid-cols-2">
                    <div className="rounded-lg border border-slate-800 bg-slate-950/60 p-4">
                      <div className="text-[11px] font-semibold uppercase tracking-wider text-emerald-300">Who Uses It</div>
                      <div className="mt-2 flex flex-wrap gap-1.5">
                        {(parsedSpec.users || []).map((u) => (
                          <span key={u} className="rounded-full bg-emerald-500/15 px-2.5 py-0.5 text-xs text-emerald-200">{u}</span>
                        ))}
                      </div>
                    </div>

                    <div className="rounded-lg border border-slate-800 bg-slate-950/60 p-4">
                      <div className="text-[11px] font-semibold uppercase tracking-wider text-sky-300">Screens</div>
                      <ul className="mt-2 list-disc space-y-1 pl-4 text-xs text-slate-300">
                        {(parsedSpec.screens || []).map((s) => (
                          <li key={s}>{s}</li>
                        ))}
                      </ul>
                    </div>

                    <div className="rounded-lg border border-slate-800 bg-slate-950/60 p-4">
                      <div className="text-[11px] font-semibold uppercase tracking-wider text-indigo-300">Key Features</div>
                      <ul className="mt-2 list-disc space-y-1 pl-4 text-xs text-slate-300">
                        {(parsedSpec.features || [])
                          .filter((f) => !/role[-\s]?based access control|\brbac\b/i.test(f))
                          .map((f) => (
                            <li key={f}>{f}</li>
                          ))}
                      </ul>
                    </div>

                    <div className="rounded-lg border border-slate-800 bg-slate-950/60 p-4">
                      <div className="text-[11px] font-semibold uppercase tracking-wider text-amber-300">Business Rules</div>
                      <ul className="mt-2 list-disc space-y-1 pl-4 text-xs text-slate-300">
                        {(parsedSpec.businessRules || []).map((r) => (
                          <li key={r}>{r}</li>
                        ))}
                      </ul>
                    </div>
                  </div>
                </div>
                <div className="flex flex-wrap gap-3">
                  <button
                    type="button"
                    onClick={() => setTab('stage1')}
                    className="rounded-lg border border-slate-700 bg-slate-800 px-4 py-2 text-xs font-semibold text-white hover:bg-slate-700"
                  >
                    Refine Answers
                  </button>
                  <button
                    disabled={Boolean(busy)}
                    onClick={handleApproveSpec}
                    className="inline-flex items-center gap-2 rounded-lg bg-emerald-500 px-4 py-2 text-xs font-semibold text-slate-950 hover:bg-emerald-400"
                  >
                    <CheckCircle2 className="h-4 w-4" />
                    Confirm Specification
                  </button>
                </div>
              </>
            ) : (
              <div className="rounded-xl border border-slate-800 bg-[#0F172A] p-8 text-center text-xs text-slate-400">
                No specification yet. Go to <strong>1. Prompt & Clarify</strong> to generate one first.
              </div>
            )}
          </div>
        )}

        {tab === 'workspace' && (
          <div className="flex h-full flex-col">
            <div className="flex flex-wrap items-center justify-between gap-2 border-b border-slate-800 bg-[#0F172A] px-4 py-2">
              <div className="flex items-center gap-2">
                <button
                  disabled={Boolean(busy) || !specApproved}
                  onClick={handleGenerateApp}
                  className="inline-flex items-center gap-1.5 rounded-lg bg-emerald-500 px-3 py-1.5 text-xs font-semibold text-slate-950 hover:bg-emerald-400 disabled:opacity-40"
                >
                  <Play className="h-3.5 w-3.5" />
                  {project.latestVersion > 0 ? 'Regenerate Prototype' : 'Generate Application'}
                </button>
                {project.latestVersion > 0 && (
                  <button
                    disabled={Boolean(busy)}
                    onClick={handleRebuild}
                    className="inline-flex items-center gap-1.5 rounded-lg border border-slate-700 bg-slate-800 px-3 py-1.5 text-xs font-medium text-white hover:bg-slate-700"
                  >
                    <RefreshCw className="h-3.5 w-3.5" />
                    Rebuild Preview
                  </button>
                )}
                {!specApproved && (
                  <span className="text-[11px] text-amber-300">Confirm the specification in Tab 2 first.</span>
                )}
              </div>
              {project.previewUrl && (
                <a
                  href={project.previewUrl}
                  target="_blank"
                  rel="noreferrer"
                  className="inline-flex items-center gap-1 text-xs text-sky-400 hover:underline"
                >
                  {project.previewUrl}
                  <ExternalLink className="h-3 w-3" />
                </a>
              )}
            </div>

            {/* Full-width Live UI Preview (renders directly in browser via Babel/React UMD when no local Vite URL exists) */}
            <div className="flex flex-1 flex-col bg-slate-950 min-h-[520px]">
              <div className="flex items-center justify-between border-b border-slate-800 px-3 py-1.5 text-[11px] text-slate-400">
                <span>Live Preview</span>
                <button
                  onClick={() => setPreviewKey((k) => k + 1)}
                  className="inline-flex items-center gap-1 text-slate-300 hover:text-white"
                >
                  <RefreshCw className="h-3 w-3" /> Refresh
                </button>
              </div>
              {project.previewUrl ? (
                <iframe
                  key={`${project.previewUrl}-${previewKey}`}
                  src={project.previewUrl}
                  title="Nori Live Preview"
                  className="flex-1 w-full bg-white min-h-[500px]"
                />
              ) : previewSrcDoc ? (
                <iframe
                  key={`srcdoc-${previewKey}-${files.length}`}
                  srcDoc={previewSrcDoc}
                  sandbox="allow-scripts allow-forms allow-modals"
                  title="Nori Live Preview"
                  className="flex-1 w-full bg-slate-950 min-h-[500px]"
                />
              ) : (
                <div className="flex flex-1 items-center justify-center p-6 text-center text-xs text-slate-500">
                  Click <strong className="mx-1 text-slate-300">Generate Application</strong> after confirming the spec to render your live UI preview.
                </div>
              )}
            </div>

            {/* Follow-up Chat Bar */}
            <form onSubmit={handleFollowUp} className="flex items-center gap-2 border-t border-slate-800 bg-[#0B1120] p-3">
              <MessageSquare className="h-4 w-4 text-slate-400 shrink-0" />
              <input
                value={followUp}
                onChange={(e) => setFollowUp(e.target.value)}
                disabled={project.latestVersion === 0 || Boolean(busy)}
                placeholder="Describe the changes you want... (e.g. Add a department dropdown filter and employee count summary)"
                className="flex-1 rounded-lg border border-slate-700 bg-slate-950 px-3 py-2 text-xs text-white outline-none focus:border-emerald-500 disabled:opacity-50"
              />
              <button
                disabled={project.latestVersion === 0 || Boolean(busy) || !followUp.trim()}
                className="inline-flex items-center gap-1.5 rounded-lg bg-emerald-500 px-4 py-2 text-xs font-semibold text-slate-950 hover:bg-emerald-400 disabled:opacity-40"
              >
                <Send className="h-3.5 w-3.5" />
                Apply Change
              </button>
            </form>
          </div>
        )}

        {tab === 'enterprise' && (
          <div className="mx-auto max-w-5xl space-y-6 p-6">
            <div className="flex flex-wrap items-center justify-between gap-4 rounded-xl border border-violet-500/30 bg-violet-500/10 p-5">
              <div>
                <h2 className="text-base font-bold text-white">Stage 3: Enterprise-Grade Upgrade</h2>
                <p className="mt-1 text-xs text-slate-300">
                  Distinct workflow generating a separated <code>frontend/</code> + <code>backend/</code> (ASP.NET Core + PostgreSQL EF Core + JWT/RBAC + AuditLog), OpenAPI contract, xUnit starter test, GitHub Actions CI, Docker Compose, security scan, and downloadable ZIP.
                </p>
              </div>
              <div className="flex gap-2">
                <button
                  disabled={Boolean(busy)}
                  onClick={handleEnterpriseUpgrade}
                  className="inline-flex items-center gap-2 rounded-lg bg-violet-500 px-4 py-2.5 text-xs font-semibold text-white hover:bg-violet-400 disabled:opacity-50"
                >
                  <ShieldCheck className="h-4 w-4" />
                  Run Enterprise Upgrade
                </button>
                {project.upgrades.some((u) => u.hasZip) && id && (
                  <a
                    href={NoriApi.downloadEnterpriseZipUrl(id)}
                    className="inline-flex items-center gap-2 rounded-lg border border-emerald-500/40 bg-emerald-500/15 px-4 py-2.5 text-xs font-semibold text-emerald-300 hover:bg-emerald-500/25"
                  >
                    <Download className="h-4 w-4" />
                    Download ZIP
                  </a>
                )}
              </div>
            </div>

            <div className="rounded-xl border border-slate-800 bg-[#0F172A] p-5">
              <h3 className="text-xs font-semibold uppercase tracking-wider text-violet-300">
                What Enterprise Grade Includes (Minimum Standard)
              </h3>
              <ul className="mt-3 grid gap-2 md:grid-cols-2 text-xs text-slate-200">
                {[
                  'Authentication and role-based access (including SuperAdmin)',
                  'A production database with migrations (PostgreSQL, not in-memory or file storage)',
                  'Separate frontend and backend services with defined API contracts',
                  'Automated tests and a build pipeline (CI)',
                  'Security checks on generated code: secrets, dependencies, input validation',
                  'Logging, error handling, and audit trail',
                  'Deployable to the customer’s own cloud or on-premise environment',
                  'Exportable source code in a repository the customer owns',
                ].map((item) => (
                  <li key={item} className="flex items-start gap-2 rounded-lg border border-slate-800 bg-slate-950/60 px-3 py-2">
                    <CheckCircle2 className="mt-0.5 h-3.5 w-3.5 shrink-0 text-emerald-400" />
                    <span>{item}</span>
                  </li>
                ))}
              </ul>
            </div>

            {upgradeReport && (
              <div className="space-y-4">
                <div className="rounded-lg border border-amber-500/30 bg-amber-500/10 p-3 text-xs text-amber-200 flex items-start gap-2">
                  <ShieldAlert className="h-4 w-4 shrink-0 mt-0.5" />
                  <span>{upgradeReport.disclaimer}</span>
                </div>

                <div className="grid gap-3 md:grid-cols-2">
                  {upgradeReport.items.map((item) => (
                    <div key={item.area} className="rounded-xl border border-slate-800 bg-[#0F172A] p-4">
                      <div className="flex items-center justify-between gap-2">
                        <span className="text-xs font-semibold text-white">{item.area}</span>
                        <span
                          className={`rounded-full px-2 py-0.5 text-[10px] font-semibold ${
                            item.status === 'Implemented' || item.status === 'Passed' || item.status === 'Generated'
                              ? 'bg-emerald-500/15 text-emerald-300'
                              : 'bg-sky-500/15 text-sky-300'
                          }`}
                        >
                          {item.status}
                        </span>
                      </div>
                      <p className="mt-1.5 text-xs text-slate-400">{item.details}</p>
                      {item.requiresHumanReview && (
                        <div className="mt-2 text-[10px] font-medium text-amber-300">Requires engineering review before production</div>
                      )}
                    </div>
                  ))}
                </div>

                {upgradeReport.securityFindings.length > 0 && (
                  <div className="rounded-xl border border-rose-500/30 bg-rose-500/10 p-4">
                    <h3 className="text-xs font-semibold text-rose-300">Security Scan Findings</h3>
                    <ul className="mt-1.5 list-disc pl-4 text-xs text-rose-200">
                      {upgradeReport.securityFindings.map((f, i) => (
                        <li key={i}>{f}</li>
                      ))}
                    </ul>
                  </div>
                )}

                <div className="rounded-xl border border-slate-800 bg-[#0F172A] p-4">
                  <h3 className="text-xs font-semibold text-white">Recommended Next Steps</h3>
                  <ul className="mt-2 list-disc space-y-1 pl-4 text-xs text-slate-400">
                    {upgradeReport.nextSteps.map((s, i) => (
                      <li key={i}>{s}</li>
                    ))}
                  </ul>
                </div>
              </div>
            )}
          </div>
        )}

        {tab === 'history' && (
          <div className="mx-auto max-w-5xl space-y-6 p-6">
            <div className="rounded-xl border border-slate-800 bg-[#0F172A] p-5">
              <h2 className="text-sm font-semibold text-white mb-3">Project Versions</h2>
              {project.versions.length === 0 ? (
                <p className="text-xs text-slate-400">No versions saved yet.</p>
              ) : (
                <div className="space-y-2">
                  {project.versions.map((v) => (
                    <div key={v.id} className="flex items-center justify-between rounded-lg border border-slate-800 bg-slate-950/60 px-3 py-2 text-xs">
                      <span>
                        <strong className="text-emerald-400 font-mono">v{v.versionNumber}</strong> — {v.summary}
                      </span>
                      <span className="text-slate-500">{new Date(v.createdAt).toLocaleString()}</span>
                    </div>
                  ))}
                </div>
              )}
            </div>

            <div className="rounded-xl border border-slate-800 bg-[#0F172A] p-5">
              <h2 className="text-sm font-semibold text-white mb-3">Build History</h2>
              {project.builds.length === 0 ? (
                <p className="text-xs text-slate-400">No builds yet.</p>
              ) : (
                <div className="space-y-2">
                  {project.builds.map((b) => (
                    <div key={b.id} className="rounded-lg border border-slate-800 bg-slate-950/60 p-3 text-xs">
                      <div className="flex items-center justify-between">
                        <div className="flex items-center gap-2">
                          <StatusBadge status={b.buildStatus} />
                          <span className="font-mono text-slate-300">v{b.versionNumber}</span>
                          <span className="text-slate-500">{b.executionMode}</span>
                        </div>
                        <span className="text-slate-500">{new Date(b.createdAt).toLocaleString()}</span>
                      </div>
                      {b.errorMessage && (
                        <pre className="mt-2 max-h-32 overflow-auto rounded bg-rose-950/40 p-2 text-[11px] text-rose-300">
                          {b.errorMessage}
                        </pre>
                      )}
                    </div>
                  ))}
                </div>
              )}
            </div>
          </div>
        )}
      </div>
    </div>
  )
}
