/** Mirrors Dokkan.Application.Auth DTOs. */
export interface UserInfo {
  id: string;
  fullName: string;
  email: string;
  tenantId: number | null;
  tenantName: string | null;
  roles: string[];
}

export interface AuthResponse {
  accessToken: string;
  accessTokenExpiresAt: string;
  refreshToken: string;
  user: UserInfo;
}

export interface LoginRequest {
  email: string;
  password: string;
}

export interface RegisterTenantRequest {
  businessName: string;
  ownerFullName: string;
  email: string;
  phone: string | null;
  password: string;
}

export const Roles = {
  Owner: 'Owner',
  Staff: 'Staff',
  PlatformAdmin: 'PlatformAdmin',
} as const;
