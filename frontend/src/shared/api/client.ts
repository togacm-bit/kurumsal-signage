export type Role = 'Admin' | 'SafetySpecialist' | 'Viewer' | 'Participant';

export interface CurrentUser {
  id: string;
  username: string;
  displayName: string;
  role: Role;
  mustChangePassword: boolean;
}

export interface UserSummary {
  id: string;
  username: string;
  displayName: string;
  role: Role;
  isActive: boolean;
  mustChangePassword: boolean;
}

export interface LoginResponse {
  user: CurrentUser;
  mustChangePassword: boolean;
}

export class ApiError extends Error {
  constructor(
    readonly status: number,
    readonly title: string,
    readonly code?: string
  ) {
    super(title);
    this.name = 'ApiError';
  }
}

interface RequestOptions {
  method?: string;
  body?: unknown;
  skipUnauthorizedEvent?: boolean;
}

async function toApiError(response: Response): Promise<ApiError> {
  try {
    const problem = (await response.json()) as { title?: string; code?: string };
    return new ApiError(response.status, problem.title ?? '', problem.code);
  } catch {
    return new ApiError(response.status, '');
  }
}

export async function getAntiforgeryToken(): Promise<string> {
  const response = await fetch('/api/auth/antiforgery', { credentials: 'include' });
  if (!response.ok) {
    throw await toApiError(response);
  }

  const payload = (await response.json()) as { token: string };
  return payload.token;
}

export async function apiRequest<T>(path: string, options: RequestOptions = {}): Promise<T> {
  const method = options.method ?? 'GET';
  const headers = new Headers();

  if (options.body !== undefined) {
    headers.set('Content-Type', 'application/json');
  }

  if (method !== 'GET') {
    headers.set('X-XSRF-TOKEN', await getAntiforgeryToken());
  }

  const response = await fetch(path, {
    method,
    headers,
    credentials: 'include',
    body: options.body === undefined ? undefined : JSON.stringify(options.body)
  });

  if (response.status === 401 && !options.skipUnauthorizedEvent) {
    window.dispatchEvent(new CustomEvent('auth:unauthorized'));
  }

  if (!response.ok) {
    throw await toApiError(response);
  }

  if (response.status === 204) {
    return undefined as T;
  }

  return (await response.json()) as T;
}

export async function login(username: string, password: string): Promise<LoginResponse> {
  const token = await getAntiforgeryToken();
  const response = await fetch('/api/auth/login', {
    method: 'POST',
    credentials: 'include',
    headers: {
      'Content-Type': 'application/json',
      'X-XSRF-TOKEN': token
    },
    body: JSON.stringify({ username, password })
  });

  if (!response.ok) {
    throw await toApiError(response);
  }

  return (await response.json()) as LoginResponse;
}

export async function fetchCurrentUser(): Promise<CurrentUser> {
  return apiRequest<CurrentUser>('/api/auth/me', { skipUnauthorizedEvent: true });
}

export function changePassword(
  currentPassword: string,
  newPassword: string
): Promise<void> {
  return apiRequest<void>('/api/auth/change-password', {
    method: 'POST',
    body: { currentPassword, newPassword }
  });
}

export function logout(): Promise<void> {
  return apiRequest<void>('/api/auth/logout', { method: 'POST' });
}

export function listUsers(): Promise<UserSummary[]> {
  return apiRequest<UserSummary[]>('/api/users');
}

export function createUser(input: {
  username: string;
  displayName: string;
  role: Role;
  temporaryPassword: string;
}): Promise<UserSummary> {
  return apiRequest<UserSummary>('/api/users', { method: 'POST', body: input });
}

export function resetUserPassword(userId: string, temporaryPassword: string): Promise<void> {
  return apiRequest<void>(`/api/users/${userId}/reset-password`, {
    method: 'POST',
    body: { temporaryPassword }
  });
}

export function deactivateUser(userId: string): Promise<void> {
  return apiRequest<void>(`/api/users/${userId}/deactivate`, { method: 'POST' });
}

export function changeUserRole(userId: string, role: Role): Promise<UserSummary> {
  return apiRequest<UserSummary>(`/api/users/${userId}/role`, {
    method: 'PATCH',
    body: { role }
  });
}

export interface SignageWeather {
  description: string;
  temperatureC: number;
}

export interface SignageScreenState {
  counterConfigured: boolean;
  daysWithoutAccident: number | null;
  infoText: string;
  weather: SignageWeather | null;
}

export interface AccidentSummary {
  id: string;
  date: string;
  description: string | null;
  recordedAtUtc: string;
}

export interface SignageSettingsState {
  counterStartDate: string | null;
  infoText: string;
}

export function fetchSignageScreen(): Promise<SignageScreenState> {
  return apiRequest<SignageScreenState>('/api/signage/screen');
}

export function listAccidents(): Promise<AccidentSummary[]> {
  return apiRequest<AccidentSummary[]>('/api/signage/accidents');
}

export function addAccident(input: {
  date: string;
  description?: string | null;
}): Promise<AccidentSummary> {
  return apiRequest<AccidentSummary>('/api/signage/accidents', { method: 'POST', body: input });
}

export function getSignageSettings(): Promise<SignageSettingsState> {
  return apiRequest<SignageSettingsState>('/api/signage/settings');
}

export function updateSignageSettings(input: {
  counterStartDate?: string | null;
  infoText: string;
}): Promise<SignageSettingsState> {
  return apiRequest<SignageSettingsState>('/api/signage/settings', {
    method: 'PUT',
    body: input
  });
}
