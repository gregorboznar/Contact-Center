import { useEffect, useState, type FormEvent } from "react"
import {
  CirclePauseIcon,
  CirclePlayIcon,
  Grid3X3Icon,
  LoaderCircleIcon,
  MicIcon,
  MicOffIcon,
  PhoneCallIcon,
  PhoneForwardedIcon,
  PhoneOffIcon,
} from "lucide-react"

import { Badge } from "@/components/ui/badge"
import { Button } from "@/components/ui/button"
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card"
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog"
import { Label } from "@/components/ui/label"
import { Textarea } from "@/components/ui/textarea"
import type { CallDirection, CallStatus } from "@/types/calls"

const dispositions = [
  "Resolved",
  "Follow up required",
  "Callback requested",
  "Interested",
  "Not interested",
  "Wrong number",
  "No answer",
  "Busy",
  "Voicemail",
  "Transferred",
] as const

type ActiveCallView = {
  contactName: string | null
  connectedAt: number | null
  direction: CallDirection
  phoneNumber: string
  status: CallStatus
}

type IncomingCallPopupProps = {
  callerName: string | null
  callerNumber: string
  isAnswering: boolean
  onAnswer: () => void
  onDecline: () => void
  onEnableSound: () => void
  ringtoneBlocked: boolean
}

type ActiveCallBarProps = {
  call: ActiveCallView
  isHoldPending: boolean
  isMuted: boolean
  onEnd: () => void
  onToggleHold: () => void
  onToggleMute: () => void
}

type WrapUpCallView = {
  callId: string
  contactName: string | null
  direction: CallDirection
  durationSeconds: number
  phoneNumber: string
}

type CallWrapUpDialogProps = {
  call: WrapUpCallView | null
  error: string
  isSaving: boolean
  onSave: (disposition: string, notes: string) => Promise<void>
}

function formatDuration(totalSeconds: number) {
  const seconds = Math.max(0, Math.floor(totalSeconds))
  const hours = Math.floor(seconds / 3600)
  const minutes = Math.floor((seconds % 3600) / 60)
  const remainingSeconds = seconds % 60

  return [hours, minutes, remainingSeconds]
    .map((value) => value.toString().padStart(2, "0"))
    .join(":")
}

function IncomingCallPopup({
  callerNumber,
  isAnswering,
  onAnswer,
  onDecline,
  onEnableSound,
  ringtoneBlocked,
}: IncomingCallPopupProps) {
  return (
    <Card className="fixed right-4 top-4 z-[100] w-[calc(100%-2rem)] max-w-sm border-primary/30 shadow-2xl">
      <CardHeader className="gap-0 p-4 pb-3">
        <div className="flex items-center gap-3">
          <span className="relative flex size-10 items-center justify-center rounded-full bg-primary/10 text-primary">
            <span className="absolute inset-0 animate-ping rounded-full bg-primary/20" />
            <PhoneCallIcon className="relative size-5" />
          </span>
          <div className="min-w-0">
            <CardTitle className="text-base">Incoming call</CardTitle>
            {/*
            {callerName ? (
              <p className="truncate text-sm font-medium text-foreground">
                {callerName}
              </p>
            ) : null}
            */}
            <p className="truncate text-sm text-muted-foreground">{callerNumber}</p>
          </div>
        </div>
      </CardHeader>
      <CardContent className="grid grid-cols-2 gap-2 p-4 pt-0">
        {ringtoneBlocked ? (
          <Button
            type="button"
            variant="ghost"
            size="sm"
            className="col-span-2"
            onClick={onEnableSound}
          >
            Enable ringtone sound
          </Button>
        ) : null}
        <Button
          type="button"
          className="bg-emerald-600 text-white hover:bg-emerald-700"
          onClick={onAnswer}
          disabled={isAnswering}
        >
          <PhoneCallIcon data-icon="inline-start" />
          {isAnswering ? "Answering..." : "Answer"}
        </Button>
        <Button
          type="button"
          variant="destructive"
          className="bg-red-600 text-white hover:bg-red-700"
          onClick={onDecline}
        >
          <PhoneOffIcon data-icon="inline-start" />
          Decline
        </Button>
      </CardContent>
    </Card>
  )
}

function ActiveCallBar({
  call,
  isHoldPending,
  isMuted,
  onEnd,
  onToggleHold,
  onToggleMute,
}: ActiveCallBarProps) {
  const [elapsedSeconds, setElapsedSeconds] = useState(0)

  useEffect(() => {
    if (!call.connectedAt) {
      return
    }

    const intervalId = window.setInterval(() => {
      setElapsedSeconds(Math.max(0, Math.floor((Date.now() - call.connectedAt!) / 1000)))
    }, 1000)
    return () => window.clearInterval(intervalId)
  }, [call.connectedAt])

  return (
    <div className="fixed inset-x-3 bottom-3 z-[90] mx-auto max-w-5xl rounded-2xl border bg-background/95 p-3 shadow-2xl backdrop-blur sm:p-4">
      <div className="flex flex-col gap-3 lg:flex-row lg:items-center lg:justify-between">
        <div className="flex min-w-0 items-center gap-3">
          <span className="flex size-10 shrink-0 items-center justify-center rounded-full bg-emerald-100 text-emerald-700">
            <PhoneCallIcon className="size-5" />
          </span>
          <div className="min-w-0">
            <div className="flex flex-wrap items-center gap-2">
              <p className="truncate font-semibold">
                {call.contactName || call.phoneNumber}
              </p>
              <Badge variant="secondary">{call.direction}</Badge>
              <Badge
                className={
                  call.status === "OnHold"
                    ? "border-amber-200 bg-amber-50 text-amber-700"
                    : "border-emerald-200 bg-emerald-50 text-emerald-700"
                }
              >
                {call.status}
              </Badge>
            </div>
            {call.contactName ? (
              <p className="text-sm text-muted-foreground">{call.phoneNumber}</p>
            ) : null}
          </div>
          <div className="ml-2 font-mono text-lg font-semibold tabular-nums">
            {formatDuration(elapsedSeconds)}
          </div>
        </div>

        <div className="flex flex-wrap items-center gap-2">
          <Button type="button" variant="outline" size="sm" onClick={onToggleMute}>
            {isMuted ? <MicIcon /> : <MicOffIcon />}
            {isMuted ? "Unmute" : "Mute"}
          </Button>
          <Button
            type="button"
            variant="outline"
            size="sm"
            onClick={onToggleHold}
            disabled={isHoldPending}
          >
            {isHoldPending ? (
              <LoaderCircleIcon className="animate-spin" />
            ) : call.status === "OnHold" ? (
              <CirclePlayIcon />
            ) : (
              <CirclePauseIcon />
            )}
            {call.status === "OnHold" ? "Resume" : "Hold"}
          </Button>
          <Button type="button" variant="outline" size="sm" disabled title="Coming soon">
            <Grid3X3Icon />
            Dialpad
          </Button>
          <Button type="button" variant="outline" size="sm" disabled title="Coming soon">
            <PhoneForwardedIcon />
            Transfer
          </Button>
          <Button type="button" variant="destructive" size="sm" onClick={onEnd}>
            <PhoneOffIcon />
            End Call
          </Button>
        </div>
      </div>
    </div>
  )
}

function CallWrapUpDialog({ call, error, isSaving, onSave }: CallWrapUpDialogProps) {
  const [disposition, setDisposition] = useState("")
  const [notes, setNotes] = useState("")

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()

    if (!disposition || isSaving) {
      return
    }

    await onSave(disposition, notes)
  }

  return (
    <Dialog open={Boolean(call)} dismissible={false}>
      <DialogContent className="max-w-lg">
        <DialogHeader>
          <DialogTitle>Call wrap-up</DialogTitle>
          <DialogDescription>
            Save the outcome before returning to available work.
          </DialogDescription>
        </DialogHeader>

        {call ? (
          <form className="mt-5 space-y-5" onSubmit={handleSubmit}>
            <div className="rounded-xl border bg-muted/30 p-4">
              <div className="flex flex-wrap items-center justify-between gap-2">
                <div>
                  <p className="font-medium">{call.contactName || call.phoneNumber}</p>
                  {call.contactName ? (
                    <p className="text-sm text-muted-foreground">{call.phoneNumber}</p>
                  ) : null}
                </div>
                <div className="text-right">
                  <Badge variant="secondary">{call.direction}</Badge>
                  <p className="mt-1 font-mono text-sm tabular-nums">
                    {formatDuration(call.durationSeconds)}
                  </p>
                </div>
              </div>
            </div>

            <div className="space-y-2">
              <Label htmlFor="call-disposition">Disposition</Label>
              <select
                id="call-disposition"
                className="h-10 w-full rounded-md border border-input bg-background px-3 text-sm outline-none focus-visible:ring-2 focus-visible:ring-ring/30"
                value={disposition}
                onChange={(event) => setDisposition(event.target.value)}
                disabled={isSaving}
                required
              >
                <option value="">Select an outcome</option>
                {dispositions.map((option) => (
                  <option key={option} value={option}>
                    {option}
                  </option>
                ))}
              </select>
            </div>

            <div className="space-y-2">
              <div className="flex items-center justify-between gap-3">
                <Label htmlFor="call-notes">Notes</Label>
                <span className="text-xs tabular-nums text-muted-foreground">
                  {notes.length}/4000
                </span>
              </div>
              <Textarea
                id="call-notes"
                value={notes}
                onChange={(event) => setNotes(event.target.value)}
                maxLength={4000}
                rows={5}
                disabled={isSaving}
                placeholder="Add context for the next agent or follow-up..."
              />
            </div>

            {error ? (
              <div
                role="alert"
                className="rounded-lg border border-red-200 bg-red-50 px-3 py-2 text-sm text-red-700"
              >
                {error}
              </div>
            ) : null}

            <DialogFooter>
              <Button type="submit" disabled={!disposition || isSaving}>
                {isSaving ? <LoaderCircleIcon className="animate-spin" /> : null}
                {isSaving ? "Saving..." : "Save & Finish"}
              </Button>
            </DialogFooter>
          </form>
        ) : null}
      </DialogContent>
    </Dialog>
  )
}

export {
  ActiveCallBar,
  CallWrapUpDialog,
  IncomingCallPopup,
  type ActiveCallView,
  type WrapUpCallView,
}
