import { SearchIcon } from "lucide-react"
import { useMemo, useState } from "react"
import { Link, Outlet, useLocation } from "react-router-dom"

import { SidebarNav } from "@/components/admin/sidebar-nav"
import { ThemeToggle } from "@/components/theme-toggle"
import { Avatar, AvatarFallback } from "@/components/ui/avatar"
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuGroup,
  DropdownMenuItem,
  DropdownMenuLabel,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu"
import { Input } from "@/components/ui/input"
import { SidebarInset, SidebarProvider, SidebarTrigger } from "@/components/ui/sidebar"
import { useAuth } from "@/providers/auth-provider"
import { useBrowserPhone } from "@/providers/browser-phone-provider"

const routes = [
  { end: true, href: "/admin", label: "Dashboard" },
  { href: "/admin/users", label: "Users" },
  { href: "/admin/settings", label: "Settings" },
  { href: "/admin/call", label: "Call" },
  { href: "/admin/sms", label: "SMS" },
]

function findCurrentRoute(pathname: string) {
  return (
    routes.find((route) => route.href !== "/admin" && pathname.startsWith(route.href)) ??
    routes.find((route) => route.href === pathname) ??
    routes[0]
  )
}

function getInitials(firstName?: string, lastName?: string, email?: string | null) {
  const initials = `${firstName?.[0] ?? ""}${lastName?.[0] ?? ""}`.trim().toUpperCase()

  if (initials) {
    return initials
  }

  return email?.slice(0, 2).toUpperCase() ?? "CC"
}

function AdminShell() {
  const location = useLocation()
  const { logout, user } = useAuth()
  const { hasPersistentCallBar } = useBrowserPhone()
  const [searchValue, setSearchValue] = useState("")

  const currentRoute = useMemo(() => findCurrentRoute(location.pathname), [location.pathname])
  const displayName = [user?.firstName, user?.lastName].filter(Boolean).join(" ") || user?.email

  return (
    <SidebarProvider>
      <SidebarNav />

      <SidebarInset>
        <header className="border-b bg-background/95">
          <div className="mx-auto flex w-full flex-col gap-4 p-4">
            <div className="flex items-center justify-between gap-4">
              <div className="flex min-w-0 items-center gap-3">
                <SidebarTrigger />

                <div className="min-w-0">
                  <p className="truncate text-sm text-muted-foreground">Admin</p>
                  <h2 className="truncate text-base font-semibold text-foreground">
                    {currentRoute.label}
                  </h2>
                </div>
              </div>

              <div className="flex items-center gap-2">
                <div className="hidden items-center gap-3 md:flex">
                <div className="relative w-72">
                  <SearchIcon className="pointer-events-none absolute left-3 top-1/2 size-4 -translate-y-1/2 text-muted-foreground" />

                  <Input
                    className="h-8 pl-9 pr-10"
                    placeholder="Search"
                    value={searchValue}
                    onChange={(event) => setSearchValue(event.target.value)}
                  />
                </div>

                <ThemeToggle />

                <DropdownMenu>
                  <DropdownMenuTrigger className="rounded-full outline-none focus-visible:ring-2 focus-visible:ring-ring/30">
                    <Avatar className="cursor-pointer">
                      <AvatarFallback>
                        {getInitials(user?.firstName, user?.lastName ?? undefined, user?.email)}
                      </AvatarFallback>
                    </Avatar>
                  </DropdownMenuTrigger>

                  <DropdownMenuContent align="end" className="w-56">
                    <DropdownMenuGroup>
                      <DropdownMenuLabel className="font-normal">
                        <div className="flex flex-col gap-1">
                          <p className="text-sm font-medium text-foreground">{displayName}</p>
                          <p className="text-xs text-muted-foreground">{user?.email}</p>
                        </div>
                      </DropdownMenuLabel>
                    </DropdownMenuGroup>

                    <DropdownMenuSeparator />

                    <DropdownMenuGroup>
                      <DropdownMenuItem render={<Link to="/admin/settings" />}>
                        Profile
                       
                      </DropdownMenuItem>
                   {/*    <DropdownMenuItem>
                        Billing
                      
                      </DropdownMenuItem>
                      <DropdownMenuItem render={<Link to="/admin/settings" />}>
                        Settings
                       
                      </DropdownMenuItem> */}
                    </DropdownMenuGroup>

                    <DropdownMenuSeparator />

                    <DropdownMenuItem variant="destructive" onClick={() => void logout()}>
                      Sign out
                    </DropdownMenuItem>
                  </DropdownMenuContent>
                </DropdownMenu>
                </div>
              </div>
            </div>
          </div>
        </header>

        <main className={hasPersistentCallBar ? "flex-1 pb-28" : "flex-1"}>
          <div className="mx-auto w-full max-w-7xl px-6 py-6 lg:px-8 lg:py-8">
            <Outlet />
          </div>
        </main>
      </SidebarInset>
    </SidebarProvider>
  )
}

export { AdminShell }
