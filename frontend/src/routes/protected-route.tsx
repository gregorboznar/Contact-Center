import { Navigate, Outlet, useLocation } from "react-router-dom"

import { useAuth } from "@/providers/auth-provider"

interface ProtectedRouteProps {
  requireAdmin?: boolean
}

function ProtectedRoute({ requireAdmin = false }: ProtectedRouteProps) {
  const { accessToken, isBootstrapping, user } = useAuth()
  const location = useLocation()

  if (isBootstrapping) {
    return (
      <div className="flex min-h-screen items-center justify-center bg-background text-sm text-muted-foreground">
        Restoring your session...
      </div>
    )
  }

  if (!accessToken || !user) {
    return <Navigate to="/login" replace state={{ from: location }} />
  }

  if (requireAdmin && !user.roles.includes("Admin")) {
    return <Navigate to="/" replace />
  }

  return <Outlet />
}

export { ProtectedRoute }
