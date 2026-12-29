import React from 'react'

interface ErrorBoundaryState {
  hasError: boolean
  message: string
}

export class ErrorBoundary extends React.Component<{ children: React.ReactNode }, ErrorBoundaryState> {
  state: ErrorBoundaryState = { hasError: false, message: '' }

  static getDerivedStateFromError(error: Error): ErrorBoundaryState {
    return { hasError: true, message: error.message || 'An unexpected UI error occurred.' }
  }

  componentDidCatch(error: Error) {
    // Hook point for production error monitoring (e.g. Sentry / App Insights).
    console.error('Nori ErrorBoundary caught error:', error)
  }

  render() {
    if (this.state.hasError) {
      return (
        <div className="flex min-h-screen items-center justify-center bg-[#090D16] p-6 text-slate-100">
          <div className="max-w-md rounded-xl border border-rose-500/30 bg-[#0F172A] p-6 text-center">
            <h1 className="text-lg font-bold text-white">Something went wrong</h1>
            <p className="mt-2 text-xs text-rose-300">{this.state.message}</p>
            <button
              onClick={() => window.location.reload()}
              className="mt-4 rounded-lg bg-emerald-500 px-4 py-2 text-xs font-semibold text-slate-950 hover:bg-emerald-400"
            >
              Reload Nori
            </button>
          </div>
        </div>
      )
    }
    return this.props.children
  }
}
