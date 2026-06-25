export interface AuthenticatedUser {
  id: string
  email: string
  firstName: string
  lastName: string | null
  isActive: boolean
  roles: string[]
}

export interface AuthResponse {
  accessToken: string
  user: AuthenticatedUser
}
