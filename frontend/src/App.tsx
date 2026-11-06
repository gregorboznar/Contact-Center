import { Navigate, Route, Routes } from "react-router-dom"

import { AdminShell } from "@/components/admin/admin-shell"
import { Toaster } from "@/components/ui/sonner"
import { AdminCallPage } from "@/pages/admin-call-page"
import { AdminDashboardPage } from "@/pages/admin-dashboard-page"
import { AdminSettingsPage } from "@/pages/admin-settings-page"
import { AdminSmsPage } from "@/pages/admin-sms-page"
import { AdminUsersPage } from "@/pages/admin-users-page"
import { LandingPage } from "@/pages/landing-page"
import { LoginPage } from "@/pages/login-page"
import { AuthProvider } from "@/providers/auth-provider"
import { BrowserPhoneProvider } from "@/providers/browser-phone-provider"
import { ProtectedRoute } from "@/routes/protected-route"

function App() {
  return (
    <AuthProvider>
      <BrowserPhoneProvider>
        <Routes>
          <Route path="/" element={<LandingPage />} />
          <Route path="/login" element={<LoginPage />} />

          <Route element={<ProtectedRoute requireAdmin />}>
            <Route path="/admin" element={<AdminShell />}>
              <Route index element={<AdminDashboardPage />} />
              <Route path="users" element={<AdminUsersPage />} />
              <Route path="call" element={<AdminCallPage />} />
              <Route path="sms" element={<AdminSmsPage />} />
              <Route path="settings" element={<AdminSettingsPage />} />
            </Route>
          </Route>

          <Route path="*" element={<Navigate to="/" replace />} />
        </Routes>
        <Toaster />
      </BrowserPhoneProvider>
    </AuthProvider>
  )
}

export { App }
