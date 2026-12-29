export function StatusBadge({ status }: { status: string }) {
  const styles: Record<string, string> = {
    Draft: 'bg-slate-800 text-slate-300 border-slate-700',
    Clarifying: 'bg-sky-500/15 text-sky-300 border-sky-500/30',
    SpecReady: 'bg-indigo-500/15 text-indigo-300 border-indigo-500/30',
    SpecApproved: 'bg-emerald-500/15 text-emerald-300 border-emerald-500/30',
    Generating: 'bg-amber-500/15 text-amber-300 border-amber-500/30',
    Built: 'bg-emerald-500/20 text-emerald-300 border-emerald-500/40',
    Succeeded: 'bg-emerald-500/20 text-emerald-300 border-emerald-500/40',
    BuildFailed: 'bg-rose-500/15 text-rose-300 border-rose-500/30',
    Failed: 'bg-rose-500/15 text-rose-300 border-rose-500/30',
    EnterpriseUpgraded: 'bg-violet-500/20 text-violet-300 border-violet-500/40',
  }
  const cls = styles[status] || styles.Draft
  return (
    <span className={`inline-flex items-center rounded-full border px-2.5 py-0.5 text-[11px] font-medium ${cls}`}>
      {status}
    </span>
  )
}
