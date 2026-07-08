import axios, { AxiosError, type AxiosRequestConfig, type InternalAxiosRequestConfig } from "axios"

export interface ApiRequestConfig<D = unknown> extends AxiosRequestConfig<D> {
  skipAuthRefresh?: boolean
  _retry?: boolean
}

interface ProblemDetails {
  detail?: string
  errors?: Record<string, string[]>
  title?: string
}

interface ApiClientConfig {
  getAccessToken: () => string | null
  refreshAccessToken: () => Promise<string | null>
  onAuthFailure: () => void | Promise<void>
}

const api = axios.create({
  baseURL: import.meta.env.VITE_API_BASE_URL ?? "/api",
  withCredentials: true,
})

let isConfigured = false

function isAuthRoute(url?: string) {
  return Boolean(
    url &&
      ["/auth/login", "/auth/refresh", "/auth/logout"].some((route) =>
        url.endsWith(route),
      ),
  )
}

export function configureApiClient(config: ApiClientConfig) {
  if (isConfigured) {
    return
  }

  api.interceptors.request.use((request) => {
    const token = config.getAccessToken()

    if (token) {
      request.headers.Authorization = `Bearer ${token}`
    }

    return request
  })

  api.interceptors.response.use(
    (response) => response,
    async (error: AxiosError) => {
      const request = error.config as (InternalAxiosRequestConfig &
        ApiRequestConfig) | null

      if (
        error.response?.status !== 401 ||
        !request ||
        request._retry ||
        request.skipAuthRefresh ||
        isAuthRoute(request.url)
      ) {
        return Promise.reject(error)
      }

      request._retry = true
      const refreshedToken = await config.refreshAccessToken()

      if (!refreshedToken) {
        await config.onAuthFailure()
        return Promise.reject(error)
      }

      request.headers.Authorization = `Bearer ${refreshedToken}`
      return api(request)
    },
  )

  isConfigured = true
}

export function getApiErrorMessage(error: unknown, fallback: string) {
  if (axios.isAxiosError(error)) {
    const data = error.response?.data as ProblemDetails | undefined
    return data?.detail ?? data?.title ?? fallback
  }

  if (error instanceof Error && error.message) {
    return error.message
  }

  return fallback
}

export function getValidationMessages(error: unknown) {
  if (!axios.isAxiosError(error)) {
    return [] as string[]
  }

  const data = error.response?.data as ProblemDetails | undefined
  if (!data?.errors) {
    return []
  }

  return Object.values(data.errors).flat()
}

export { api }
