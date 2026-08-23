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

type CallTranscriptionStatus =
  | "Pending"
  | "Processing"
  | "Completed"
  | "Failed"
  | "NoAudio"

type CallTranscription = {
  id: string
  status: CallTranscriptionStatus
  text?: string | null
  provider: string
  language?: string | null
  attemptCount: number
  errorMessage?: string | null
  createdAt: string
  startedAt?: string | null
  completedAt?: string | null
}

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
  transcription?: CallTranscription | null
}

export type {
  CallDirection,
  CallRecord,
  CallStatus,
  CallTranscription,
  CallTranscriptionStatus,
}
