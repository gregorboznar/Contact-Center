type CallStatus =
  | "Pending"
  | "Calling"
  | "Ringing"
  | "Connected"
  | "OnHold"
  | "Completed"
  | "Missed"
  | "Declined"
  | "Busy"
  | "Failed"

type CallDirection = "Inbound" | "Outbound"

type CallRecord = {
  id: string
  agentExtension: string
  phoneNumber: string
  dialedNumber: string
  direction: CallDirection
  status: CallStatus
  errorMessage?: string | null
  createdAt: string
  startedAt?: string | null
  ringingAt?: string | null
  answeredAt?: string | null
  endedAt?: string | null
  notes?: string | null
  disposition?: string | null
  talkDurationSeconds?: number | null
  hasRecording: boolean
  recordingFileName?: string | null
  recordingStartedAt?: string | null
  recordingEndedAt?: string | null
}

export type {
  CallDirection,
  CallRecord,
  CallStatus,
}
