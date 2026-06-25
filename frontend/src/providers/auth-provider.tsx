import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useMemo,
  useRef,
  useState,
  type PropsWithChildren,
} from "react"
import { useNavigate } from "react-router-dom"

import { api, configureApiClient, type ApiRequestConfig } from "@/api"
import type { AuthResponse, AuthenticatedUser } from "@/types/auth"

interface AuthContextValue {
  accessToken: string | null
  isAuthenticated: boolean
  isBootstrapping: boolean
  login: (email: string, password: string) => Promise<void>
  logout: () => Promise<void>
  refreshSession: (redirectOnFailure?: boolean) => Promise<string | null>
  user: AuthenticatedUser | null
}

const AuthContext = createContext<AuthContextValue | null>(null)

function AuthProvider({ children }: PropsWithChildren) {
  const navigate = useNavigate()
  const [accessToken, setAccessToken] = useState<string | null>(null)
  const [isBootstrapping, setIsBootstrapping] = useState(true)
  const [user, setUser] = useState<AuthenticatedUser | null>(null)

  const accessTokenRef = useRef<string | null>(null)
  const refreshPromiseRef = useRef<Promise<string | null> | null>(null)

  const syncSession = useCallback((session: AuthResponse | null) => {
    const nextToken = session?.accessToken ?? null
    accessTokenRef.current = nextToken
    setAccessToken(nextToken)
    setUser(session?.user ?? null)
  }, [])

  const handleAuthFailure = useCallback(() => {
    syncSession(null)
    navigate("/login", { replace: true })
  }, [navigate, syncSession])

  const refreshSession = useCallback(
    async (redirectOnFailure = true) => {
      if (refreshPromiseRef.current) {
        return refreshPromiseRef.current
      }

      refreshPromiseRef.current = (async () => {
        try {
          const response = await api.post<AuthResponse>(
            "/auth/refresh",
            undefined,
            { skipAuthRefresh: true } as ApiRequestConfig,
          )

          syncSession(response.data as AuthResponse)
          return (response.data as AuthResponse).accessToken
        } catch {
          syncSession(null)

          if (redirectOnFailure) {
            navigate("/login", { replace: true })
          }

          return null
        } finally {
          refreshPromiseRef.current = null
        }
      })()

      return refreshPromiseRef.current
    },
    [navigate, syncSession],
  )

  const login = useCallback(
    async (email: string, password: string) => {
      const { data } = await api.post<AuthResponse>(
        "/auth/login",
        { email, password },
        { skipAuthRefresh: true } as ApiRequestConfig,
      )

      syncSession(data as AuthResponse)
    },
    [syncSession],
  )

  const logout = useCallback(async () => {
    try {
      await api.post(
        "/auth/logout",
        undefined,
        { skipAuthRefresh: true } as ApiRequestConfig,
      )
    } finally {
      syncSession(null)
      navigate("/login", { replace: true })
    }
  }, [navigate, syncSession])

  useEffect(() => {
    configureApiClient({
      getAccessToken: () => accessTokenRef.current,
      refreshAccessToken: () => refreshSession(false),
      onAuthFailure: handleAuthFailure,
    })
  }, [handleAuthFailure, refreshSession])

  useEffect(() => {
    void refreshSession(false).finally(() => {
      setIsBootstrapping(false)
    })
  }, [refreshSession])

  const value = useMemo<AuthContextValue>(
    () => ({
      accessToken,
      isAuthenticated: Boolean(accessToken && user),
      isBootstrapping,
      login,
      logout,
      refreshSession,
      user,
    }),
    [accessToken, isBootstrapping, login, logout, refreshSession, user],
  )

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>
}

function useAuth() {
  const context = useContext(AuthContext)

  if (!context) {
    throw new Error("useAuth must be used inside AuthProvider")
  }

  return context
}

export { AuthProvider, useAuth }
