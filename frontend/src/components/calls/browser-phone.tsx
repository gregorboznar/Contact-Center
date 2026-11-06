import { useMemo, useState } from "react"
import { PhoneIcon } from "lucide-react"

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
import { normalizePhoneNumber, toAsteriskDialString } from "@/lib/phone-number"
import { useBrowserPhone } from "@/providers/browser-phone-provider"

function registrationBadgeClasses(status: string) {
  switch (status) {
    case "Registered":
      return "border-emerald-200 bg-emerald-50 text-emerald-700"
    case "Connecting":
    case "Reconnecting":
      return "border-amber-200 bg-amber-50 text-amber-700"
    case "Failed":
      return "border-red-200 bg-red-50 text-red-700"
    default:
      return "border-border bg-muted text-muted-foreground"
  }
}

function callBadgeClasses(status: string) {
  switch (status) {
    case "Connected":
    case "OnHold":
      return "border-emerald-200 bg-emerald-50 text-emerald-700"
    case "Calling":
    case "Ringing":
      return "border-amber-200 bg-amber-50 text-amber-700"
    case "Failed":
      return "border-red-200 bg-red-50 text-red-700"
    case "Completed":
      return "border-blue-200 bg-blue-50 text-blue-700"
    case "Missed":
    case "Declined":
    case "Busy":
      return "border-orange-200 bg-orange-50 text-orange-700"
    default:
      return "border-border bg-muted text-muted-foreground"
  }
}

function BrowserPhone() {
  const [phoneNumber, setPhoneNumber] = useState("")
  const {
    callStatus,
    connect,
    dialPrefix,
    disconnect,
    error,
    hasUa,
    isCallActive,
    isStarting,
    loggingWarning,
    registrationStatus,
    sipExtension,
    startCall,
  } = useBrowserPhone()

  const asteriskDialString = useMemo(
    () => toAsteriskDialString(normalizePhoneNumber(phoneNumber), dialPrefix),
    [dialPrefix, phoneNumber],
  )

  return (
    <Card>
      <CardHeader>
        <div className="flex flex-wrap items-start justify-between gap-3">
          <div>
            <CardTitle>Browser phone</CardTitle>
            <CardDescription className="mt-1">
              Place an internal test or outbound GSM call through extension{" "}
              {sipExtension}.
            </CardDescription>
          </div>

          <Badge className={registrationBadgeClasses(registrationStatus)}>
            {registrationStatus}
          </Badge>
        </div>
      </CardHeader>

      <CardContent className="space-y-5">
        <div className="grid grid-cols-2 gap-2">
          <Button
            type="button"
            onClick={connect}
            disabled={
              hasUa ||
              registrationStatus === "Connecting" ||
              registrationStatus === "Reconnecting" ||
              registrationStatus === "Registered"
            }
          >
            Connect
          </Button>
          <Button
            type="button"
            variant="outline"
            onClick={disconnect}
            disabled={!hasUa || isCallActive}
          >
            Disconnect
          </Button>
        </div>

        <div className="space-y-2">
          <label htmlFor="browser-phone-number" className="text-sm font-medium">
            Phone number
          </label>
          <Input
            id="browser-phone-number"
            type="tel"
            value={phoneNumber}
            onChange={(event) => setPhoneNumber(event.target.value)}
            placeholder="600 or 069 693 194"
            autoComplete="tel"
            disabled={isCallActive}
          />
          <div className="space-y-1 text-xs text-muted-foreground">
            <p>For the echo test, dial 600.</p>
            <p>For a GSM call, enter a Slovenian mobile number like 069693194.</p>
          </div>
        </div>

        <div className="flex items-center justify-between rounded-lg border bg-muted/30 px-3 py-2">
          <span className="text-sm text-muted-foreground">Call status</span>
          <Badge className={callBadgeClasses(callStatus)}>{callStatus}</Badge>
        </div>

        {error ? (
          <div
            role="alert"
            className="rounded-lg border border-red-200 bg-red-50 px-3 py-2 text-sm text-red-700"
          >
            {error}
          </div>
        ) : null}

        {loggingWarning ? (
          <div
            role="status"
            className="rounded-lg border border-amber-200 bg-amber-50 px-3 py-2 text-sm text-amber-800"
          >
            {loggingWarning}
          </div>
        ) : null}

        <div>
          <Button
            type="button"
            onClick={() => void startCall(phoneNumber)}
            disabled={
              registrationStatus !== "Registered" ||
              !asteriskDialString ||
              isCallActive
            }
          >
            <PhoneIcon data-icon="inline-start" />
            {isStarting ? "Starting..." : "Call"}
          </Button>

        </div>
      </CardContent>
    </Card>
  )
}

export { BrowserPhone }
