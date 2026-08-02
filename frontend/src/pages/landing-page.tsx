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
          </div>

          <Link
            to={isAuthenticated ? "/admin" : "/login"}
            className={cn(buttonVariants({ variant: "default", size: "lg" }))}
          >
            {isAuthenticated ? "Open admin" : "Sign in"}
            <ArrowRightIcon data-icon="inline-end" />
          </Link>
        </header>
      </div>
    </div>
  )
}

export { LandingPage }
