import { LogInIcon, LoaderCircleIcon, ShieldCheckIcon } from "lucide-react"
import { useMemo, useState, type FormEvent } from "react"
import { Navigate, useLocation, useNavigate } from "react-router-dom"

import { getApiErrorMessage } from "@/api"
import { Button } from "@/components/ui/button"
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card"
import { Input } from "@/components/ui/input"
import { Label } from "@/components/ui/label"
import { useAuth } from "@/providers/auth-provider"

function LoginPage() {
  const { isAuthenticated, login } = useAuth()
  const location = useLocation()
  const navigate = useNavigate()

  const [error, setError] = useState("")
  const [isSubmitting, setIsSubmitting] = useState(false)
  const [email, setEmail] = useState("")
  const [password, setPassword] = useState("")

  const redirectTo = useMemo(
    () => location.state?.from?.pathname ?? "/admin",
    [location.state],
  )

  if (isAuthenticated) {
    return <Navigate replace to={redirectTo} />
  }

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setIsSubmitting(true)
    setError("")

    try {
      await login(email.trim(), password)
      navigate(redirectTo, { replace: true })
    } catch (submitError) {
      setError(getApiErrorMessage(submitError, "Unable to sign in."))
    } finally {
      setIsSubmitting(false)
    }
  }

  return (
    <div className="flex min-h-screen items-center justify-center bg-muted/30 px-4 py-10">
      <Card className="w-full max-w-md">
        <CardHeader className="gap-4">
          <div className="flex size-12 items-center justify-center rounded-xl bg-primary text-primary-foreground">
            <ShieldCheckIcon className="size-5" />
          </div>
          <div className="flex flex-col gap-1">
            <CardTitle className="text-2xl">Sign in</CardTitle>
            <CardDescription>
              Use your administrator account to access the ContactCenter dashboard.
            </CardDescription>
          </div>
        </CardHeader>

        <CardContent>
          <form className="flex flex-col gap-5" onSubmit={handleSubmit}>
            <div className="flex flex-col gap-2">
              <Label htmlFor="email">Email</Label>
              <Input
                autoComplete="email"
                className="h-10"
                id="email"
                onChange={(event) => setEmail(event.target.value)}
              />
            </div>

            <div className="flex flex-col gap-2">
              <Label htmlFor="password">Password</Label>
              <Input
                autoComplete="current-password"
                className="h-10"
                id="password"
                type="password"
                onChange={(event) => setPassword(event.target.value)}
              />
            </div>

            {error ? (
              <div className="rounded-lg border border-destructive/20 bg-destructive/10 px-3 py-2 text-sm text-destructive">
                {error}
              </div>
            ) : null}

            <Button className="h-10" disabled={isSubmitting} type="submit">
              {isSubmitting ? (
                <LoaderCircleIcon className="size-4 animate-spin" data-icon="inline-start" />
              ) : (
                <LogInIcon data-icon="inline-start" />
              )}
              Sign in
            </Button>
          </form>
        </CardContent>
      </Card>
    </div>
  )
}

export { LoginPage }
