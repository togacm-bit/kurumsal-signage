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

export interface QuizImportRowError {
  rowNumber: number;
  messages: string[];
}

export class ApiError extends Error {
  constructor(
    readonly status: number,
    readonly title: string,
    readonly code?: string,
    readonly errors: QuizImportRowError[] = []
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

function toRowErrors(raw: unknown): QuizImportRowError[] {
  if (!Array.isArray(raw)) {
    return [];
  }

  const errors: QuizImportRowError[] = [];
  for (const item of raw) {
    if (typeof item !== 'object' || item === null) {
      continue;
    }

    const candidate = item as { rowNumber?: unknown; messages?: unknown };
    if (typeof candidate.rowNumber !== 'number' || !Array.isArray(candidate.messages)) {
      continue;
    }

    errors.push({
      rowNumber: candidate.rowNumber,
      messages: candidate.messages.filter((message): message is string => typeof message === 'string')
    });
  }

  return errors;
}

async function toApiError(response: Response): Promise<ApiError> {
  try {
    const problem = (await response.json()) as {
      title?: string;
      code?: string;
      errors?: unknown;
    };
    return new ApiError(
      response.status,
      problem.title ?? '',
      problem.code,
      toRowErrors(problem.errors)
    );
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

export type WeatherDetailKey =
  | 'feels-like'
  | 'humidity'
  | 'wind-speed'
  | 'wind-direction'
  | 'precipitation';

export interface SignageWeatherDetail {
  key: WeatherDetailKey;
  label: string;
  value: string;
}

export interface SignageWeather {
  description: string;
  temperatureC: number;
  details?: SignageWeatherDetail[];
}

export interface WeatherLocation {
  name: string;
  latitude: number;
  longitude: number;
}

export interface WeatherGeocodingResult {
  name: string;
  region: string | null;
  country: string;
  latitude: number;
  longitude: number;
}

export interface WeatherSettingsState {
  details: WeatherDetailKey[];
  location: WeatherLocation | null;
}

export type SignageContentType = 'Text' | 'Image' | 'Video' | 'Slide' | 'Pdf' | 'WebPage';

export interface SignageScreenContent {
  id: string;
  type: SignageContentType;
  title: string;
  body: string | null;
  url: string | null;
  durationSeconds: number;
  mediaUrl: string | null;
}

export type SignageAlertLevel = 'Info' | 'Warning' | 'Critical';

export interface SignageScreenAlert {
  level: SignageAlertLevel;
  title: string;
  message: string;
  sentAtUtc: string;
  expiresAtUtc: string;
  remainingSeconds: number;
}

export type SignageAlertView = SignageScreenAlert;

export interface SignageActiveAlertResponse {
  alert: SignageAlertView | null;
}

export interface SignageAlertInput {
  level: SignageAlertLevel;
  title: string;
  message: string;
  durationSeconds?: number;
}

export interface SignageBroadcastQuestion {
  id: string;
  order: number;
  totalQuestions: number;
  text: string;
  options: string[];
  isOpen: boolean;
  durationSeconds: number;
  remainingSeconds: number;
  correctAnswer: string | null;
}

export interface SignageBroadcastQuiz {
  sessionId: string;
  startedAtUtc: string;
  currentQuestion: SignageBroadcastQuestion | null;
}

export interface TrainingPresentation {
  position: number;
  total: number;
  type: SignageContentType;
  title: string;
  body: string | null;
  url: string | null;
  mediaUrl: string | null;
}

export type SignageBroadcastPresentation = TrainingPresentation;

export interface SignageBroadcastTraining {
  id: string;
  title: string;
  description: string | null;
  equipmentNames: string[];
  startedAtUtc: string;
  presentation: SignageBroadcastPresentation | null;
  media?: SignageBroadcastMedia | null;
}

export interface SignageBroadcastMedia {
  url: string;
  room: string;
  token: string;
  expiresAtUtc: string;
}

export interface SignageBroadcast {
  quiz: SignageBroadcastQuiz | null;
  training: SignageBroadcastTraining | null;
}

export interface SignageScreenState {
  counterConfigured: boolean;
  daysWithoutAccident: number | null;
  infoText: string;
  weather: SignageWeather | null;
  contents?: SignageScreenContent[];
  alert?: SignageScreenAlert | null;
  broadcast?: SignageBroadcast | null;
}

export interface SignageContentSummary {
  id: string;
  type: SignageContentType;
  title: string;
  body: string | null;
  url: string | null;
  durationSeconds: number;
  isActive: boolean;
  sortOrder: number;
  mediaUrl: string | null;
  mediaContentType: string | null;
  mediaSizeBytes: number | null;
  updatedAtUtc: string;
}

export interface SignageContentInput {
  type: SignageContentType;
  title: string;
  body?: string | null;
  url?: string | null;
  durationSeconds: number;
  isActive: boolean;
  file?: File | null;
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

function toContentFormData(input: SignageContentInput): FormData {
  const form = new FormData();
  form.set('type', input.type);
  form.set('title', input.title);
  if (input.body !== undefined && input.body !== null) {
    form.set('body', input.body);
  }
  if (input.url !== undefined && input.url !== null) {
    form.set('url', input.url);
  }
  form.set('durationSeconds', String(input.durationSeconds));
  form.set('isActive', input.isActive ? 'true' : 'false');
  if (input.file) {
    form.set('file', input.file);
  }
  return form;
}

/**
 * Multipart/form-data isteği: Content-Type başlığı tarayıcıya bırakılır (boundary için),
 * yalnız antiforgery başlığı eklenir.
 */
async function apiFormRequest<T>(path: string, method: string, form: FormData): Promise<T> {
  const headers = new Headers();
  headers.set('X-XSRF-TOKEN', await getAntiforgeryToken());

  const response = await fetch(path, {
    method,
    headers,
    credentials: 'include',
    body: form
  });

  if (response.status === 401) {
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

export function listSignageContents(): Promise<SignageContentSummary[]> {
  return apiRequest<SignageContentSummary[]>('/api/signage/contents');
}

export function createSignageContent(input: SignageContentInput): Promise<SignageContentSummary> {
  return apiFormRequest<SignageContentSummary>(
    '/api/signage/contents',
    'POST',
    toContentFormData(input)
  );
}

export function updateSignageContent(
  id: string,
  input: SignageContentInput
): Promise<SignageContentSummary> {
  return apiFormRequest<SignageContentSummary>(
    `/api/signage/contents/${id}`,
    'PUT',
    toContentFormData(input)
  );
}

export function deleteSignageContent(id: string): Promise<void> {
  return apiRequest<void>(`/api/signage/contents/${id}`, { method: 'DELETE' });
}

export function reorderSignageContents(ids: string[]): Promise<SignageContentSummary[]> {
  return apiRequest<SignageContentSummary[]>('/api/signage/contents/order', {
    method: 'PUT',
    body: { ids }
  });
}

export function fetchActiveSignageAlert(): Promise<SignageActiveAlertResponse> {
  return apiRequest<SignageActiveAlertResponse>('/api/signage/alerts/active');
}

export function sendSignageAlert(input: SignageAlertInput): Promise<SignageAlertView> {
  return apiRequest<SignageAlertView>('/api/signage/alerts', { method: 'POST', body: input });
}

export function cancelSignageAlert(): Promise<void> {
  return apiRequest<void>('/api/signage/alerts/active', { method: 'DELETE' });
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

export function getWeatherSettings(): Promise<WeatherSettingsState> {
  return apiRequest<WeatherSettingsState>('/api/signage/weather/settings');
}

export function searchWeatherLocations(query: string): Promise<WeatherGeocodingResult[]> {
  return apiRequest<{ results: WeatherGeocodingResult[] }>(
    `/api/signage/weather/locations?query=${encodeURIComponent(query)}`
  ).then((payload) => payload.results);
}

export function updateWeatherSettings(
  details: WeatherDetailKey[],
  location?: WeatherLocation | null
): Promise<WeatherSettingsState> {
  const body: { details: WeatherDetailKey[]; location?: WeatherLocation | null } = { details };
  if (location !== undefined) {
    body.location = location;
  }

  return apiRequest<WeatherSettingsState>('/api/signage/weather/settings', {
    method: 'PUT',
    body
  });
}

export interface TrainingEquipment {
  id: string;
  name: string;
}

export interface TrainingParticipant {
  displayName: string;
  joinedAtUtc: string;
  leftAtUtc: string | null;
  durationSeconds: number | null;
}

/** İçeriksiz oturum değişim sinyali: sunum içeriği taşımaz, yalnız konum/sayı verir (plan 0018 A-1). */
export interface TrainingSessionSnapshot {
  id: string;
  title: string;
  description: string | null;
  equipmentIds: string[];
  startedAtUtc: string;
  presentationPosition: number | null;
  presentationTotal: number | null;
}

export interface TrainingSessionView {
  id: string;
  title: string;
  description: string | null;
  equipment: TrainingEquipment[];
  startedAtUtc: string;
  participants: TrainingParticipant[];
  presentation: TrainingPresentation | null;
}

export interface TrainingSessionSummary {
  id: string;
  title: string;
  description: string | null;
  equipment: TrainingEquipment[];
  startedAtUtc: string;
  endedAtUtc: string;
  participants: TrainingParticipant[];
}

export interface TrainingCurrentResponse {
  active: TrainingSessionView | null;
  lastEnded: TrainingSessionSummary | null;
}

export interface TrainingParticipantSession {
  id: string;
  title: string;
  description: string | null;
  equipment: TrainingEquipment[];
  startedAtUtc: string;
  presentation: TrainingPresentation | null;
}

export interface TrainingMyParticipation {
  sessionId: string;
  joinedAtUtc: string;
  leftAtUtc: string | null;
  isOpen: boolean;
}

export interface TrainingMyFinished {
  sessionId: string;
  title: string;
  joinedAtUtc: string;
  leftAtUtc: string | null;
  durationSeconds: number;
}

export interface TrainingParticipantCurrentResponse {
  activeSession: TrainingParticipantSession | null;
  myParticipation: TrainingMyParticipation | null;
  lastFinished: TrainingMyFinished | null;
}

export interface TrainingSessionInput {
  title: string;
  description?: string | null;
  equipmentIds: string[];
  contentIds?: string[];
}

export function listTrainingEquipment(): Promise<TrainingEquipment[]> {
  return apiRequest<TrainingEquipment[]>('/api/training/equipment');
}

export function fetchTrainingCurrent(): Promise<TrainingCurrentResponse> {
  return apiRequest<TrainingCurrentResponse>('/api/training/sessions/current');
}

export function startTrainingSession(input: TrainingSessionInput): Promise<TrainingSessionView> {
  return apiRequest<TrainingSessionView>('/api/training/sessions', { method: 'POST', body: input });
}

export function endTrainingSession(): Promise<TrainingSessionSummary> {
  return apiRequest<TrainingSessionSummary>('/api/training/sessions/active/end', { method: 'POST' });
}

export function advanceTrainingPresentation(): Promise<TrainingSessionView> {
  return apiRequest<TrainingSessionView>('/api/training/sessions/active/presentation/next', {
    method: 'POST'
  });
}

export function retreatTrainingPresentation(): Promise<TrainingSessionView> {
  return apiRequest<TrainingSessionView>('/api/training/sessions/active/presentation/previous', {
    method: 'POST'
  });
}

export function fetchTrainingParticipation(): Promise<TrainingParticipantCurrentResponse> {
  return apiRequest<TrainingParticipantCurrentResponse>('/api/training/participation/current');
}

export function joinTraining(): Promise<TrainingMyParticipation> {
  return apiRequest<TrainingMyParticipation>('/api/training/participation/join', { method: 'POST' });
}

export function leaveTraining(): Promise<TrainingMyParticipation> {
  return apiRequest<TrainingMyParticipation>('/api/training/participation/leave', { method: 'POST' });
}

export type TrainingMediaSource = 'camera' | 'microphone';
export type TrainingFloorStatus = 'none' | 'pending' | 'granted';
export type TrainingMediaRoom = 'main' | 'floor';

export interface TrainingMediaPerson {
  userId: string;
  displayName: string;
}

export interface TrainingMediaConsent {
  audio: boolean;
  video: boolean;
}

export interface TrainingMediaCurrent {
  sessionId: string | null;
  channelOpen: boolean;
  mediaAvailable: boolean;
  canManageChannel: boolean;
  isJoined: boolean;
  floorStatus: TrainingFloorStatus;
  pendingRequests: TrainingMediaPerson[];
  grantedParticipants: TrainingMediaPerson[];
  consents: TrainingMediaConsent;
}

export interface TrainingMediaTokenRequest {
  room: TrainingMediaRoom;
  participantUserId?: string | null;
}

export interface TrainingMediaTokenView {
  url: string;
  room: string;
  token: string;
  expiresAtUtc: string;
}

export function fetchTrainingMediaCurrent(): Promise<TrainingMediaCurrent> {
  return apiRequest<TrainingMediaCurrent>('/api/training/media/current');
}

export function openTrainingMediaChannel(): Promise<TrainingMediaCurrent> {
  return apiRequest<TrainingMediaCurrent>('/api/training/media/channel/open', { method: 'POST' });
}

export function closeTrainingMediaChannel(): Promise<TrainingMediaCurrent> {
  return apiRequest<TrainingMediaCurrent>('/api/training/media/channel/close', { method: 'POST' });
}

export function requestTrainingFloor(): Promise<TrainingMediaCurrent> {
  return apiRequest<TrainingMediaCurrent>('/api/training/media/floor/request', { method: 'POST' });
}

export function withdrawTrainingFloor(): Promise<TrainingMediaCurrent> {
  return apiRequest<TrainingMediaCurrent>('/api/training/media/floor/withdraw', { method: 'POST' });
}

export function grantTrainingFloor(userId: string): Promise<TrainingMediaCurrent> {
  return apiRequest<TrainingMediaCurrent>('/api/training/media/floor/grant', {
    method: 'POST',
    body: { userId }
  });
}

export function revokeTrainingFloor(userId: string): Promise<TrainingMediaCurrent> {
  return apiRequest<TrainingMediaCurrent>('/api/training/media/floor/revoke', {
    method: 'POST',
    body: { userId }
  });
}

export function checkTrainingMediaConsent(mediaType: ConsentType): Promise<TrainingMediaCurrent> {
  return apiRequest<TrainingMediaCurrent>('/api/training/media/consent/check', {
    method: 'POST',
    body: { mediaType }
  });
}

export function fetchTrainingMediaToken(
  request: TrainingMediaTokenRequest
): Promise<TrainingMediaTokenView> {
  return apiRequest<TrainingMediaTokenView>('/api/training/media/token', {
    method: 'POST',
    body: request
  });
}

export interface QuizQuestion {
  id: string;
  text: string;
  options: string[];
  correctAnswer: string;
  durationSeconds: number;
}

export interface QuizQuestionInput {
  text: string;
  options: string[];
  correctAnswer: string;
  durationSeconds: number | null;
}

export interface QuizImportResponse {
  importedCount: number;
}

export function listQuizQuestions(): Promise<QuizQuestion[]> {
  return apiRequest<QuizQuestion[]>('/api/quiz/questions');
}

export function createQuizQuestion(input: QuizQuestionInput): Promise<QuizQuestion> {
  return apiRequest<QuizQuestion>('/api/quiz/questions', { method: 'POST', body: input });
}

export function updateQuizQuestion(
  id: string,
  input: QuizQuestionInput
): Promise<QuizQuestion> {
  return apiRequest<QuizQuestion>(`/api/quiz/questions/${id}`, {
    method: 'PUT',
    body: input
  });
}

export function deleteQuizQuestion(id: string): Promise<void> {
  return apiRequest<void>(`/api/quiz/questions/${id}`, { method: 'DELETE' });
}

export async function downloadQuizTemplate(): Promise<Blob> {
  const response = await fetch('/api/quiz/questions/template', { credentials: 'include' });

  if (response.status === 401) {
    window.dispatchEvent(new CustomEvent('auth:unauthorized'));
  }

  if (!response.ok) {
    throw await toApiError(response);
  }

  return await response.blob();
}

export function importQuizQuestions(file: File): Promise<QuizImportResponse> {
  const form = new FormData();
  form.set('file', file);
  return apiFormRequest<QuizImportResponse>('/api/quiz/questions/import', 'POST', form);
}

export interface QuizLiveQuestionView {
  id: string;
  order: number;
  totalQuestions: number;
  text: string;
  options: string[];
  isOpen: boolean;
  durationSeconds: number;
  remainingSeconds: number;
  correctAnswer: string | null;
}

export interface QuizLivePublicView {
  sessionId: string;
  startedAtUtc: string;
  currentQuestion: QuizLiveQuestionView | null;
}

export interface QuizLiveQuestionDistributionView {
  totalParticipants: number;
  answeredCount: number;
  optionCounts: number[];
}

export interface QuizLiveTrainerQuestionView {
  question: QuizLiveQuestionView;
  distribution: QuizLiveQuestionDistributionView;
}

export interface QuizLiveTrainerSummaryParticipantView {
  userId: string;
  displayName: string;
  correctCount: number;
  totalQuestions: number;
}

export interface QuizLiveTrainerSummaryView {
  sessionId: string;
  startedAtUtc: string;
  endedAtUtc: string;
  totalQuestions: number;
  participants: QuizLiveTrainerSummaryParticipantView[];
}

export interface QuizLiveTrainerView {
  activeSessionId: string | null;
  activeStartedAtUtc: string | null;
  currentQuestion: QuizLiveTrainerQuestionView | null;
  lastEnded: QuizLiveTrainerSummaryView | null;
}

export interface QuizLiveParticipantResultView {
  sessionId: string;
  startedAtUtc: string;
  endedAtUtc: string;
  correctCount: number;
  totalQuestions: number;
}

export interface QuizLiveParticipantView {
  activeSessionId: string | null;
  activeStartedAtUtc: string | null;
  hasJoined: boolean;
  currentQuestion: QuizLiveQuestionView | null;
  myAnswerOptionIndex: number | null;
  myAnswerCorrect: boolean | null;
  lastFinished: QuizLiveParticipantResultView | null;
}

export function fetchQuizLiveTrainerCurrent(): Promise<QuizLiveTrainerView> {
  return apiRequest<QuizLiveTrainerView>('/api/quiz/live/trainer/current');
}

export function startQuizLive(questionIds: string[]): Promise<QuizLiveTrainerView> {
  return apiRequest<QuizLiveTrainerView>('/api/quiz/live/sessions', {
    method: 'POST',
    body: { questionIds }
  });
}

export function closeQuizLiveQuestion(): Promise<QuizLiveTrainerView> {
  return apiRequest<QuizLiveTrainerView>('/api/quiz/live/sessions/active/question/close', {
    method: 'POST'
  });
}

export function openNextQuizLiveQuestion(): Promise<QuizLiveTrainerView> {
  return apiRequest<QuizLiveTrainerView>('/api/quiz/live/sessions/active/question/next', {
    method: 'POST'
  });
}

export function endQuizLive(): Promise<QuizLiveTrainerSummaryView> {
  return apiRequest<QuizLiveTrainerSummaryView>('/api/quiz/live/sessions/active/end', {
    method: 'POST'
  });
}

export function fetchQuizLiveParticipantCurrent(): Promise<QuizLiveParticipantView> {
  return apiRequest<QuizLiveParticipantView>('/api/quiz/live/participant/current');
}

export function joinQuizLive(): Promise<QuizLiveParticipantView> {
  return apiRequest<QuizLiveParticipantView>('/api/quiz/live/participant/join', {
    method: 'POST'
  });
}

export function submitQuizLiveAnswer(
  questionId: string,
  selectedOptionIndex: number
): Promise<QuizLiveParticipantView> {
  return apiRequest<QuizLiveParticipantView>('/api/quiz/live/participant/answers', {
    method: 'POST',
    body: { questionId, selectedOptionIndex }
  });
}

export interface QuizReportSessionListItem {
  sessionId: string;
  startedAtUtc: string;
  endedAtUtc: string;
  questionCount: number;
  participantCount: number;
  averageCorrect: number | null;
}

export interface QuizReportListView {
  sessions: QuizReportSessionListItem[];
}

export interface QuizReportParticipant {
  userId: string;
  displayName: string;
  correctCount: number;
  totalQuestions: number;
  joinedAtUtc: string;
}

export interface QuizReportOption {
  optionIndex: number;
  text: string;
  answerCount: number;
}

export interface QuizReportQuestion {
  questionId: string;
  order: number;
  text: string;
  correctAnswer: string;
  correctAnswerCount: number;
  options: QuizReportOption[];
}

export interface QuizReportDetail {
  sessionId: string;
  startedAtUtc: string;
  endedAtUtc: string;
  questionCount: number;
  participantCount: number;
  averageCorrect: number | null;
  participants: QuizReportParticipant[];
  questions: QuizReportQuestion[];
}

export interface QuizReportDownload {
  blob: Blob;
  fileName: string;
}

function parseDownloadFileName(header: string | null): string | null {
  if (!header) {
    return null;
  }

  const extended = header.match(/filename\*\s*=\s*([^;]+)/i);
  if (extended) {
    const raw = extended[1].trim().replace(/^"|"$/g, '');
    const parts = raw.split("''");
    const encoded = parts.length > 1 ? parts.slice(1).join("''") : raw;
    try {
      return decodeURIComponent(encoded);
    } catch {
      return encoded;
    }
  }

  const plain = header.match(/filename\s*=\s*("([^"]*)"|[^;]+)/i);
  if (plain) {
    return (plain[2] ?? plain[1]).trim();
  }

  return null;
}

export function fetchQuizReportSessions(): Promise<QuizReportListView> {
  return apiRequest<QuizReportListView>('/api/quiz/reports/sessions');
}

export function fetchQuizReportSession(sessionId: string): Promise<QuizReportDetail> {
  return apiRequest<QuizReportDetail>(
    `/api/quiz/reports/sessions/${encodeURIComponent(sessionId)}`
  );
}

export async function downloadQuizReportExport(
  sessionId: string,
  fallbackFileName: string
): Promise<QuizReportDownload> {
  const response = await fetch(
    `/api/quiz/reports/sessions/${encodeURIComponent(sessionId)}/export`,
    { credentials: 'include' }
  );

  if (response.status === 401) {
    window.dispatchEvent(new CustomEvent('auth:unauthorized'));
  }

  if (!response.ok) {
    throw await toApiError(response);
  }

  const blob = await response.blob();
  const fileName =
    parseDownloadFileName(response.headers.get('Content-Disposition')) ?? fallbackFileName;
  return { blob, fileName };
}

export interface TrainingReportSessionListItem {
  sessionId: string;
  title: string;
  startedAtUtc: string;
  endedAtUtc: string;
  participantCount: number;
  totalDurationSeconds: number;
}

export interface TrainingReportListView {
  sessions: TrainingReportSessionListItem[];
}

export interface TrainingReportParticipant {
  userId: string;
  displayName: string;
  joinedAtUtc: string;
  leftAtUtc: string | null;
  durationSeconds: number;
}

export interface TrainingReportDetail {
  sessionId: string;
  title: string;
  description: string | null;
  equipmentNames: string[];
  startedAtUtc: string;
  endedAtUtc: string;
  participantCount: number;
  totalDurationSeconds: number;
  participants: TrainingReportParticipant[];
}

export interface TrainingReportDownload {
  blob: Blob;
  fileName: string;
}

export function fetchTrainingReportSessions(): Promise<TrainingReportListView> {
  return apiRequest<TrainingReportListView>('/api/training/reports/sessions');
}

export function fetchTrainingReportSession(sessionId: string): Promise<TrainingReportDetail> {
  return apiRequest<TrainingReportDetail>(
    `/api/training/reports/sessions/${encodeURIComponent(sessionId)}`
  );
}

export async function downloadTrainingReportExport(
  sessionId: string,
  fallbackFileName: string
): Promise<TrainingReportDownload> {
  const response = await fetch(
    `/api/training/reports/sessions/${encodeURIComponent(sessionId)}/export`,
    { credentials: 'include' }
  );

  if (response.status === 401) {
    window.dispatchEvent(new CustomEvent('auth:unauthorized'));
  }

  if (!response.ok) {
    throw await toApiError(response);
  }

  const blob = await response.blob();
  const fileName =
    parseDownloadFileName(response.headers.get('Content-Disposition')) ?? fallbackFileName;
  return { blob, fileName };
}

export interface AuditLogEntry {
  id: string;
  occurredAtUtc: string;
  actorUserId: string;
  actorUsername: string | null;
  actorDisplayName: string | null;
  action: string;
  actionLabel: string;
  entityType: string;
  entityTypeLabel: string;
  entityId: string;
}

export interface AuditLogPage {
  items: AuditLogEntry[];
  page: number;
  pageSize: number;
  totalCount: number;
}

export interface AuditLogQuery {
  page?: number;
  action?: string;
  entityType?: string;
  from?: string;
  to?: string;
}

export function fetchAuditLogs(query: AuditLogQuery = {}): Promise<AuditLogPage> {
  const params = new URLSearchParams();
  if (query.page !== undefined) {
    params.set('page', String(query.page));
  }
  if (query.action !== undefined) {
    params.set('action', query.action);
  }
  if (query.entityType !== undefined) {
    params.set('entityType', query.entityType);
  }
  if (query.from !== undefined) {
    params.set('from', query.from);
  }
  if (query.to !== undefined) {
    params.set('to', query.to);
  }
  const suffix = params.toString();
  return apiRequest<AuditLogPage>(`/api/audit/logs${suffix ? `?${suffix}` : ''}`);
}

export type ConsentType = 'audio' | 'video';
export type ConsentStatus = 'granted' | 'not_given' | 'withdrawn';
export type ConsentEvent = 'granted' | 'withdrawn';

export interface MyConsentItem {
  type: ConsentType;
  typeLabel: string;
  textVersion: string;
  text: string;
  status: ConsentStatus;
  statusLabel: string;
}

export interface MyConsent {
  items: MyConsentItem[];
}

export interface ConsentRecordRow {
  userId: string;
  username: string | null;
  displayName: string | null;
  type: ConsentType;
  typeLabel: string;
  status: ConsentStatus;
  statusLabel: string;
  lastEventAtUtc: string | null;
}

export interface ConsentRecords {
  items: ConsentRecordRow[];
}

export function fetchMyConsent(): Promise<MyConsent> {
  return apiRequest<MyConsent>('/api/consent/me');
}

export function submitConsentEvent(type: ConsentType, event: ConsentEvent): Promise<MyConsent> {
  return apiRequest<MyConsent>('/api/consent/events', {
    method: 'POST',
    body: { type, event }
  });
}

export function fetchConsentRecords(): Promise<ConsentRecords> {
  return apiRequest<ConsentRecords>('/api/consent/records');
}
