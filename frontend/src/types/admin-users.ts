export interface AdminUser {
  id: string
  email: string
  firstName: string
  lastName: string | null
  isActive: boolean
  createdAt: string
  isAdmin: boolean
}

export interface CreateAdminUserRequest {
  email: string
  password: string
  firstName: string
  lastName: string | null
  isAdmin: boolean
}

export interface UpdateAdminUserRequest {
  email: string
  firstName: string
  lastName: string | null
  isActive: boolean
  isAdmin: boolean
}
