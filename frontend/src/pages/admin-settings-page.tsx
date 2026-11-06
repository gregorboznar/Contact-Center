import { useEffect, useState, type FormEvent } from "react"
import { LoaderCircleIcon, SaveIcon } from "lucide-react"
import { toast } from "sonner"

import { api, getApiErrorMessage, getValidationMessages } from "@/api"
import { Button } from "@/components/ui/button"
import {
  Card,
  CardContent,
  CardDescription,
  CardHeader,
  CardTitle,
} from "@/components/ui/card"
import { Checkbox } from "@/components/ui/checkbox"
import { Input } from "@/components/ui/input"
import { Label } from "@/components/ui/label"
import type {
  ContactCenterSettings,
  UpdateContactCenterSettingsRequest,
} from "@/types/settings"

interface SettingsFormState {
  dialPrefix: string
  recordingRetentionDays: string
  sipExtension: string
  transcriptionEnabled: boolean
}

function toFormState(settings: ContactCenterSettings): SettingsFormState {
  return {
    dialPrefix: settings.dialPrefix,
    recordingRetentionDays: String(settings.recordingRetentionDays),
    sipExtension: settings.sipExtension,
    transcriptionEnabled: settings.transcriptionEnabled,
  }
}

function AdminSettingsPage() {
  const [form, setForm] = useState<SettingsFormState | null>(null)
  const [transcriptionConfigured, setTranscriptionConfigured] = useState(false)
  const [loadError, setLoadError] = useState("")
  const [formError, setFormError] = useState("")
  const [isLoading, setIsLoading] = useState(true)
  const [isSaving, setIsSaving] = useState(false)

  useEffect(() => {
    let cancelled = false

    async function loadSettings() {
      setIsLoading(true)
      setLoadError("")

      try {
        const { data } = await api.get<ContactCenterSettings>("/admin/settings")

        if (cancelled) {
          return
        }

        setForm(toFormState(data))
        setTranscriptionConfigured(data.transcriptionConfigured)
      } catch (error) {
        if (!cancelled) {
          setLoadError(
            getApiErrorMessage(error, "Failed to load contact center settings."),
          )
        }
      } finally {
        if (!cancelled) {
          setIsLoading(false)
        }
      }
    }

    void loadSettings()

    return () => {
      cancelled = true
    }
  }, [])

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()

    if (!form) {
      return
    }

    const retentionDays = Number.parseInt(form.recordingRetentionDays, 10)

    if (!Number.isFinite(retentionDays)) {
      setFormError("Recording retention must be a whole number of days.")
      return
    }

    const payload: UpdateContactCenterSettingsRequest = {
      sipExtension: form.sipExtension.trim(),
      dialPrefix: form.dialPrefix.trim(),
      recordingRetentionDays: retentionDays,
      transcriptionEnabled: form.transcriptionEnabled,
    }

    setIsSaving(true)
    setFormError("")

    try {
      const { data } = await api.put<ContactCenterSettings>(
        "/admin/settings",
        payload,
      )
      setForm(toFormState(data))
      setTranscriptionConfigured(data.transcriptionConfigured)
      toast.success("Settings saved.")
    } catch (error) {
      const validation = getValidationMessages(error)
      setFormError(
        validation[0] ??
          getApiErrorMessage(error, "Failed to save contact center settings."),
      )
    } finally {
      setIsSaving(false)
    }
  }

  if (isLoading) {
    return (
      <div className="flex min-h-48 items-center justify-center text-muted-foreground">
        <LoaderCircleIcon className="mr-2 size-4 animate-spin" />
        Loading settings…
      </div>
    )
  }

  if (loadError || !form) {
    return (
      <div
        role="alert"
        className="rounded-lg border border-red-200 bg-red-50 px-4 py-3 text-sm text-red-700"
      >
        {loadError || "Settings are unavailable."}
      </div>
    )
  }

  return (
    <div className="space-y-6">
      <div>
        <h1 className="text-2xl font-semibold tracking-tight">Settings</h1>
        <p className="mt-1 text-sm text-muted-foreground">
          Configure browser phone dialing, recording retention, and transcription.
        </p>
      </div>

      <form className="space-y-6" onSubmit={(event) => void handleSubmit(event)}>
        <Card>
          <CardHeader>
            <CardTitle>Phone</CardTitle>
            <CardDescription>
              SIP extension and outbound trunk dial prefix used by the browser
              softphone. SIP password stays in environment configuration.
              Reconnect the browser phone after changing the extension.
            </CardDescription>
          </CardHeader>
          <CardContent className="grid gap-4 sm:grid-cols-2">
            <div className="space-y-2">
              <Label htmlFor="sip-extension">SIP extension</Label>
              <Input
                id="sip-extension"
                inputMode="numeric"
                value={form.sipExtension}
                onChange={(event) =>
                  setForm((current) =>
                    current
                      ? { ...current, sipExtension: event.target.value }
                      : current,
                  )
                }
                autoComplete="off"
              />
            </div>
            <div className="space-y-2">
              <Label htmlFor="dial-prefix">Dial prefix</Label>
              <Input
                id="dial-prefix"
                inputMode="numeric"
                value={form.dialPrefix}
                onChange={(event) =>
                  setForm((current) =>
                    current
                      ? { ...current, dialPrefix: event.target.value }
                      : current,
                  )
                }
                autoComplete="off"
              />
              <p className="text-xs text-muted-foreground">
                Prepended to Slovenian mobiles before dialing through Asterisk.
              </p>
            </div>
          </CardContent>
        </Card>

        <Card>
          <CardHeader>
            <CardTitle>Recordings</CardTitle>
            <CardDescription>
              How long call recordings should be kept. Automatic cleanup is not
              enabled yet; this value is stored for upcoming retention jobs.
            </CardDescription>
          </CardHeader>
          <CardContent>
            <div className="max-w-xs space-y-2">
              <Label htmlFor="retention-days">Retention (days)</Label>
              <Input
                id="retention-days"
                type="number"
                min={1}
                max={3650}
                value={form.recordingRetentionDays}
                onChange={(event) =>
                  setForm((current) =>
                    current
                      ? {
                          ...current,
                          recordingRetentionDays: event.target.value,
                        }
                      : current,
                  )
                }
              />
            </div>
          </CardContent>
        </Card>

        <Card>
          <CardHeader>
            <CardTitle>Transcription</CardTitle>
            <CardDescription>
              Queue and process call recordings with the configured Parakeet
              transcription service.
            </CardDescription>
          </CardHeader>
          <CardContent className="space-y-3">
            <label className="flex items-start gap-3 text-sm">
              <Checkbox
                checked={form.transcriptionEnabled}
                disabled={!transcriptionConfigured && !form.transcriptionEnabled}
                onCheckedChange={(checked) =>
                  setForm((current) =>
                    current
                      ? { ...current, transcriptionEnabled: checked }
                      : current,
                  )
                }
                className="mt-0.5"
              />
              <span>
                <span className="font-medium">Enable call transcription</span>
                <span className="mt-1 block text-muted-foreground">
                  {transcriptionConfigured
                    ? "When enabled, new finalized recordings can be queued for transcription."
                    : "Transcription service paths are not configured on the server, so this cannot be enabled yet."}
                </span>
              </span>
            </label>
          </CardContent>
        </Card>

        {formError ? (
          <div
            role="alert"
            className="rounded-lg border border-red-200 bg-red-50 px-4 py-3 text-sm text-red-700"
          >
            {formError}
          </div>
        ) : null}

        <div className="flex justify-end">
          <Button type="submit" disabled={isSaving}>
            {isSaving ? (
              <LoaderCircleIcon
                className="size-4 animate-spin"
                data-icon="inline-start"
              />
            ) : (
              <SaveIcon className="size-4" data-icon="inline-start" />
            )}
            Save settings
          </Button>
        </div>
      </form>
    </div>
  )
}

export { AdminSettingsPage }
