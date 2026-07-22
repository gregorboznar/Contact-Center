import {
  LoaderCircleIcon,
  PencilIcon,
  PlusIcon,
  PowerIcon,
  PowerOffIcon,
  SearchIcon,
  ShieldCheckIcon,
} from "lucide-react"
import { startTransition, useDeferredValue, useEffect, useMemo, useState } from "react"

import { api, getApiErrorMessage, getValidationMessages } from "@/api"
import type {
  AdminUser,
  CreateAdminUserRequest,
  UpdateAdminUserRequest,
} from "@/types/admin-users"
import { Badge } from "@/components/ui/badge"
import { Avatar, AvatarFallback } from "@/components/ui/avatar"
import { Button } from "@/components/ui/button"
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card"
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog"
import { Input } from "@/components/ui/input"
import { Label } from "@/components/ui/label"
import { Checkbox } from "@/components/ui/checkbox"

type UserMode = "create" | "edit"

interface UserFormState {
  email: string
  firstName: string
  isActive: boolean
  isAdmin: boolean
  lastName: string
  password: string
}

const emptyFormState: UserFormState = {
  email: "",
  firstName: "",
  isActive: true,
  isAdmin: false,
  lastName: "",
  password: "",
}

function getInitials(user: AdminUser) {
  const initials = `${user.firstName?.[0] ?? ""}${user.lastName?.[0] ?? ""}`
    .trim()
    .toUpperCase()

  if (initials) {
    return initials
  }

  return user.email.slice(0, 2).toUpperCase()
}

function AdminUsersPage() {
  const [mode, setMode] = useState<UserMode>("create")
  const [open, setOpen] = useState(false)
  const [selectedUserId, setSelectedUserId] = useState<string | null>(null)
  const [loadError, setLoadError] = useState("")
  const [formError, setFormError] = useState("")
  const [form, setForm] = useState<UserFormState>(emptyFormState)
  const [isLoading, setIsLoading] = useState(true)
  const [isSaving, setIsSaving] = useState(false)
  const [statusUserId, setStatusUserId] = useState<string | null>(null)
  const [searchValue, setSearchValue] = useState("")
  const [users, setUsers] = useState<AdminUser[]>([])

  const deferredSearchValue = useDeferredValue(searchValue)

  useEffect(() => {
    void loadUsers()
  }, [])

  const filteredUsers = useMemo(() => {
    const term = deferredSearchValue.trim().toLowerCase()

    if (!term) {
      return users
    }

    return users.filter((user) =>
      [user.email, user.firstName, user.lastName ?? ""].some((value) =>
        value.toLowerCase().includes(term),
      ),
    )
  }, [deferredSearchValue, users])

  async function loadUsers() {
    try {
      const { data } = await api.get<AdminUser[]>("/admin/users")
      startTransition(() => {
        setUsers(data)
        setLoadError("")
      })
    } catch (error) {
      setLoadError(getApiErrorMessage(error, "Unable to load users."))
    } finally {
      setIsLoading(false)
    }
  }

  function handleCreateOpen() {
    setMode("create")
    setSelectedUserId(null)
    setForm(emptyFormState)
    setFormError("")
    setOpen(true)
  }

  function handleEditOpen(user: AdminUser) {
    setMode("edit")
    setSelectedUserId(user.id)
    setForm({
      email: user.email,
      firstName: user.firstName,
      isActive: user.isActive,
      isAdmin: user.isAdmin,
      lastName: user.lastName ?? "",
      password: "",
    })
    setFormError("")
    setOpen(true)
  }

  async function handleSave() {
    setIsSaving(true)
    setFormError("")

    try {
      if (mode === "create") {
        const payload: CreateAdminUserRequest = {
          email: form.email.trim(),
          firstName: form.firstName.trim(),
          isAdmin: form.isAdmin,
          lastName: form.lastName.trim() || null,
          password: form.password,
        }

        await api.post("/admin/users", payload)
      } else if (selectedUserId) {
        const payload: UpdateAdminUserRequest = {
          email: form.email.trim(),
          firstName: form.firstName.trim(),
          isActive: form.isActive,
          isAdmin: form.isAdmin,
          lastName: form.lastName.trim() || null,
        }

        await api.put(`/admin/users/${selectedUserId}`, payload)
      }

      setOpen(false)
      await loadUsers()
    } catch (error) {
      setFormError(
        getValidationMessages(error)[0] ??
          getApiErrorMessage(error, "Unable to save the user."),
      )
    } finally {
      setIsSaving(false)
    }
  }

  async function handleToggleActive(user: AdminUser, shouldActivate: boolean) {
    const actionLabel = shouldActivate ? "Activate" : "Deactivate"

    if (!window.confirm(`${actionLabel} ${user.email}?`)) {
      return
    }

    setStatusUserId(user.id)

    try {
      await api.post(`/admin/users/${user.id}/${shouldActivate ? "activate" : "deactivate"}`)
      await loadUsers()
    } catch (error) {
      setLoadError(getApiErrorMessage(error, "Unable to update user status."))
    } finally {
      setStatusUserId(null)
    }
  }

  return (
    <div className="flex flex-col gap-6">
      <div className="flex flex-col gap-2">
        <h1 className="text-3xl font-semibold tracking-tight text-foreground">Users</h1>
      </div>

      <Card>
        <CardHeader className="gap-4 md:flex-row md:items-center md:justify-between">
          <div className="flex flex-col gap-1">
            <CardTitle>Workspace members</CardTitle>
            <CardDescription>
              Search by name or email, update roles, and control account access.
            </CardDescription>
          </div>

          <div className="flex flex-col gap-3 sm:flex-row">
            <div className="relative">
              <SearchIcon className="pointer-events-none absolute left-3 top-1/2 size-4 -translate-y-1/2 text-muted-foreground" />
              <Input
                className="w-full pl-9 sm:w-72"
                placeholder="Search users"
                value={searchValue}
                onChange={(event) => setSearchValue(event.target.value)}
              />
            </div>

            <Button onClick={handleCreateOpen}>
              <PlusIcon data-icon="inline-start" />
              New user
            </Button>
          </div>
        </CardHeader>

        <CardContent className="flex flex-col gap-4">
          {loadError ? (
            <div className="rounded-lg border border-destructive/20 bg-destructive/10 px-3 py-2 text-sm text-destructive">
              {loadError}
            </div>
          ) : null}

          {isLoading ? (
            <div className="flex items-center gap-2 rounded-lg border bg-muted/60 px-4 py-6 text-sm text-muted-foreground">
              <LoaderCircleIcon className="size-4 animate-spin" />
              Loading users...
            </div>
          ) : filteredUsers.length === 0 ? (
            <div className="rounded-xl border border-dashed px-4 py-10 text-center text-sm text-muted-foreground">
              No users match your current search.
            </div>
          ) : (
            <div className="overflow-hidden rounded-xl border">
              <div className="w-full overflow-x-auto">
                <table className="w-full caption-bottom text-sm">
                  <thead className="[&_tr]:border-b">
                    <tr className="border-b border-border transition-colors hover:bg-muted/50">
                      <th className="h-11 px-4 text-left align-middle text-xs font-medium uppercase tracking-wide text-muted-foreground">
                        User
                      </th>
                      <th className="h-11 px-4 text-left align-middle text-xs font-medium uppercase tracking-wide text-muted-foreground">
                        Status
                      </th>
                      <th className="h-11 px-4 text-left align-middle text-xs font-medium uppercase tracking-wide text-muted-foreground">
                        Role
                      </th>
                      <th className="h-11 px-4 text-left align-middle text-xs font-medium uppercase tracking-wide text-muted-foreground">
                        Created
                      </th>
                      <th className="h-11 px-4 text-right align-middle text-xs font-medium uppercase tracking-wide text-muted-foreground">
                        Actions
                      </th>
                    </tr>
                  </thead>

                  <tbody className="[&_tr:last-child]:border-0">
                    {filteredUsers.map((user) => (
                      <tr key={user.id} className="border-b border-border transition-colors hover:bg-muted/50">
                        <td className="px-4 py-4 align-middle">
                          <div className="flex items-center gap-3">
                            <Avatar>
                              <AvatarFallback>{getInitials(user)}</AvatarFallback>
                            </Avatar>
                            <div>
                              <div className="font-medium text-foreground">
                                {user.firstName} {user.lastName}
                              </div>
                              <div className="text-sm text-muted-foreground">{user.email}</div>
                            </div>
                          </div>
                        </td>
                        <td className="px-4 py-4 align-middle">
                          <Badge variant={user.isActive ? "success" : "muted"}>
                            {user.isActive ? "Active" : "Inactive"}
                          </Badge>
                        </td>
                        <td className="px-4 py-4 align-middle">
                          <Badge variant={user.isAdmin ? "default" : "secondary"}>
                            {user.isAdmin ? "Admin" : "User"}
                          </Badge>
                        </td>
                        <td className="px-4 py-4 align-middle text-muted-foreground">
                          {new Date(user.createdAt).toLocaleDateString()}
                        </td>
                        <td className="px-4 py-4 align-middle">
                          <div className="flex justify-end gap-2">
                            <Button size="sm" variant="outline" onClick={() => handleEditOpen(user)}>
                              <PencilIcon data-icon="inline-start" />
                              Edit
                            </Button>
                            <Button
                              size="sm"
                              variant={user.isActive ? "secondary" : "outline"}
                              disabled={statusUserId === user.id}
                              onClick={() => void handleToggleActive(user, !user.isActive)}
                            >
                              {user.isActive ? (
                                <PowerOffIcon data-icon="inline-start" />
                              ) : (
                                <PowerIcon data-icon="inline-start" />
                              )}
                              {user.isActive ? "Deactivate" : "Activate"}
                            </Button>
                          </div>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </div>
          )}
        </CardContent>
      </Card>

      <Dialog open={open} onOpenChange={setOpen}>
        <DialogContent className="max-w-2xl">
          <DialogHeader>
            <DialogTitle>{mode === "create" ? "Create user" : "Edit user"}</DialogTitle>
            <DialogDescription>
              {mode === "create"
                ? "Add a new account and optionally grant administrator access."
                : "Update profile details, status, and administrator access."}
            </DialogDescription>
          </DialogHeader>

          <div className="mt-6 grid gap-4 md:grid-cols-2">
          

            <div className="flex flex-col gap-2">
              <Label htmlFor="user-first-name">First name</Label>
              <Input
                id="user-first-name"
                value={form.firstName}
                onChange={(event) =>
                  setForm((current) => ({ ...current, firstName: event.target.value }))
                }
              />
            </div>

            <div className="flex flex-col gap-2">
              <Label htmlFor="user-last-name">Last name</Label>
              <Input
                id="user-last-name"
                value={form.lastName}
                onChange={(event) =>
                  setForm((current) => ({ ...current, lastName: event.target.value }))
                }
              />
            </div>
              <div className="flex flex-col gap-2">
              <Label htmlFor="user-email">Email</Label>
              <Input
                id="user-email"
                value={form.email}
                onChange={(event) =>
                  setForm((current) => ({ ...current, email: event.target.value }))
                }
              />
            </div>

            {mode === "create" ? (
              <div className="flex flex-col gap-2">
                <Label htmlFor="user-password">Temporary password</Label>
                <Input
                  id="user-password"
                  type="password"
                  value={form.password}
                  onChange={(event) =>
                    setForm((current) => ({ ...current, password: event.target.value }))
                  }
                />
              </div>
            ) : null}
          </div>

          <div className="mt-5 flex flex-col gap-4 rounded-xl border bg-muted/40 p-4">
            <label className="flex items-center gap-3 text-sm text-foreground">
              <Checkbox
                checked={form.isAdmin}
                onCheckedChange={(checked) =>
                  setForm((current) => ({ ...current, isAdmin: checked }))
                }
              />
              <span className="inline-flex items-center gap-2">
                <ShieldCheckIcon className="size-4 text-muted-foreground" />
                Grant administrator access
              </span>
            </label>

            {mode === "edit" ? (
              <label className="flex items-center gap-3 text-sm text-foreground">
                <Checkbox
                  checked={form.isActive}
                  onCheckedChange={(checked) =>
                    setForm((current) => ({ ...current, isActive: checked }))
                  }
                />
                Account is active
              </label>
            ) : null}
          </div>

          {formError ? (
            <div className="mt-4 rounded-lg border border-destructive/20 bg-destructive/10 px-3 py-2 text-sm text-destructive">
              {formError}
            </div>
          ) : null}

          <DialogFooter className="mt-6">
            <Button variant="outline" onClick={() => setOpen(false)}>
              Cancel
            </Button>
            <Button disabled={isSaving} onClick={() => void handleSave()}>
              {isSaving ? (
                <LoaderCircleIcon className="size-4 animate-spin" data-icon="inline-start" />
              ) : (
                <PlusIcon data-icon="inline-start" />
              )}
              {mode === "create" ? "Create user" : "Save changes"}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </div>
  )
}

export { AdminUsersPage }
