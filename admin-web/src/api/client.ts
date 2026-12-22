import type {
  DifficultyFilters, DifficultyReport, AiConversation, AiMessage, AttentionGroups, AuditItem, Behavior, ChangeDetail, DayDetail, ChangeInput, ChangeRow, CohortSide, DecisionDetail,
  DecisionInput, DecisionRow, Definitions, FeedbackPage, Filters, FrictionDetail,
  AchievementInput, RewardSettings, RewardSettingsView, RewardsPage, InquirySummary, Investigation, Learning, Meta, MissionSettings,
  MissionSettingsView, MissionsPage, NotificationsPage, Overview, Retention, Session, SkillDetail, CampaignInput, NotificationCampaign,
  NotificationCampaigns, NotificationSettings, NotificationSettingsView,
  SystemInfo, EventValidation, FunnelReport, StoppedWord, UserRow, TimelineEvent, User360, UsersList,
} from './types'

/**
 * The admin website's whole contract with the backend.
 *
 * Two implementations, swapped in `api/index.ts`: `HttpAdminApi` against the
 * real WordOS API, and `MockAdminApi` for working on the UI with no backend.
 * Pages depend on this interface only — the same split the Flutter app uses
 * (`WordOsApi` / `MockWordOsApi`).
 */
/** How the funnel measures: the first `window` days, and cohorts by week or day. */
export interface FunnelQuery { window?: number; cohortBy?: 'week' | 'day' }

export interface AdminApi {
  login(email: string, password: string): Promise<Session>
  logout(): Promise<void>
  meta(): Promise<Meta>
  overview(f: Filters): Promise<Overview>
  difficulty(f: DifficultyFilters): Promise<DifficultyReport>
  learning(f: Filters): Promise<Learning>
  skill(skill: string, f: Filters): Promise<SkillDetail>
  behavior(f: Filters): Promise<Behavior>
  friction(key: string, f: Filters): Promise<FrictionDetail>
  retention(f: Filters): Promise<Retention>
  funnel(f: Filters, q?: FunnelQuery): Promise<FunnelReport>
  stoppedStudents(stage: string, f: Filters, q?: FunnelQuery): Promise<{ total: number; rows: UserRow[] }>
  stoppedWords(stage: string, f: Filters, q?: FunnelQuery): Promise<{ total: number; words: StoppedWord[] }>
  users(f: Filters & { q?: string; sort?: string }): Promise<UsersList>
  attention(f: Filters): Promise<AttentionGroups>
  user(id: string): Promise<User360>
  timeline(id: string, verbose: boolean): Promise<{ events: TimelineEvent[] }>
  day(id: string, date: string): Promise<DayDetail>
  compare(a: string, b: string, f: Filters): Promise<{ a: CohortSide; b: CohortSide }>
  feedback(status?: string, category?: string): Promise<FeedbackPage>
  addNote(feedbackId: string, body: string): Promise<void>
  setFeedbackHandled(feedbackId: string, handled: boolean): Promise<void>
  inquiries(): Promise<{ items: InquirySummary[] }>
  inquiry(id: string): Promise<Investigation>
  /** `section` may be empty on a follow-up: the parent's is kept (ADR-132). */
  ask(section: string | null, question: string, f: Filters | null, parentId?: string): Promise<Investigation>
  setFollowUp(id: string, on: string | null): Promise<void>
  rerun(id: string): Promise<Investigation>
  definitions(): Promise<Definitions>
  notifications(f: Filters, windowHours?: number): Promise<NotificationsPage>
  notificationSettings(): Promise<NotificationSettingsView>
  saveNotificationSettings(s: NotificationSettings): Promise<NotificationSettingsView>
  notificationCampaigns(): Promise<NotificationCampaigns>
  editNotificationCampaign(id: string, c: { titleTemplate: string; bodyTemplate: string; isActive: boolean }): Promise<NotificationCampaign>
  addNotificationCampaign(c: CampaignInput): Promise<NotificationCampaign>
  missions(f: Filters): Promise<MissionsPage>
  missionSettings(): Promise<MissionSettingsView>
  saveMissionSettings(s: MissionSettings): Promise<MissionSettingsView>
  rewards(f: Filters): Promise<RewardsPage>
  rewardSettings(): Promise<RewardSettingsView>
  saveRewardSettings(s: RewardSettings): Promise<RewardSettingsView>
  /** Adds the achievement, or rewrites the one with this key. */
  saveAchievement(key: string, a: AchievementInput): Promise<void>
  decisions(q?: { status?: string; area?: string; q?: string }): Promise<{ items: DecisionRow[]; counts: { proposed: number; active: number; due: number; closed: number } }>
  decision(id: string): Promise<DecisionDetail>
  proposeDecision(d: DecisionInput): Promise<{ id: string }>
  editDecision(id: string, d: DecisionInput): Promise<void>
  transition(id: string, t: { action: string; on?: string | null; reviewOn?: string | null; verdict?: string | null; note?: string | null }): Promise<void>
  changes(q?: { kind?: string; experiments?: boolean }): Promise<{ items: ChangeRow[]; kinds: string[] }>
  change(id: string): Promise<ChangeDetail>
  recordChange(c: ChangeInput): Promise<{ id: string }>
  editChange(id: string, c: ChangeInput): Promise<void>
  concludeChange(id: string, c: { result?: string | null; sideEffects?: string | null; recommendation?: string | null; verdict?: string | null; freezeEvaluation?: boolean }): Promise<void>
  aiConversations(q?: string, archived?: boolean): Promise<{ items: AiConversation[] }>
  aiConversation(id: string): Promise<{ conversation: AiConversation; messages: AiMessage[] }>
  aiSend(text: string, conversationId?: string): Promise<{ conversation: { id: string; title: string }; user: AiMessage; reply: AiMessage }>
  aiRegenerate(conversationId: string): Promise<{ reply: AiMessage }>
  aiPatch(id: string, patch: { title?: string; archived?: boolean }): Promise<void>
  aiDelete(id: string): Promise<void>
  aiSaveInvestigation(messageId: string): Promise<{ id: string }>
  system(): Promise<SystemInfo>
  validation(days: number): Promise<EventValidation>
  audit(): Promise<{ items: AuditItem[] }>
}

/** An error the UI can show: a code to branch on and a message to read. */
export class ApiError extends Error {
  readonly status: number
  readonly code: string
  constructor(status: number, code: string, message: string) {
    super(message)
    this.status = status
    this.code = code
  }
}

const STORAGE_KEY = 'wordos.admin.session'

/**
 * Where the session lives.
 *
 * `sessionStorage`, not `localStorage`: it dies with the tab. An admin session
 * opens every learner's history, and a token that outlives the window on a
 * shared machine is the easiest way to lose that.
 */
export const sessionStore = {
  read(): Session | null {
    try {
      const raw = sessionStorage.getItem(STORAGE_KEY)
      return raw ? (JSON.parse(raw) as Session) : null
    } catch {
      return null
    }
  },
  write(s: Session | null) {
    try {
      if (s) sessionStorage.setItem(STORAGE_KEY, JSON.stringify(s))
      else sessionStorage.removeItem(STORAGE_KEY)
    } catch {
      /* private mode: the session simply lasts as long as the page */
    }
  },
}

function query(params: Record<string, string | number | undefined | null>): string {
  const q = new URLSearchParams()
  for (const [k, v] of Object.entries(params)) {
    if (v !== undefined && v !== null && v !== '') q.set(k, String(v))
  }
  const s = q.toString()
  return s ? `?${s}` : ''
}

export class HttpAdminApi implements AdminApi {
  private session: Session | null = sessionStore.read()
  private refreshing: Promise<boolean> | null = null
  private readonly base: string
  private readonly onSignedOut: () => void

  constructor(base: string, onSignedOut: () => void) {
    this.base = base
    this.onSignedOut = onSignedOut
  }

  private async request<T>(path: string, init: RequestInit = {}, retry = true): Promise<T> {
    const headers = new Headers(init.headers)
    if (init.body) headers.set('Content-Type', 'application/json')
    if (this.session) headers.set('Authorization', `Bearer ${this.session.token}`)

    let response: Response
    try {
      response = await fetch(`${this.base}${path}`, { ...init, headers })
    } catch {
      throw new ApiError(0, 'NETWORK', 'تعذر الوصول إلى الخادم. تحقق من الاتصال.')
    }

    // An expired access token is renewed once, quietly; a second 401 means the
    // session is really over.
    if (response.status === 401 && retry && this.session && (await this.refresh())) {
      return this.request<T>(path, init, false)
    }
    if (response.status === 401) {
      this.setSession(null)
      this.onSignedOut()
    }

    if (!response.ok) {
      let code = 'ERROR'
      let message = 'حدث خطأ غير متوقع.'
      try {
        const body = await response.json()
        code = body?.error?.code ?? code
        message = body?.error?.message ?? message
        // A validation answer names the fields; the page marks them.
        if (body?.errors) { code = 'VALIDATION'; message = `قيم غير مقبولة: ${Object.keys(body.errors).join('، ')}` }
      } catch {
        /* not JSON */
      }
      if (response.status === 403) message = 'ليست لديك صلاحية لهذا القسم.'
      if (response.status === 429) message = 'طلبات كثيرة. انتظر قليلًا ثم حاول مجددًا.'
      if (response.status === 503) message = 'الخادم مشغول الآن. حاول بعد لحظات.'
      throw new ApiError(response.status, code, message)
    }

    if (response.status === 204) return undefined as T
    return (await response.json()) as T
  }

  private setSession(s: Session | null) {
    this.session = s
    sessionStore.write(s)
  }

  private refresh(): Promise<boolean> {
    this.refreshing ??= (async () => {
      try {
        const r = await fetch(`${this.base}/auth/refresh`, {
          method: 'POST',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ refreshToken: this.session?.refreshToken }),
        })
        if (!r.ok) return false
        this.setSession((await r.json()) as Session)
        return true
      } catch {
        return false
      } finally {
        this.refreshing = null
      }
    })()
    return this.refreshing
  }

  async login(email: string, password: string): Promise<Session> {
    const s = await this.request<Session>('/auth/login', {
      method: 'POST',
      body: JSON.stringify({ email, password }),
    }, false)
    if (s.user.role !== 'OWNER' && s.user.role !== 'ANALYST') {
      throw new ApiError(403, 'NOT_ADMIN', 'هذا الحساب لا يملك صلاحية الدخول إلى لوحة الإدارة.')
    }
    this.setSession(s)
    return s
  }

  async logout(): Promise<void> {
    const refreshToken = this.session?.refreshToken
    try {
      if (refreshToken) {
        await this.request('/auth/logout', { method: 'POST', body: JSON.stringify({ refreshToken }) }, false)
      }
    } finally {
      this.setSession(null)
    }
  }

  meta = () => this.request<Meta>('/admin/intel/meta')
  overview = (f: Filters) => this.request<Overview>(`/admin/intel/overview${query({ ...f })}`)
  difficulty = (f: DifficultyFilters) => this.request<DifficultyReport>(`/admin/intel/difficulty${query({ ...f })}`)
  learning = (f: Filters) => this.request<Learning>(`/admin/intel/learning${query({ ...f })}`)
  skill = (skill: string, f: Filters) =>
    this.request<SkillDetail>(`/admin/intel/skills/${skill}${query({ ...f })}`)
  behavior = (f: Filters) => this.request<Behavior>(`/admin/intel/behavior${query({ ...f })}`)
  friction = (key: string, f: Filters) =>
    this.request<FrictionDetail>(`/admin/intel/friction/${key}${query({ ...f })}`)
  retention = (f: Filters) => this.request<Retention>(`/admin/intel/retention${query({ ...f })}`)
  funnel = (f: Filters, q: FunnelQuery = {}) => this.request<FunnelReport>(`/admin/intel/funnel${query({ ...f, ...q })}`)
  stoppedStudents = (stage: string, f: Filters, q: FunnelQuery = {}) =>
    this.request<{ total: number; rows: UserRow[] }>(`/admin/intel/funnel/stopped${query({ ...f, ...q, stage })}`)
  stoppedWords = (stage: string, f: Filters, q: FunnelQuery = {}) =>
    this.request<{ total: number; words: StoppedWord[] }>(`/admin/intel/funnel/stopped${query({ ...f, ...q, stage, kind: 'word' })}`)
  users = (f: Filters & { q?: string; sort?: string }) =>
    this.request<UsersList>(`/admin/intel/users${query({ ...f })}`)
  attention = (f: Filters) => this.request<AttentionGroups>(`/admin/intel/users/attention${query({ ...f })}`)
  user = (id: string) => this.request<User360>(`/admin/intel/users/${id}`)
  timeline = (id: string, verbose: boolean) =>
    this.request<{ events: TimelineEvent[] }>(`/admin/intel/users/${id}/timeline${query({ verbose: verbose ? 'true' : undefined })}`)
  day = (id: string, date: string) => this.request<DayDetail>(`/admin/intel/users/${id}/days/${date}`)
  compare = (a: string, b: string, f: Filters) =>
    this.request<{ a: CohortSide; b: CohortSide }>(`/admin/intel/cohorts/compare${query({ ...f, a, b })}`)
  feedback = (status?: string, category?: string) =>
    this.request<FeedbackPage>(`/admin/intel/feedback${query({ status, category })}`)
  addNote = async (id: string, body: string) => {
    await this.request(`/admin/intel/feedback/${id}/notes`, { method: 'POST', body: JSON.stringify({ body }) })
  }
  setFeedbackHandled = async (id: string, handled: boolean) => {
    await this.request(`/admin/intel/feedback/${id}`, { method: 'PATCH', body: JSON.stringify({ handled }) })
  }
  inquiries = () => this.request<{ items: InquirySummary[] }>('/admin/intel/inquiries')
  inquiry = (id: string) => this.request<Investigation>(`/admin/intel/inquiries/${id}`)
  ask = (section: string | null, question: string, filter: Filters | null, parentId?: string) =>
    this.request<Investigation>('/admin/intel/inquiries', {
      method: 'POST',
      body: JSON.stringify({ section, question, filter, parentId }),
    })
  setFollowUp = async (id: string, on: string | null) => {
    await this.request(`/admin/intel/inquiries/${id}`, { method: 'PATCH', body: JSON.stringify({ on }) })
  }
  rerun = (id: string) => this.request<Investigation>(`/admin/intel/inquiries/${id}/rerun`, { method: 'POST' })
  definitions = () => this.request<Definitions>('/admin/intel/definitions')
  notifications = (f: Filters, windowHours?: number) =>
    this.request<NotificationsPage>(`/admin/intel/notifications${query({ ...f, window: windowHours })}`)
  notificationSettings = () => this.request<NotificationSettingsView>('/admin/intel/notifications/settings')
  saveNotificationSettings = (s: NotificationSettings) =>
    this.request<NotificationSettingsView>('/admin/intel/notifications/settings', { method: 'PUT', body: JSON.stringify(s) })
  notificationCampaigns = () => this.request<NotificationCampaigns>('/admin/intel/notifications/campaigns')
  editNotificationCampaign = (id: string, c: { titleTemplate: string; bodyTemplate: string; isActive: boolean }) =>
    this.request<NotificationCampaign>(`/admin/intel/notifications/campaigns/${id}`, { method: 'PUT', body: JSON.stringify(c) })
  addNotificationCampaign = (c: CampaignInput) =>
    this.request<NotificationCampaign>('/admin/intel/notifications/campaigns', { method: 'POST', body: JSON.stringify(c) })
  missions = (f: Filters) => this.request<MissionsPage>(`/admin/intel/missions${query({ ...f })}`)
  missionSettings = () => this.request<MissionSettingsView>('/admin/intel/missions/settings')
  saveMissionSettings = (s: MissionSettings) =>
    this.request<MissionSettingsView>('/admin/intel/missions/settings', { method: 'PUT', body: JSON.stringify(s) })
  rewards = (f: Filters) => this.request<RewardsPage>(`/admin/intel/rewards${query({ ...f })}`)
  rewardSettings = () => this.request<RewardSettingsView>('/admin/intel/rewards/settings')
  saveRewardSettings = (s: RewardSettings) =>
    this.request<RewardSettingsView>('/admin/intel/rewards/settings', { method: 'PUT', body: JSON.stringify(s) })
  saveAchievement = (key: string, a: AchievementInput) =>
    this.request<void>(`/admin/intel/rewards/achievements/${encodeURIComponent(key)}`, { method: 'PUT', body: JSON.stringify(a) })
  decisions = (q: { status?: string; area?: string; q?: string } = {}) =>
    this.request<{ items: DecisionRow[]; counts: { proposed: number; active: number; due: number; closed: number } }>(`/admin/intel/decisions${query(q)}`)
  decision = (id: string) => this.request<DecisionDetail>(`/admin/intel/decisions/${id}`)
  proposeDecision = (d: DecisionInput) =>
    this.request<{ id: string }>('/admin/intel/decisions', { method: 'POST', body: JSON.stringify(d) })
  editDecision = async (id: string, d: DecisionInput) => {
    await this.request(`/admin/intel/decisions/${id}`, { method: 'PUT', body: JSON.stringify(d) })
  }
  transition = async (id: string, t: { action: string; on?: string | null; reviewOn?: string | null; verdict?: string | null; note?: string | null }) => {
    await this.request(`/admin/intel/decisions/${id}/transition`, { method: 'POST', body: JSON.stringify(t) })
  }
  changes = (q: { kind?: string; experiments?: boolean } = {}) =>
    this.request<{ items: ChangeRow[]; kinds: string[] }>(`/admin/intel/changes${query({ kind: q.kind, experiments: q.experiments === undefined ? undefined : String(q.experiments) })}`)
  change = (id: string) => this.request<ChangeDetail>(`/admin/intel/changes/${id}`)
  recordChange = (c: ChangeInput) =>
    this.request<{ id: string }>('/admin/intel/changes', { method: 'POST', body: JSON.stringify(c) })
  editChange = async (id: string, c: ChangeInput) => {
    await this.request(`/admin/intel/changes/${id}`, { method: 'PUT', body: JSON.stringify(c) })
  }
  concludeChange = async (id: string, c: { result?: string | null; sideEffects?: string | null; recommendation?: string | null; verdict?: string | null; freezeEvaluation?: boolean }) => {
    await this.request(`/admin/intel/changes/${id}/conclude`, { method: 'POST', body: JSON.stringify(c) })
  }
  aiConversations = (q?: string, archived?: boolean) =>
    this.request<{ items: AiConversation[] }>(`/admin/intel/ai/conversations${query({ q, archived: archived ? 'true' : undefined })}`)
  aiConversation = (id: string) =>
    this.request<{ conversation: AiConversation; messages: AiMessage[] }>(`/admin/intel/ai/conversations/${id}`)
  aiSend = (text: string, conversationId?: string) =>
    this.request<{ conversation: { id: string; title: string }; user: AiMessage; reply: AiMessage }>('/admin/intel/ai/messages', {
      method: 'POST', body: JSON.stringify({ text, conversationId }),
    })
  aiRegenerate = (conversationId: string) =>
    this.request<{ reply: AiMessage }>(`/admin/intel/ai/conversations/${conversationId}/regenerate`, { method: 'POST' })
  aiPatch = async (id: string, patch: { title?: string; archived?: boolean }) => {
    await this.request(`/admin/intel/ai/conversations/${id}`, { method: 'PATCH', body: JSON.stringify(patch) })
  }
  aiDelete = async (id: string) => {
    await this.request(`/admin/intel/ai/conversations/${id}`, { method: 'DELETE' })
  }
  aiSaveInvestigation = (messageId: string) =>
    this.request<{ id: string }>(`/admin/intel/ai/messages/${messageId}/investigation`, { method: 'POST' })
  system = () => this.request<SystemInfo>('/admin/intel/system')
  validation = (days: number) => this.request<EventValidation>(`/admin/intel/validation?days=${days}`)
  audit = () => this.request<{ items: AuditItem[] }>('/admin/intel/audit')

  hasSession = () => this.session !== null
}
