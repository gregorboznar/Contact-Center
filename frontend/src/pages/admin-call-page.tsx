import { useCallback, useEffect, useState } from "react"
import {
  CopyIcon,
  FileAudioIcon,
  LoaderCircleIcon,
  PlayCircleIcon,
  RefreshCwIcon,
} from "lucide-react"

import { api, getApiErrorMessage } from "@/api"
import { BrowserPhone } from "@/components/calls/browser-phone"
import { Badge } from "@/components/ui/badge"
import { Button } from "@/components/ui/button"
import {
  Card,
  CardContent,
  CardHeader,
  CardTitle,
} from "@/components/ui/card"
import {
  Dialog,
  DialogContent,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog"
import type { CallRecord, CallTranscription } from "@/types/calls"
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

function getRecordingDuration(call: CallRecord) {
  if (call.recordingStartedAt && call.recordingEndedAt) {
    const startedAt = new Date(call.recordingStartedAt).getTime()
    const endedAt = new Date(call.recordingEndedAt).getTime()

    if (!Number.isNaN(startedAt) && !Number.isNaN(endedAt)) {
      return Math.max(0, Math.floor((endedAt - startedAt) / 1000))
    }
  }

  return call.talkDurationSeconds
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
  const [selectedRecording, setSelectedRecording] =
    useState<CallRecord | null>(null)
  const [recordingUrl, setRecordingUrl] = useState("")
  const [recordingError, setRecordingError] = useState("")
  const [isRecordingLoading, setIsRecordingLoading] = useState(false)
  const [isTranscriptionActionLoading, setIsTranscriptionActionLoading] =
    useState(false)
  const [transcriptionActionError, setTranscriptionActionError] = useState("")
  const [isTranscriptCopied, setIsTranscriptCopied] = useState(false)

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

  useEffect(() => {
    if (!selectedRecording) {
      return
    }

    const abortController = new AbortController()
    let objectUrl = ""

    void api
      .get<Blob>(`/calls/${selectedRecording.id}/recording`, {
        responseType: "blob",
        signal: abortController.signal,
      })
      .then(({ data }) => {
        objectUrl = URL.createObjectURL(data)
        setRecordingUrl(objectUrl)
      })
      .catch((error) => {
        if (abortController.signal.aborted) {
          return
        }

        setRecordingError(
          getApiErrorMessage(error, "The recording could not be loaded."),
        )
      })
      .finally(() => {
        if (!abortController.signal.aborted) {
          setIsRecordingLoading(false)
        }
      })

    return () => {
      abortController.abort()

      if (objectUrl) {
        URL.revokeObjectURL(objectUrl)
      }
    }
  }, [selectedRecording])

  const updateTranscription = useCallback(
    (callId: string, transcription: CallTranscription) => {
      setCalls((current) =>
        current.map((call) =>
          call.id === callId ? { ...call, transcription } : call,
        ),
      )
      setSelectedRecording((current) =>
        current?.id === callId ? { ...current, transcription } : current,
      )
    },
    [],
  )

  const selectedRecordingId = selectedRecording?.id
  const selectedTranscriptionStatus = selectedRecording?.transcription?.status

  useEffect(() => {
    if (
      !selectedRecordingId ||
      (selectedTranscriptionStatus !== "Pending" &&
        selectedTranscriptionStatus !== "Processing")
    ) {
      return
    }

    const abortController = new AbortController()
    let timeoutId: number | undefined

    const poll = async () => {
      try {
        const { data } = await api.get<CallTranscription>(
          `/calls/${selectedRecordingId}/transcription`,
          { signal: abortController.signal },
        )

        if (!abortController.signal.aborted) {
          updateTranscription(selectedRecordingId, data)

          if (data.status === "Pending" || data.status === "Processing") {
            timeoutId = window.setTimeout(() => void poll(), 2000)
          }
        }
      } catch (error) {
        if (!abortController.signal.aborted) {
          setTranscriptionActionError(
            getApiErrorMessage(
              error,
              "Unable to refresh the transcription status.",
            ),
          )
          timeoutId = window.setTimeout(() => void poll(), 5000)
        }
      }
    }

    timeoutId = window.setTimeout(() => void poll(), 2000)

    return () => {
      abortController.abort()

      if (timeoutId !== undefined) {
        window.clearTimeout(timeoutId)
      }
    }
  }, [
    selectedRecordingId,
    selectedTranscriptionStatus,
    updateTranscription,
  ])

  function openRecording(call: CallRecord) {
    setRecordingUrl("")
    setRecordingError("")
    setIsRecordingLoading(true)
    setTranscriptionActionError("")
    setIsTranscriptCopied(false)
    setSelectedRecording(call)
  }

  function closeRecording() {
    setSelectedRecording(null)
    setRecordingUrl("")
    setRecordingError("")
    setIsRecordingLoading(false)
    setIsTranscriptionActionLoading(false)
    setTranscriptionActionError("")
    setIsTranscriptCopied(false)
  }

  async function queueTranscription() {
    if (!selectedRecording) {
      return
    }

    setIsTranscriptionActionLoading(true)
    setTranscriptionActionError("")

    try {
      const { data } = await api.post<CallTranscription>(
        `/calls/${selectedRecording.id}/transcription`,
      )
      updateTranscription(selectedRecording.id, data)
    } catch (error) {
      setTranscriptionActionError(
        getApiErrorMessage(error, "Unable to queue the transcription."),
      )
    } finally {
      setIsTranscriptionActionLoading(false)
    }
  }

  async function copyTranscript() {
    const text = selectedRecording?.transcription?.text

    if (!text) {
      return
    }

    try {
      await navigator.clipboard.writeText(text)
      setIsTranscriptCopied(true)
      window.setTimeout(() => setIsTranscriptCopied(false), 2000)
    } catch (error) {
      setTranscriptionActionError(
        getApiErrorMessage(error, "Unable to copy the transcript."),
      )
    }
  }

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
                      <th className="px-6 py-3 text-left text-xs font-semibold uppercase tracking-wide text-muted-foreground">
                        Recording
                      </th>
                    </tr>
                  </thead>

                  <tbody className="divide-y divide-border bg-card">
                    {isLoading ? (
                      <tr>
                        <td
                          colSpan={9}
                          className="px-6 py-12 text-center text-sm text-muted-foreground"
                        >
                          Loading call history...
                        </td>
                      </tr>
                    ) : calls.length === 0 ? (
                      <tr>
                        <td
                          colSpan={9}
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
                          <td className="whitespace-nowrap px-6 py-4 text-sm">
                            {call.hasRecording ? (
                              <Button
                                type="button"
                                variant="outline"
                                size="sm"
                                onClick={() => openRecording(call)}
                              >
                                <PlayCircleIcon />
                                Play recording
                              </Button>
                            ) : (
                              <span className="text-muted-foreground">—</span>
                            )}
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

      <Dialog
        open={selectedRecording !== null}
        onOpenChange={(open) => {
          if (!open) {
            closeRecording()
          }
        }}
      >
        <DialogContent className="max-h-[85vh] max-w-2xl overflow-y-auto">
          <DialogHeader>
            <DialogTitle>Call recording</DialogTitle>
          </DialogHeader>

          {selectedRecording ? (
            <div className="mt-5 space-y-5">
              <dl className="grid grid-cols-2 gap-x-4 gap-y-3 rounded-xl border bg-muted/30 p-4 text-sm">
                <div>
                  <dt className="text-muted-foreground">Caller</dt>
                  <dd className="mt-1 font-medium text-foreground">
                    {selectedRecording.phoneNumber}
                  </dd>
                </div>
                <div>
                  <dt className="text-muted-foreground">Direction</dt>
                  <dd className="mt-1 font-medium text-foreground">
                    {selectedRecording.direction}
                  </dd>
                </div>
                <div>
                  <dt className="text-muted-foreground">Recorded</dt>
                  <dd className="mt-1 font-medium text-foreground">
                    {formatDateTime(
                      selectedRecording.recordingStartedAt ??
                        selectedRecording.startedAt ??
                        selectedRecording.createdAt,
                    )}
                  </dd>
                </div>
                <div>
                  <dt className="text-muted-foreground">Duration</dt>
                  <dd className="mt-1 font-mono font-medium text-foreground">
                    {formatDuration(getRecordingDuration(selectedRecording))}
                  </dd>
                </div>
              </dl>

              {isRecordingLoading ? (
                <div className="flex items-center justify-center gap-2 rounded-xl border p-8 text-sm text-muted-foreground">
                  <LoaderCircleIcon className="size-4 animate-spin" />
                  Loading recording...
                </div>
              ) : recordingError ? (
                <div
                  role="alert"
                  className="rounded-lg border border-red-200 bg-red-50 px-3 py-2 text-sm text-red-700"
                >
                  {recordingError}
                </div>
              ) : recordingUrl ? (
                <audio
                  className="w-full"
                  controls
                  preload="metadata"
                  src={recordingUrl}
                >
                  Your browser does not support audio playback.
                </audio>
              ) : null}

              <div className="space-y-3 border-t pt-5">
                <div className="flex items-center justify-between gap-3">
                  <div>
                    <h3 className="font-semibold text-foreground">Transcript</h3>
                    <p className="text-xs text-muted-foreground">
                      Generated after the recording is finalized.
                    </p>
                  </div>

                  {selectedRecording.transcription?.status === "Completed" &&
                  selectedRecording.transcription.text ? (
                    <Button
                      type="button"
                      variant="outline"
                      size="sm"
                      onClick={() => void copyTranscript()}
                    >
                      <CopyIcon />
                      {isTranscriptCopied ? "Copied" : "Copy"}
                    </Button>
                  ) : null}
                </div>

                {!selectedRecording.transcription ? (
                  selectedRecording.recordingEndedAt ? (
                    <div className="rounded-xl border bg-muted/20 p-4">
                      <Button
                        type="button"
                        size="sm"
                        onClick={() => void queueTranscription()}
                        disabled={isTranscriptionActionLoading}
                      >
                        {isTranscriptionActionLoading ? (
                          <LoaderCircleIcon className="animate-spin" />
                        ) : (
                          <FileAudioIcon />
                        )}
                        Transcribe
                      </Button>
                    </div>
                  ) : (
                    <p className="rounded-xl border bg-muted/20 p-4 text-sm text-muted-foreground">
                      Waiting for the recording to finish.
                    </p>
                  )
                ) : selectedRecording.transcription.status === "Pending" ? (
                  <div className="flex items-center gap-2 rounded-xl border bg-muted/20 p-4 text-sm text-muted-foreground">
                    <LoaderCircleIcon className="size-4 animate-spin" />
                    Waiting for transcription
                  </div>
                ) : selectedRecording.transcription.status === "Processing" ? (
                  <div className="flex items-center gap-2 rounded-xl border bg-muted/20 p-4 text-sm text-muted-foreground">
                    <LoaderCircleIcon className="size-4 animate-spin" />
                    Transcribing...
                  </div>
                ) : selectedRecording.transcription.status === "Completed" ? (
                  <div className="max-h-80 overflow-y-auto whitespace-pre-wrap rounded-xl border bg-muted/20 p-4 text-sm leading-6 text-foreground">
                    {selectedRecording.transcription.text}
                  </div>
                ) : selectedRecording.transcription.status === "Failed" ? (
                  <div className="space-y-3 rounded-xl border border-red-200 bg-red-50 p-4 text-sm text-red-700">
                    <div>
                      <p className="font-medium">Transcription failed</p>
                      {selectedRecording.transcription.errorMessage ? (
                        <p className="mt-1 text-xs">
                          {selectedRecording.transcription.errorMessage}
                        </p>
                      ) : null}
                    </div>
                    <Button
                      type="button"
                      variant="outline"
                      size="sm"
                      onClick={() => void queueTranscription()}
                      disabled={isTranscriptionActionLoading}
                    >
                      {isTranscriptionActionLoading ? (
                        <LoaderCircleIcon className="animate-spin" />
                      ) : (
                        <RefreshCwIcon />
                      )}
                      Retry
                    </Button>
                  </div>
                ) : (
                  <p className="rounded-xl border bg-muted/20 p-4 text-sm text-muted-foreground">
                    No speech/audio available
                  </p>
                )}

                {transcriptionActionError ? (
                  <div
                    role="alert"
                    className="rounded-lg border border-red-200 bg-red-50 px-3 py-2 text-sm text-red-700"
                  >
                    {transcriptionActionError}
                  </div>
                ) : null}
              </div>
            </div>
          ) : null}
        </DialogContent>
      </Dialog>
    </div>
  )
}

export { AdminCallPage }
