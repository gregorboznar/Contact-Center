import { useCallback, useEffect, useState } from "react"

import { api, getApiErrorMessage } from "@/api"
import { BrowserPhone } from "@/components/calls/browser-phone"
import { Badge } from "@/components/ui/badge"
import {
  Card,
  CardContent,
  CardDescription,
  CardHeader,
  CardTitle,
} from "@/components/ui/card"
import type { CallRecord } from "@/types/calls"
import { useBrowserPhone } from "@/providers/browser-phone-provider"

const dateTimeFormatter = new Intl.DateTimeFormat("sl-SI", {
  dateStyle: "short",
  timeStyle: "short",
})

function formatDateTime(value?: string | null) {
  if (!value) {
    return "—"
  }

  const date = new Date(value)
  return Number.isNaN(date.getTime()) ? "—" : dateTimeFormatter.format(date)
}

function formatDuration(totalSeconds?: number | null) {
  if (totalSeconds == null) {
    return "—"
  }

  const hours = Math.floor(totalSeconds / 3600)
  const minutes = Math.floor((totalSeconds % 3600) / 60)
  const seconds = totalSeconds % 60
  return [hours, minutes, seconds]
    .map((value) => value.toString().padStart(2, "0"))
    .join(":")
}

function getStatusClasses(status: string) {
  switch (status) {
    case "Connected":
      return "border-emerald-200 bg-emerald-50 text-emerald-700"
    case "OnHold":
      return "border-amber-200 bg-amber-50 text-amber-700"
    case "Completed":
      return "border-blue-200 bg-blue-50 text-blue-700"
    case "Calling":
    case "Ringing":
      return "border-amber-200 bg-amber-50 text-amber-700"
    case "Failed":
      return "border-red-200 bg-red-50 text-red-700"
    case "Missed":
    case "Declined":
    case "Busy":
      return "border-orange-200 bg-orange-50 text-orange-700"
    default:
      return "border-border bg-muted text-muted-foreground"
  }
}

function AdminCallPage() {
  const { callHistoryRevision } = useBrowserPhone()
  const [calls, setCalls] = useState<CallRecord[]>([])
  const [isLoading, setIsLoading] = useState(true)
  const [historyError, setHistoryError] = useState("")

  const loadCalls = useCallback(async () => {
    try {
      const { data } = await api.get<CallRecord[]>("/calls")
      setCalls(data)
      setHistoryError("")
    } catch (error) {
      setHistoryError(getApiErrorMessage(error, "Unable to load calls."))
    } finally {
      setIsLoading(false)
    }
  }, [])

  useEffect(() => {
    const timeoutId = window.setTimeout(() => void loadCalls(), 0)
    return () => window.clearTimeout(timeoutId)
  }, [callHistoryRevision, loadCalls])

  return (
    <div className="min-h-full bg-muted/30 p-6 lg:p-8">
      <div className="mx-auto max-w-7xl space-y-6">
        <div>
          <h1 className="text-2xl font-semibold text-foreground">
            Call management
          </h1>
          <p className="mt-1 text-sm text-muted-foreground">
            Place outbound browser calls and review recent call activity.
          </p>
        </div>

        <div className="grid items-start gap-6 lg:grid-cols-[380px_minmax(0,1fr)]">
          <BrowserPhone />

          <Card className="overflow-hidden">
            <CardHeader className="border-b">
              <CardTitle>Recent calls</CardTitle>
             
            </CardHeader>

            <CardContent className="p-0">
              {historyError ? (
                <div
                  role="alert"
                  className="m-6 rounded-lg border border-red-200 bg-red-50 px-3 py-2 text-sm text-red-700"
                >
                  {historyError}
                </div>
              ) : null}

              <div className="overflow-x-auto">
                <table className="min-w-full divide-y divide-border">
                  <thead className="bg-muted/50">
                    <tr>
                      <th className="px-6 py-3 text-left text-xs font-semibold uppercase tracking-wide text-muted-foreground">
                        Phone number
                      </th>
                      <th className="px-6 py-3 text-left text-xs font-semibold uppercase tracking-wide text-muted-foreground">
                        Extension
                      </th>
                      <th className="px-6 py-3 text-left text-xs font-semibold uppercase tracking-wide text-muted-foreground">
                        Direction
                      </th>
                      <th className="px-6 py-3 text-left text-xs font-semibold uppercase tracking-wide text-muted-foreground">
                        Status
                      </th>
                      <th className="px-6 py-3 text-left text-xs font-semibold uppercase tracking-wide text-muted-foreground">
                        Started
                      </th>
                      <th className="px-6 py-3 text-left text-xs font-semibold uppercase tracking-wide text-muted-foreground">
                        Ended
                      </th>
                      <th className="px-6 py-3 text-left text-xs font-semibold uppercase tracking-wide text-muted-foreground">
                        Talk time
                      </th>
                      <th className="px-6 py-3 text-left text-xs font-semibold uppercase tracking-wide text-muted-foreground">
                        Disposition
                      </th>
                    </tr>
                  </thead>

                  <tbody className="divide-y divide-border bg-card">
                    {isLoading ? (
                      <tr>
                        <td
                          colSpan={8}
                          className="px-6 py-12 text-center text-sm text-muted-foreground"
                        >
                          Loading call history...
                        </td>
                      </tr>
                    ) : calls.length === 0 ? (
                      <tr>
                        <td
                          colSpan={8}
                          className="px-6 py-12 text-center text-sm text-muted-foreground"
                        >
                          No calls have been placed yet.
                        </td>
                      </tr>
                    ) : (
                      calls.map((call) => (
                        <tr key={call.id} className="transition hover:bg-muted/30">
                          <td className="whitespace-nowrap px-6 py-4 text-sm font-medium text-foreground">
                            {call.phoneNumber}
                          </td>
                          <td className="whitespace-nowrap px-6 py-4 text-sm text-muted-foreground">
                            {call.agentExtension}
                          </td>
                          <td className="whitespace-nowrap px-6 py-4 text-sm text-muted-foreground">
                            {call.direction}
                          </td>
                          <td className="px-6 py-4">
                            <Badge className={getStatusClasses(call.status)}>
                              {call.status}
                            </Badge>
                            {call.errorMessage ? (
                              <p className="mt-1 max-w-52 text-xs text-red-600">
                                {call.errorMessage}
                              </p>
                            ) : null}
                          </td>
                          <td className="whitespace-nowrap px-6 py-4 text-sm text-muted-foreground">
                            {formatDateTime(call.startedAt ?? call.createdAt)}
                          </td>
                          <td className="whitespace-nowrap px-6 py-4 text-sm text-muted-foreground">
                            {formatDateTime(call.endedAt)}
                          </td>
                          <td className="whitespace-nowrap px-6 py-4 font-mono text-sm text-muted-foreground">
                            {formatDuration(call.talkDurationSeconds)}
                          </td>
                          <td className="whitespace-nowrap px-6 py-4 text-sm text-muted-foreground">
                            {call.disposition ?? "—"}
                          </td>
                        </tr>
                      ))
                    )}
                  </tbody>
                </table>
              </div>
            </CardContent>
          </Card>
        </div>
      </div>
    </div>
  )
}

export { AdminCallPage }
