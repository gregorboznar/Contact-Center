import { useCallback, useEffect, useMemo, useState, type FormEvent } from "react"
import {
  LoaderCircleIcon,
  MailCheckIcon,
  RefreshCwIcon,
  SendIcon,
} from "lucide-react"
import { toast } from "sonner"

import { api, getApiErrorMessage } from "@/api"
import { Badge } from "@/components/ui/badge"
import { Button } from "@/components/ui/button"
import {
  Card,
  CardContent,
  CardDescription,
  CardHeader,
  CardTitle,
} from "@/components/ui/card"
import { Input } from "@/components/ui/input"
import { Label } from "@/components/ui/label"
import { Tabs, TabsContent, TabsList, TabsTrigger } from "@/components/ui/tabs"
import { Textarea } from "@/components/ui/textarea"
import { isSlovenianMobile, normalizePhoneNumber } from "@/lib/phone-number"
import type { InboundSmsRecord, SmsRecord } from "@/types/sms"

const MAXIMUM_MESSAGE_LENGTH = 300
const SMS_POLL_INTERVAL_MS = 10_000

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

function getStatusClasses(status: SmsRecord["status"]) {
  switch (status) {
    case "Pending":
      return "border-border bg-muted text-muted-foreground"
    case "Sending":
      return "border-blue-200 bg-blue-50 text-blue-700"
    case "Queued":
      return "border-amber-200 bg-amber-50 text-amber-700"
    case "Sent":
      return "border-green-200 bg-green-50 text-green-700"
    case "Failed":
      return "border-red-200 bg-red-50 text-red-700"
    case "Unknown":
      return "border-orange-200 bg-orange-50 text-orange-700"
    default:
      return "border-border bg-muted text-muted-foreground"
  }
}

function AdminSmsPage() {
  const [phoneNumber, setPhoneNumber] = useState("")
  const [message, setMessage] = useState("")
  const [outgoingMessages, setOutgoingMessages] = useState<SmsRecord[]>([])
  const [inboxMessages, setInboxMessages] = useState<InboundSmsRecord[]>([])
  const [isOutgoingLoading, setIsOutgoingLoading] = useState(true)
  const [isInboxLoading, setIsInboxLoading] = useState(true)
  const [isInboxRefreshing, setIsInboxRefreshing] = useState(false)
  const [isSending, setIsSending] = useState(false)
  const [outgoingError, setOutgoingError] = useState("")
  const [inboxError, setInboxError] = useState("")

  const normalizedPhoneNumber = useMemo(
    () => normalizePhoneNumber(phoneNumber),
    [phoneNumber],
  )
  const trimmedMessage = message.trim()
  const canSend =
    isSlovenianMobile(normalizedPhoneNumber) &&
    trimmedMessage.length > 0 &&
    trimmedMessage.length <= MAXIMUM_MESSAGE_LENGTH &&
    !isSending
  const unreadCount = inboxMessages.filter((sms) => !sms.isRead).length

  const loadOutgoingMessages = useCallback(async () => {
    try {
      const { data } = await api.get<SmsRecord[]>("/sms/recent")
      setOutgoingMessages(data)
      setOutgoingError("")
    } catch (error) {
      setOutgoingError(getApiErrorMessage(error, "Unable to load SMS history."))
    } finally {
      setIsOutgoingLoading(false)
    }
  }, [])

  const loadInbox = useCallback(async (showRefreshing = false) => {
    if (showRefreshing) {
      setIsInboxRefreshing(true)
    }

    try {
      const { data } = await api.get<InboundSmsRecord[]>("/sms/inbox")
      setInboxMessages(data)
      setInboxError("")
    } catch (error) {
      setInboxError(getApiErrorMessage(error, "Unable to load the SMS inbox."))
    } finally {
      setIsInboxLoading(false)
      setIsInboxRefreshing(false)
    }
  }, [])

  useEffect(() => {
    const timeoutId = window.setTimeout(() => {
      void loadOutgoingMessages()
      void loadInbox()
    }, 0)
    const intervalId = window.setInterval(() => {
      void loadOutgoingMessages()
      void loadInbox()
    }, SMS_POLL_INTERVAL_MS)

    return () => {
      window.clearTimeout(timeoutId)
      window.clearInterval(intervalId)
    }
  }, [loadInbox, loadOutgoingMessages])

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()

    if (!canSend) {
      return
    }

    setIsSending(true)

    try {
      const { data } = await api.post<SmsRecord>("/sms/send", {
        phoneNumber: normalizedPhoneNumber,
        message: trimmedMessage,
      })

      if (data.status === "Pending") {
        toast.success("SMS added to queue")
        setPhoneNumber("")
        setMessage("")
      } else {
        toast.error(data.errorMessage ?? "Unable to add the SMS to the queue.")
      }
    } catch (error) {
      toast.error(getApiErrorMessage(error, "Unable to send the SMS."))
    } finally {
      await loadOutgoingMessages()
      setIsSending(false)
    }
  }

  async function markMessageRead(id: string) {
    try {
      const { data } = await api.post<InboundSmsRecord>(`/sms/inbox/${id}/read`)
      setInboxMessages((messages) =>
        messages.map((sms) => (sms.id === data.id ? data : sms)),
      )
    } catch (error) {
      toast.error(getApiErrorMessage(error, "Unable to mark the SMS as read."))
    }
  }

  return (
    <div className="min-h-full bg-muted/30 p-6 lg:p-8">
      <div className="mx-auto max-w-7xl space-y-6">
        <div>
          <h1 className="text-2xl font-semibold text-foreground">SMS messaging</h1>
          <p className="mt-1 text-sm text-muted-foreground">
            Send and receive SMS messages through the Yeastar TG100.
          </p>
        </div>

        <Tabs defaultValue="send" className="space-y-6">
          <TabsList className="grid h-auto w-full max-w-xl grid-cols-3">
            <TabsTrigger value="send">Send SMS</TabsTrigger>
            <TabsTrigger value="inbox">
              Inbox{unreadCount > 0 ? ` (${unreadCount})` : ""}
            </TabsTrigger>
            <TabsTrigger value="outgoing">Sent / Queued</TabsTrigger>
          </TabsList>

          <TabsContent value="send">
            <Card className="max-w-xl">
              <CardHeader>
                <CardTitle>Send SMS</CardTitle>
                <CardDescription>
                  Enter a Slovenian national mobile number and a message.
                </CardDescription>
              </CardHeader>

              <CardContent>
                <form className="space-y-5" onSubmit={handleSubmit}>
                  <div className="space-y-2">
                    <Label htmlFor="sms-phone-number">Phone number</Label>
                    <Input
                      id="sms-phone-number"
                      type="tel"
                      value={phoneNumber}
                      onChange={(event) => setPhoneNumber(event.target.value)}
                      placeholder="069 693 194"
                      autoComplete="tel"
                      disabled={isSending}
                    />
                    <p className="text-xs text-muted-foreground">
                      Use a nine-digit Slovenian number such as 069693194.
                    </p>
                  </div>

                  <div className="space-y-2">
                    <div className="flex items-center justify-between gap-4">
                      <Label htmlFor="sms-message">Message</Label>
                      <span className="text-xs tabular-nums text-muted-foreground">
                        {message.length}/{MAXIMUM_MESSAGE_LENGTH}
                      </span>
                    </div>
                    <Textarea
                      id="sms-message"
                      value={message}
                      onChange={(event) => setMessage(event.target.value)}
                      placeholder="Write your message..."
                      maxLength={MAXIMUM_MESSAGE_LENGTH}
                      rows={6}
                      disabled={isSending}
                    />
                  </div>

                  <Button type="submit" className="w-full" disabled={!canSend}>
                    {isSending ? (
                      <LoaderCircleIcon
                        className="animate-spin"
                        data-icon="inline-start"
                      />
                    ) : (
                      <SendIcon data-icon="inline-start" />
                    )}
                    {isSending ? "Adding..." : "Send SMS"}
                  </Button>
                </form>
              </CardContent>
            </Card>
          </TabsContent>

          <TabsContent value="inbox">
            <Card className="overflow-hidden">
              <CardHeader className="flex-row items-start justify-between gap-4 border-b">
                <div>
                  <CardTitle>Inbox</CardTitle>
                  <CardDescription className="mt-1">
                    The latest 50 inbound SMS messages. Refreshes every 10 seconds.
                  </CardDescription>
                </div>
                <Button
                  variant="outline"
                  size="sm"
                  onClick={() => void loadInbox(true)}
                  disabled={isInboxRefreshing}
                >
                  <RefreshCwIcon
                    className={isInboxRefreshing ? "animate-spin" : undefined}
                    data-icon="inline-start"
                  />
                  Refresh
                </Button>
              </CardHeader>

              <CardContent className="p-0">
                {inboxError ? (
                  <div
                    role="alert"
                    className="m-6 rounded-lg border border-red-200 bg-red-50 px-3 py-2 text-sm text-red-700"
                  >
                    {inboxError}
                  </div>
                ) : null}

                <div className="overflow-x-auto">
                  <table className="min-w-full divide-y divide-border">
                    <thead className="bg-muted/50">
                      <tr>
                        <th className="px-6 py-3 text-left text-xs font-semibold uppercase tracking-wide text-muted-foreground">
                          Sender
                        </th>
                        <th className="px-6 py-3 text-left text-xs font-semibold uppercase tracking-wide text-muted-foreground">
                          Message
                        </th>
                        <th className="px-6 py-3 text-left text-xs font-semibold uppercase tracking-wide text-muted-foreground">
                          Received
                        </th>
                        <th className="px-6 py-3 text-left text-xs font-semibold uppercase tracking-wide text-muted-foreground">
                          Port
                        </th>
                        <th className="px-6 py-3 text-left text-xs font-semibold uppercase tracking-wide text-muted-foreground">
                          Status
                        </th>
                        <th className="px-6 py-3 text-right text-xs font-semibold uppercase tracking-wide text-muted-foreground">
                          Action
                        </th>
                      </tr>
                    </thead>

                    <tbody className="divide-y divide-border bg-card">
                      {isInboxLoading ? (
                        <tr>
                          <td
                            colSpan={6}
                            className="px-6 py-12 text-center text-sm text-muted-foreground"
                          >
                            Loading inbox...
                          </td>
                        </tr>
                      ) : inboxMessages.length === 0 ? (
                        <tr>
                          <td
                            colSpan={6}
                            className="px-6 py-12 text-center text-sm text-muted-foreground"
                          >
                            No inbound SMS messages yet.
                          </td>
                        </tr>
                      ) : (
                        inboxMessages.map((sms) => (
                          <tr
                            key={sms.id}
                            className={sms.isRead ? "hover:bg-muted/30" : "bg-blue-50/40"}
                          >
                            <td className="whitespace-nowrap px-6 py-4 text-sm font-medium text-foreground">
                              {sms.sender}
                            </td>
                            <td className="min-w-64 px-6 py-4 text-sm text-foreground">
                              <p className="whitespace-pre-wrap break-words">{sms.content}</p>
                              {sms.total > 1 ? (
                                <p className="mt-1 text-xs text-muted-foreground">
                                  Part {sms.index} of {sms.total}
                                </p>
                              ) : null}
                            </td>
                            <td className="whitespace-nowrap px-6 py-4 text-sm text-muted-foreground">
                              {formatDateTime(sms.receivedAt)}
                            </td>
                            <td className="px-6 py-4 text-sm text-muted-foreground">
                              {sms.gsmPort}
                            </td>
                            <td className="px-6 py-4">
                              <Badge
                                className={
                                  sms.isRead
                                    ? "border-border bg-muted text-muted-foreground"
                                    : "border-blue-200 bg-blue-50 text-blue-700"
                                }
                              >
                                {sms.isRead ? "Read" : "Unread"}
                              </Badge>
                            </td>
                            <td className="px-6 py-4 text-right">
                              {!sms.isRead ? (
                                <Button
                                  variant="ghost"
                                  size="sm"
                                  onClick={() => void markMessageRead(sms.id)}
                                >
                                  <MailCheckIcon data-icon="inline-start" />
                                  Mark read
                                </Button>
                              ) : null}
                            </td>
                          </tr>
                        ))
                      )}
                    </tbody>
                  </table>
                </div>
              </CardContent>
            </Card>
          </TabsContent>

          <TabsContent value="outgoing">
            <Card className="overflow-hidden">
              <CardHeader className="border-b">
                <CardTitle>Sent / Queued</CardTitle>
                <CardDescription>
                  The latest 50 SMS messages. Delivery status refreshes every 10 seconds.
                </CardDescription>
              </CardHeader>

              <CardContent className="p-0">
                {outgoingError ? (
                  <div
                    role="alert"
                    className="m-6 rounded-lg border border-red-200 bg-red-50 px-3 py-2 text-sm text-red-700"
                  >
                    {outgoingError}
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
                          Message
                        </th>
                        <th className="px-6 py-3 text-left text-xs font-semibold uppercase tracking-wide text-muted-foreground">
                          Status
                        </th>
                        <th className="px-6 py-3 text-left text-xs font-semibold uppercase tracking-wide text-muted-foreground">
                          Created
                        </th>
                        <th className="px-6 py-3 text-left text-xs font-semibold uppercase tracking-wide text-muted-foreground">
                          Gateway
                        </th>
                        <th className="px-6 py-3 text-left text-xs font-semibold uppercase tracking-wide text-muted-foreground">
                          Final status
                        </th>
                        <th className="px-6 py-3 text-left text-xs font-semibold uppercase tracking-wide text-muted-foreground">
                          Error
                        </th>
                      </tr>
                    </thead>

                    <tbody className="divide-y divide-border bg-card">
                      {isOutgoingLoading ? (
                        <tr>
                          <td
                            colSpan={7}
                            className="px-6 py-12 text-center text-sm text-muted-foreground"
                          >
                            Loading SMS history...
                          </td>
                        </tr>
                      ) : outgoingMessages.length === 0 ? (
                        <tr>
                          <td
                            colSpan={7}
                            className="px-6 py-12 text-center text-sm text-muted-foreground"
                          >
                            No SMS messages have been sent yet.
                          </td>
                        </tr>
                      ) : (
                        outgoingMessages.map((sms) => (
                          <tr key={sms.id} className="transition hover:bg-muted/30">
                            <td className="whitespace-nowrap px-6 py-4 text-sm font-medium text-foreground">
                              {sms.phoneNumber}
                            </td>
                            <td className="min-w-64 px-6 py-4 text-sm text-foreground">
                              <p className="whitespace-pre-wrap break-words">
                                {sms.message}
                              </p>
                            </td>
                            <td className="px-6 py-4 align-top">
                              <Badge className={getStatusClasses(sms.status)}>
                                {sms.status}
                              </Badge>
                            </td>
                            <td className="whitespace-nowrap px-6 py-4 text-sm text-muted-foreground">
                              {formatDateTime(sms.createdAt)}
                            </td>
                            <td className="whitespace-nowrap px-6 py-4 text-sm text-muted-foreground">
                              {formatDateTime(sms.sentToGatewayAt)}
                            </td>
                            <td className="whitespace-nowrap px-6 py-4 text-sm text-muted-foreground">
                              {formatDateTime(sms.finalStatusAt)}
                            </td>
                            <td className="min-w-64 px-6 py-4 text-sm text-red-600">
                              {sms.errorMessage ?? "—"}
                            </td>
                          </tr>
                        ))
                      )}
                    </tbody>
                  </table>
                </div>
              </CardContent>
            </Card>
          </TabsContent>
        </Tabs>
      </div>
    </div>
  )
}

export { AdminSmsPage }
