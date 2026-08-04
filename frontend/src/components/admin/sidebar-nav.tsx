import {
  BlocksIcon,
  ClipboardListIcon,
  LayoutDashboardIcon,
  MessageSquareMoreIcon,
  PhoneIcon,
  
  SettingsIcon,
  ShieldCheckIcon,
  type LucideIcon,
} from "lucide-react"
import { NavLink, useLocation } from "react-router-dom"

import { Avatar, AvatarFallback } from "@/components/ui/avatar"
import { Button } from "@/components/ui/button"
import {
  Sidebar,
  SidebarContent,
  SidebarFooter,
  SidebarGroup,
  SidebarGroupContent,
  SidebarGroupLabel,
  SidebarHeader,
  SidebarMenu,
  SidebarMenuBadge,
  SidebarMenuButton,
  SidebarMenuItem,
} from "@/components/ui/sidebar"
import { useAuth } from "@/providers/auth-provider"

interface SidebarNavProps {
  onItemClick?: () => void
}

interface NavSection {
  label: string
  items: Array<{
    badge?: number
    end?: boolean
    href: string
    icon: LucideIcon
    label: string
  }>
}

const navigation: NavSection[] = [
  {
    label: "General",
    items: [
      { end: true, href: "/admin", icon: LayoutDashboardIcon, label: "Dashboard" },
    /*   { href: "/admin/tasks", icon: ClipboardListIcon, label: "Tasks" },
      { href: "/admin/apps", icon: BlocksIcon, label: "Apps" },
      { badge: 3, href: "/admin/chats", icon: MessageSquareMoreIcon, label: "Chats" }, */
      { href: "/admin/users", icon: ShieldCheckIcon, label: "Users" },
      { href: "/admin/call", icon: PhoneIcon, label: "Call" },
    ],
  },
  {
    label: "Other",
    items: [{ href: "/admin/settings", icon: SettingsIcon, label: "Settings" }],
  },
]

function getInitials(firstName?: string, lastName?: string, email?: string | null) {
  const initials = `${firstName?.[0] ?? ""}${lastName?.[0] ?? ""}`.trim().toUpperCase()

  if (initials) {
    return initials
  }

  return email?.slice(0, 2).toUpperCase() ?? "CC"
}

function SidebarNav({ onItemClick }: SidebarNavProps) {
  const location = useLocation()
  const { logout, user } = useAuth()

  return (
     <Sidebar collapsible="icon">
      <SidebarHeader>
        <div className="flex h-12 items-center gap-2 px-2 group-data-[collapsible=icon]:justify-center group-data-[collapsible=icon]:px-0">
        <div className="flex size-8 shrink-0 items-center justify-center rounded-lg bg-primary text-primary-foreground">
          <ShieldCheckIcon className="size-5" />
        </div>

          <div className="min-w-0 group-data-[collapsible=icon]:hidden">
            <p className="truncate text-base font-semibold leading-none text-foreground">
             {/*  ContactCenter */} Ticklio
            </p>
            <p className="truncate text-xs text-muted-foreground">Admin dashboard</p>
          </div>
        </div>
      </SidebarHeader>

      <SidebarContent>
        {navigation.map((section) => (
          <SidebarGroup key={section.label}>
            <SidebarGroupLabel>{section.label}</SidebarGroupLabel>

            <SidebarGroupContent>
              <SidebarMenu>
                {section.items.map((item) => {
                  const isActive = item.end
                    ? location.pathname === item.href
                    : location.pathname.startsWith(item.href)

                  return (
                    <SidebarMenuItem key={item.href}>
                      <SidebarMenuButton
                        render={
                          <NavLink to={item.href} end={item.end} onClick={onItemClick} />
                        }
                        isActive={isActive}
                        tooltip={item.label}
                      >
                        <item.icon />
                        <span>{item.label}</span>
                      </SidebarMenuButton>

                      {item.badge ? <SidebarMenuBadge>{item.badge}</SidebarMenuBadge> : null}
                    </SidebarMenuItem>
                  )
                })}
              </SidebarMenu>
            </SidebarGroupContent>
          </SidebarGroup>
        ))}
      </SidebarContent>

      <SidebarFooter>
        <div className="rounded-xl border bg-background p-3 group-data-[collapsible=icon]:border-0 group-data-[collapsible=icon]:p-0">
          <div className="flex items-center gap-3">
            <Avatar>
              <AvatarFallback>
                {getInitials(user?.firstName, user?.lastName ?? undefined, user?.email)}
              </AvatarFallback>
            </Avatar>

            <div className="min-w-0 group-data-[collapsible=icon]:hidden">
              <p className="truncate text-sm font-medium text-foreground">
                {user?.firstName} {user?.lastName}
              </p>
              <p className="truncate text-xs text-muted-foreground">{user?.email}</p>
            </div>
          </div>

          <Button
            className="mt-3 w-full group-data-[collapsible=icon]:hidden"
            variant="outline"
            onClick={() => void logout()}
          >
            Sign out
          </Button>
        </div>
      </SidebarFooter>
    </Sidebar>
  )
}

export { SidebarNav }
