import React, { createContext, useContext, useState } from 'react'
import type { AuthResponse } from '../types'

interface AuthContextValue {
  user: Omit<AuthResponse, 'token'> | null
  token: string | null
  setAuth: (auth: AuthResponse) => void
  logout: () => void
}

const AuthContext = createContext<AuthContextValue | null>(null)

export function AuthProvider({ children }: { children: React.ReactNode }) {
  const [token, setToken] = useState<string | null>(() => localStorage.getItem('nori_token'))
  const [user, setUser] = useState<Omit<AuthResponse, 'token'> | null>(() => {
    const raw = localStorage.getItem('nori_user')
    return raw ? JSON.parse(raw) : null
  })

  const setAuth = (auth: AuthResponse) => {
    const { token: tok, ...rest } = auth
    localStorage.setItem('nori_token', tok)
    localStorage.setItem('nori_user', JSON.stringify(rest))
    setToken(tok)
    setUser(rest)
  }

  const logout = () => {
    localStorage.removeItem('nori_token')
    localStorage.removeItem('nori_user')
    setToken(null)
    setUser(null)
  }

  return <AuthContext.Provider value={{ user, token, setAuth, logout }}>{children}</AuthContext.Provider>
}

export function useAuth() {
  const ctx = useContext(AuthContext)
  if (!ctx) throw new Error('useAuth must be used inside AuthProvider')
  return ctx
}
