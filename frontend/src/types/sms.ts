export type SmsStatus =
  | "Pending"
  | "Sending"
  | "Queued"
  | "Sent"
  | "Failed"
  | "Unknown"

export interface SmsRecord {
  id: string
  phoneNumber: string
  message: string
  status: SmsStatus
  providerMessageId?: string | null
  providerResponse?: string | null
  errorMessage?: string | null
  gsmPort: number
  createdAt: string
  sendingStartedAt?: string | null
  sentToGatewayAt?: string | null
  finalStatusAt?: string | null
  sentAt?: string | null
}

export interface InboundSmsRecord {
  id: string
  externalMessageId: string
  gsmPort: number
  sender: string
  content: string
  receivedAt: string
  index: number
  total: number
  isRead: boolean
}
