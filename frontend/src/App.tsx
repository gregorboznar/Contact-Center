import { Route, Routes, Navigate } from "react-router-dom"

import { AdminShell } from "@/components/admin/admin-shell"
import { AdminDashboardPage } from "@/pages/admin-dashboard-page"
import { AdminPlaceholderPage } from "@/pages/admin-placeholder-page"
import { AdminUsersPage } from "@/pages/admin-users-page"
import { LandingPage } from "@/pages/landing-page"
import { LoginPage } from "@/pages/login-page"
import { AuthProvider } from "@/providers/auth-provider"
import { ProtectedRoute } from "@/routes/protected-route"

function App() {
  return (
    <AuthProvider>
      <Routes>
        <Route path="/" element={<LandingPage />} />
        <Route path="/login" element={<LoginPage />} />

        <Route element={<ProtectedRoute requireAdmin />}>
          <Route path="/admin" element={<AdminShell />}>
            <Route index element={<AdminDashboardPage />} />
            <Route
              path="tasks"
              element={
                <AdminPlaceholderPage
                  title="Tasks"
                  description="Plan follow-ups, triage operations, and team ownership from a clean workspace surface."
                />
              }
            />
            <Route
              path="apps"
              element={
                <AdminPlaceholderPage
                  title="Apps"
                  description="Collect internal tools, integrations, and app-level controls in a consistent shadcn-admin layout."
                />
              }
            />
            <Route
              path="chats"
              element={
                <AdminPlaceholderPage
                  title="Chats"
                  description="Use this area for live conversations, inbox assignment, and queue health when the module is ready."
                />
              }
            />
            <Route path="users" element={<AdminUsersPage />} />
            <Route
              path="settings"
              element={
                <AdminPlaceholderPage
                  title="Settings"
                  description="Keep workspace preferences, integrations, and operational configuration in the same visual system."
                />
              }
            />
          </Route>
        </Route>

        <Route path="*" element={<Navigate to="/" replace />} />
      </Routes>
    </AuthProvider>
  )
}

export { App }
