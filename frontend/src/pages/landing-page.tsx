import { ArrowRightIcon, ShieldCheckIcon, UsersIcon } from "lucide-react"
import { Link } from "react-router-dom"

import { buttonVariants } from "@/components/ui/button"
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card"
import { cn } from "@/lib/utils"
import { useAuth } from "@/providers/auth-provider"

function LandingPage() {
  const { isAuthenticated } = useAuth()

  return (
    <div className="min-h-screen bg-muted/30">
      <div className="mx-auto flex min-h-screen max-w-7xl flex-col px-4 py-10 sm:px-6 lg:px-8">
        <header className="flex flex-col gap-6 rounded-2xl border bg-background p-8 shadow-sm lg:flex-row lg:items-start lg:justify-between">
          <div>
            <p className="text-sm font-medium uppercase tracking-[0.3em] text-muted-foreground">
              ContactCenter
            </p>
            <h1 className="mt-3 max-w-2xl text-4xl font-semibold tracking-tight text-foreground sm:text-6xl">
              Secure admin operations for your support team.
            </h1>
            <p className="mt-4 max-w-2xl text-base text-muted-foreground">
              A compact shadcn-style workspace for authentication, user management, and future support operations.
            </p>
          </div>

          <Link
            to={isAuthenticated ? "/admin" : "/login"}
            className={cn(buttonVariants({ variant: "default", size: "lg" }))}
          >
            {isAuthenticated ? "Open admin" : "Sign in"}
            <ArrowRightIcon data-icon="inline-end" />
          </Link>
        </header>

        <div className="mt-8 grid gap-6 lg:grid-cols-[1.5fr_1fr]">
          <Card>
            <CardHeader>
              <CardTitle className="text-3xl">Authentication first</CardTitle>
              <CardDescription className="max-w-xl">
                This first release focuses on hardened Identity, short-lived JWT
                access tokens, rotating refresh cookies, and administrator access
                control.
              </CardDescription>
            </CardHeader>
            <CardContent className="grid gap-4 sm:grid-cols-2">
              <div className="rounded-xl border bg-muted/40 p-5">
                <ShieldCheckIcon className="size-5 text-foreground" />
                <p className="mt-4 text-lg font-medium text-foreground">Cookie-based refresh</p>
                <p className="mt-2 text-sm text-muted-foreground">
                  The refresh token stays in an HttpOnly cookie instead of browser
                  storage.
                </p>
              </div>
              <div className="rounded-xl border bg-muted/40 p-5">
                <UsersIcon className="size-5 text-foreground" />
                <p className="mt-4 text-lg font-medium text-foreground">Admin user management</p>
                <p className="mt-2 text-sm text-muted-foreground">
                  Create, update, activate, and deactivate users from one admin
                  workspace.
                </p>
              </div>
            </CardContent>
          </Card>

          <Card>
            <CardHeader>
              <CardTitle>What is included</CardTitle>
              <CardDescription>
                The scope is intentionally narrow so the auth foundation is clean
                and production-oriented.
              </CardDescription>
            </CardHeader>
            <CardContent className="space-y-3 text-sm text-muted-foreground">
              <p>Identity with PostgreSQL persistence</p>
              <p>JWT access tokens with 15-minute lifetime</p>
              <p>Rotating refresh tokens with revocation tracking</p>
              <p>Admin dashboard and user directory</p>
            </CardContent>
          </Card>
        </div>
      </div>
    </div>
  )
}

export { LandingPage }
