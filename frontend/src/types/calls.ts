type CallRecord = {
  id: string
  agentExtension: string
  phoneNumber: string
  dialedNumber: string
  direction: string
  status: string
  errorMessage?: string | null
  createdAt: string
  startedAt?: string | null
  endedAt?: string | null
}

export type { CallRecord }
