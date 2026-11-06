export interface ContactCenterSettings {
  sipExtension: string
  dialPrefix: string
  recordingRetentionDays: number
  transcriptionEnabled: boolean
  transcriptionConfigured: boolean
  updatedAt: string
}

export interface UpdateContactCenterSettingsRequest {
  sipExtension: string
  dialPrefix: string
  recordingRetentionDays: number
  transcriptionEnabled: boolean
}
