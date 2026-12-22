import type { AdminApi, FunnelQuery } from './client'
import type {
  DifficultyFilters, DifficultyReport, AiConversation, AiMessage, AttentionGroups, Behavior, ChangeDetail, ChangeInput, DayDetail, ChangeRow, CohortSide, DecisionDetail, DecisionInput,
  DecisionRow, Definitions, Evaluation, FeedbackItem, FeedbackPage, Filters, FrictionDetail, FunnelReport, FunnelResult, StopReason,
  AchievementInput, AchievementRow, RewardRank, RewardSettings, RewardSettingsView, RewardsPage, FrictionItem, InquirySummary, Investigation, Kpi,
  Learning, MeasureDef, Meta, MissionSettings, MissionSettingsView, MissionsPage, NotificationsPage, Overview, Retention, Session, CampaignInput,
  NotificationCampaign, NotificationCampaigns, NotificationFigures, NotificationSettings, NotificationSettingsView,
  Skill, SkillDetail, SkillSummary, TimelineEvent, User360, UserRow,
} from './types'

/**
 * A disposable stand-in for the admin API, for building the UI with no backend.
 *
 * Deterministic (seeded), so a screenshot taken today matches one taken
 * tomorrow. Shapes are the real contract's; the numbers are invented and the
 * page says so in its banner. Never imported by anything except `api/index.ts`.
 */

const NOTIFICATION_SETTINGS: NotificationSettings = {
  enabled: true, morningHour: 8, afternoonHour: 14, eveningHour: 20, defaultPreferredTime: 'EVENING', quietFromHour: 22, quietUntilHour: 7,
  horizonDays: 7, maxPerDay: 1, maxPerWeek: 7, reviewEveryDays: 3, progressEveryDays: 3, attributionHours: 24,
}

const MISSION_SETTINGS: MissionSettings = {
  enabled: true, restDayEnabled: true, restDay: 'FRIDAY', weekStartsOn: 'SATURDAY', capDutiesAtDailyTarget: true,
  reinforcementEnabled: true, modes: ['MULTIPLE_CHOICE', 'READING', 'LISTENING'], reinforcementWords: 10,
  minAttemptHistory: 2, minIncorrectAttempts: 4, lowAccuracy: 0.6, minRecentMistakes: 2, recentDays: 14,
  reviewCooldownDays: 7, preventRepeats: true,
  weights: { incorrectAttempts: 35, firstAttemptAccuracy: 20, overallAccuracy: 15, recentMistakes: 15, retries: 5, previousReview: 5, timeSinceRecall: 5 },
  filmEnabled: true, filmAutoGenerate: true, filmMinWords: 1, filmMaxWords: 20, filmTargetLines: 22, filmStoryQuestions: 3,
  filmAudioRetentionDays: 7, filmMaxAttempts: 3,
}

const SKILLS: Skill[] = ['READING', 'LISTENING', 'SPEAKING', 'WRITING', 'SPELLING']
const NAMES = ['أحمد سالم', 'سارة علي', 'محمد حسن', 'نورة خالد', 'يوسف عمر', 'ريم فهد', 'خالد ناصر', 'هند سعيد',
  'عبدالله مراد', 'لينا جمال', 'فيصل منصور', 'مها راشد', 'طارق زيد', 'دانة سامي', 'بدر وليد', 'جود ماجد',
  'سلمان إبراهيم', 'غادة يحيى', 'تركي أنس', 'رهف صالح', 'ماجد عادل', 'شهد كريم', 'حمد ياسر', 'أسماء طلال']
const WORDS = [['perspective', 'منظور'], ['achieve', 'يحقق'], ['reliable', 'موثوق'], ['negotiate', 'يتفاوض'],
  ['curious', 'فضولي'], ['emerge', 'يظهر'], ['significant', 'مهم'], ['abandon', 'يتخلى'], ['thorough', 'شامل'],
  ['estimate', 'يقدّر'], ['launch', 'يطلق'], ['generous', 'كريم'], ['decline', 'يرفض'], ['vivid', 'حيّ']]

function rng(seed: number) {
  let s = seed >>> 0
  return () => {
    s = (s * 1664525 + 1013904223) >>> 0
    return s / 2 ** 32
  }
}
const r = rng(42)
const int = (min: number, max: number) => Math.floor(min + r() * (max - min + 1))
const pick = <T,>(xs: T[]) => xs[Math.floor(r() * xs.length)]
const day = (offset: number) => {
  const d = new Date()
  d.setDate(d.getDate() - offset)
  return d.toISOString().slice(0, 10)
}
const iso = (offsetDays: number, hours = 0) => new Date(Date.now() - offsetDays * 864e5 - hours * 36e5).toISOString()

const rank = (key: string, nameAr: string, nameEn: string, look: number, color: string, xp: number, asks: [string, number][]): RewardRank =>
  ({ key, nameAr, nameEn, look, color, active: true, xp, requirements: asks.map(([metric, target]) => ({ metric, target })) })

const REWARD_SETTINGS: RewardSettings = {
  enabled: true, xpEnabled: true, achievementsEnabled: true, shieldsEnabled: true, avatarEnabled: true, campaignsEnabled: true,
  milestoneXpEnabled: true, disabledCategories: [], consistentWeekDays: 4, upcomingCount: 4,
  xp: [['SKILL_PASSED', 10], ['WORD_ACTIVATED', 50], ['DAILY_MISSION', 20], ['WEEKLY_REVIEW', 30], ['WEEKLY_FILM', 40], ['CONSISTENT_WEEK', 50]]
    .map(([reason, points]) => ({ reason: reason as string, points: points as number, enabled: true })),
  shields: [
    rank('BRONZE', 'الدرع البرونزي', 'Bronze Shield', 1, '#B87333', 50, [['WORDS_ADDED', 5], ['SKILLS_COMPLETED', 10], ['LEARNING_DAYS', 3]]),
    rank('SILVER', 'الدرع الفضي', 'Silver Shield', 2, '#8E9BAE', 150, [['WORDS_ADDED', 20], ['ACTIVE_WORDS', 5], ['LEARNING_DAYS', 10]]),
  ],
  avatarStages: [
    rank('BEGINNER', 'المبتدئ', 'Beginner', 1, '#8A7CF0', 0, []),
    rank('DEVELOPING', 'الصاعد', 'Developing', 2, '#3B9EDB', 30, [['SKILLS_COMPLETED', 15], ['LEARNING_DAYS', 4]]),
  ],
  campaigns: [{ key: 'WINTER', nameAr: 'أسبوع الشتاء', nameEn: 'Winter Week', from: iso(0).slice(0, 10), to: iso(-6).slice(0, 10), multiplier: 2, active: true, reasons: ['SKILL_PASSED'] }],
}

const achievement = (key: string, category: string, metric: string, threshold: number, titleAr: string, titleEn: string, xp: number, sortOrder: number): AchievementRow => ({
  key, category, metric, threshold, titleAr, titleEn, descriptionAr: titleAr, descriptionEn: titleEn, xp, active: true, sortOrder,
  startsOn: null, endsOn: null, holders: Math.max(0, 24 - threshold), unlockedInPeriod: Math.max(0, 9 - threshold),
})
const wait = <T,>(value: T, ms = 250) => new Promise<T>((ok) => setTimeout(() => ok(structuredClone(value)), ms))

const FLAGS = ['recently_inactive', 'high_abandonment', 'repeated_failures', 'speaking_failure', 'high_overdue', 'hoarder']

const USERS: UserRow[] = NAMES.map((name, i) => {
  const joined = int(1, 80)
  const last = Math.min(joined, int(0, 12))
  const words = int(2, 40)
  return {
    id: `00000000-0000-4000-8000-${String(i).padStart(12, '0')}`,
    name,
    email: `user${i + 1}@example.com`,
    phone: `+96650000${String(1000 + i)}`,
    joinedAt: iso(joined),
    lastActiveAt: iso(last, int(0, 20)),
    activeDays: int(1, Math.max(1, joined)),
    sessions: int(1, 60),
    words,
    mastered: int(0, Math.floor(words / 2)),
    level: pick(['A2', 'B1', 'B1_PLUS', 'B2', 'C1']),
    status: last >= 3 ? 'inactive' : joined < 3 ? 'new' : 'active',
    streak: last === 0 ? int(1, 9) : 0,
    flags: r() < 0.35 ? [pick(FLAGS)] : [],
  }
})

function summary(skill: Skill, shift = 0): SkillSummary {
  const base: Record<Skill, number> = { READING: 0.78, LISTENING: 0.66, SPEAKING: 0.58, WRITING: 0.7, SPELLING: 0.74 }
  const sessions = int(30, 140)
  const abandoned = Math.floor(sessions * (skill === 'SPEAKING' ? 0.31 : skill === 'LISTENING' ? 0.22 : 0.12) * (1 + shift))
  const passed = int(40, 200)
  const failed = Math.floor(passed * (1 - base[skill]) * (1 + shift))
  const questions = sessions * 6
  return {
    skill, sessions, started: sessions + 3, completed: sessions - abandoned - int(0, 4), abandoned, practice: int(0, 12), words: int(30, 120),
    questions, attempts: Math.floor(questions * 1.3), passed, failed,
    firstAttemptAccuracy: base[skill] - shift * 0.1, overallAccuracy: base[skill] - 0.08 - shift * 0.05,
    passRate: passed / (passed + failed), failRate: failed / (passed + failed), retryRate: 0.18 + r() * 0.2,
    abandonmentRate: abandoned / sessions, avgSessionMs: int(120, 600) * 1000, medianSessionMs: int(90, 420) * 1000,
    medianAnswerMs: int(6, 40) * 1000,
  }
}

const SKILL_SUMMARIES = SKILLS.map((s) => summary(s))
const PREV_SUMMARIES = SKILLS.map((s) => summary(s, -0.15))

function kpi(key: string, label: string, value: number, previous: number, format: Kpi['format'], hint?: string): Kpi {
  return { key, label, value, previous, format, hint }
}

function period(f: Filters) {
  const days = f.days ?? 30
  return {
    from: iso(days), to: iso(0), prevFrom: iso(days * 2), prevTo: iso(days), days, learners: USERS.length,
  }
}

const REASONS: Record<Skill, [string, string, string][]> = {
  READING: [['misunderstood_context', 'فهم خاطئ للسياق', 'learning'], ['vocabulary_meaning', 'مشكلة في معنى الكلمة', 'learning'], ['too_difficult', 'المحتوى صعب — خُفّض المستوى', 'content'], ['abandoned', 'انسحب قبل النهاية', 'ux']],
  LISTENING: [['could_not_hear', 'صعوبة في السماع — إعادة تشغيل متكررة', 'content'], ['misunderstood_context', 'فهم خاطئ للسياق', 'learning'], ['abandoned', 'انسحب قبل النهاية', 'ux'], ['no_answer', 'لم يُجب', 'ux']],
  SPEAKING: [['did_not_use_word', 'لم يستخدم الكلمة المطلوبة', 'learning'], ['wrong_meaning', 'معنى خاطئ', 'learning'], ['grammar', 'Grammar', 'learning'], ['did_not_answer', 'لم يتكلم', 'ux'], ['abandoned', 'انسحب قبل النهاية', 'ux']],
  WRITING: [['wrong_usage', 'استخدام خاطئ / Collocation', 'learning'], ['missing_target_word', 'الكلمة غير موجودة في الجملة', 'learning'], ['grammar', 'Grammar', 'learning'], ['ai_fallback', 'تقييم احتياطي — الـAI لم يجب', 'ai']],
  SPELLING: [['wrong_letters', 'حروف خاطئة', 'learning'], ['failed_with_hints', 'فشل رغم التلميحات', 'content'], ['abandoned', 'انسحب قبل النهاية', 'ux']],
}

const FAILURES = SKILLS.map((skill) => {
  const reasons = REASONS[skill].map(([key, label, category]) => ({ key, label, category, count: int(3, 40) }))
    .sort((a, b) => b.count - a.count)
  return { skill, total: reasons.reduce((s, x) => s + x.count, 0), reasons }
})

const FRICTION: FrictionItem[] = [
  { key: 'listening_replay', title: 'إعادة تشغيل الصوت في Listening', description: 'متوسط إعادات التشغيل لكل Session — المرتفع يعني أن الصوت سريع أو صعب', skill: 'LISTENING', value: 4.6, format: 'num', baseline: 2.9, affectedUsers: 9, severity: 'high', category: 'content' },
  { key: 'abandon_speaking', title: 'الانسحاب من Speaking', description: 'تمارين بدأت ولم تكتمل', skill: 'SPEAKING', value: 0.31, format: 'pct', baseline: 0.24, affectedUsers: 7, severity: 'medium', category: 'ux' },
  { key: 'reading_translation', title: 'تكرار فتح الترجمة في Reading', description: 'ترجمات مفتوحة لكل Session', skill: 'READING', value: 5.2, format: 'num', baseline: 4.8, affectedUsers: 14, severity: 'medium', category: 'content' },
  { key: 'retry', title: 'إعادة المحاولة', description: 'أسئلة احتاجت أكثر من محاولة', skill: null, value: 0.24, format: 'pct', baseline: 0.26, affectedUsers: 18, severity: 'low', category: 'learning' },
  { key: 'immediate_back', title: 'رجوع فوري', description: 'غادر شاشة التمرين خلال أقل من 4 ثوانٍ', skill: null, value: 11, format: 'int', baseline: null, affectedUsers: 6, severity: 'low', category: 'ux' },
  { key: 'ai_errors', title: 'أخطاء الـAI والمحتوى الاحتياطي', description: 'طلبات فشلت أو Sessions استخدمت محتوى احتياطيًا', skill: null, value: 0.018, format: 'pct', baseline: null, affectedUsers: 3, severity: 'low', category: 'ai' },
]

const FEEDBACK: FeedbackItem[] = [
  ['الصوت في Listening سريع جدًا على مستوى B1', 'LISTENING'], ['ما فهمت ليش فشلت في Speaking مع إني استخدمت الكلمة', 'SPEAKING'],
  ['أتمنى يكون فيه وضع ليلي أوضح', 'OTHER'], ['الصوت سريع شوي في الاستماع', 'LISTENING'], ['التلميحات في التهجئة ممتازة', 'SPELLING'],
].map(([body, category], i) => ({
  id: `f-${i}`, body, category, status: i < 3 ? 'NEW' : 'HANDLED', createdAt: iso(i * 2 + 1), handledAt: i < 3 ? null : iso(i),
  appVersion: '1.2.0', platform: i % 2 ? 'ios' : 'android',
  user: { id: USERS[i].id, name: USERS[i].name, email: USERS[i].email, phone: USERS[i].phone },
  notes: i === 0 ? [{ id: 'n1', body: 'Investigating Listening speed at B1.', author: 'Owner', createdAt: iso(0) }] : [],
}))

const HISTORY: InquirySummary[] = [
  { id: 'q-1', section: 'speaking', question: 'لماذا Speaking لديه Abandonment مرتفع؟', summary: 'أغلب الانسحاب يحدث بعد أول رد خاطئ في المحادثة، ويتركز في B1+.', interpretedBy: 'ai', createdAt: iso(3), author: 'Owner' },
]

const campaign = (id: string, campaignName: string, situation: string, type: NotificationCampaign['type'], language: 'ar' | 'en', titleTemplate: string, bodyTemplate: string): NotificationCampaign => ({
  id, campaignName, situation, type, language, titleTemplate, bodyTemplate, deepLink: '/mission', isActive: true, createdAt: iso(3),
  previewTitle: titleTemplate.replace('{skill}', 'الاستماع'), previewBody: bodyTemplate.replace('{words}', '3 كلمات'),
})
const MOCK_CAMPAIGNS: NotificationCampaign[] = [
  campaign('c1', 'skill_ready', 'SKILL_READY', 'SKILL_READY', 'ar', 'مهارة {skill} جاهزة!', 'لديك {words} بانتظارك. لنتدرّب!'),
  campaign('c2', 'skill_ready', 'SKILL_READY', 'SKILL_READY', 'en', 'Your {skill} skill is ready!', "You have {words} waiting for you. Let's practise!"),
  campaign('c3', 'mission_waiting', 'MISSION_WAITING', 'DAILY_MISSION', 'ar', 'مهمتك اليومية بانتظارك!', 'أكمل أنشطة اليوم وواصل التقدم نحو المفردات النشطة.'),
  campaign('c4', 'weekly_film', 'WEEKLY_FILM', 'WEEKLY_FILM', 'ar', 'قصتك الأسبوعية بانتظارك!', 'شاهد كلماتك تنبض بالحياة في قصة صُنعت لك.'),
]

export class MockAdminApi implements AdminApi {
  async login(email: string): Promise<Session> {
    return wait({ token: 'mock', refreshToken: 'mock', expiresAt: iso(-1), user: { id: 'owner', email, displayName: 'Owner', role: 'OWNER' } })
  }
  async logout() {}

  meta(): Promise<Meta> {
    return wait({
      me: { id: 'owner', name: 'Owner (تجريبي)', email: 'owner@wordos.app', role: 'OWNER' },
      canSeeContact: true,
      skills: SKILLS,
      levels: ['A1', 'A2', 'B1', 'B2', 'C1', 'C2'],
      interests: [{ interest: 'technology', count: 12 }, { interest: 'football', count: 9 }, { interest: 'travel', count: 7 }],
      segments: [{ key: 'all', label: 'كل المستخدمين' }, { key: 'joined:30', label: 'انضموا خلال 30 يومًا' }, { key: 'inactive:3', label: 'غير نشطين منذ 3 أيام' }, { key: 'weak:speaking', label: 'ضعف في Speaking' }, { key: 'hoarders', label: 'أضافوا كثيرًا وأتقنوا قليلًا' }, { key: 'heavy', label: 'Heavy users' }],
      attention: FLAGS.map((key) => ({ key, label: key, description: '' })),
      funnel: [],
      tracking: { clientSince: iso(20), serverSince: iso(20) },
    })
  }

  overview(f: Filters): Promise<Overview> {
    const days = f.days ?? 30
    return wait({
      period: period(f),
      health: [
        kpi('total_users', 'إجمالي المستخدمين', 1248, 1151, 'int'),
        kpi('dau', 'النشطون اليوم', 214, 198, 'int'),
        kpi('wau', 'النشطون هذا الأسبوع', 612, 640, 'int'),
        kpi('mau', 'النشطون هذا الشهر', 1012, 934, 'int'),
        kpi('active_days', 'Active Days', 8420, 7810, 'int'),
        kpi('app_sessions', 'جلسات التطبيق', 18200, 17400, 'int'),
        kpi('sessions', 'جلسات التعلم', 12410, 11320, 'int'),
        kpi('learning_time', 'وقت التعلم', 61240, 57110, 'min'),
        kpi('retention_d7', 'Retention D7', 0.42, 0.39, 'pct'),
      ],
      engagement: Array.from({ length: days }, (_, i) => ({
        date: day(days - 1 - i), activeUsers: int(150, 260), sessions: int(300, 520), learningMinutes: int(1500, 2600), newUsers: int(2, 14),
      })),
      funnel: [
        ['registered', 'التسجيل', 320], ['first_word', 'أول كلمة', 249], ['first_practice', 'أول تمرين', 221],
        ['first_skill_passed', 'أول مهارة مجتازة', 170], ['second_skill_passed', 'ثاني مهارة مجتازة', 98], ['first_active', 'أول كلمة Active', 41],
      ].map(([key, label, count], i, all) => ({
        key: key as string, label: label as string, hint: '', count: count as number, share: (count as number) / 320,
        dropOff: i === 0 ? null : 1 - (count as number) / (all[i - 1][2] as number),
      })),
      lifecycle: {
        added: 3120, studied: 2840, learning: 5210, mature: 1840, active: 1520, archived: 320, deleted: 140, due: 860, overdue: 214,
        byStage: SKILLS.map((skill) => ({ skill, waiting: int(200, 900), due: int(60, 260), overdue: int(10, 90) })),
        trend: Array.from({ length: days }, (_, i) => ({ date: day(days - 1 - i), added: int(60, 140), passed: int(120, 260), activated: int(10, 40) })),
      },
      skills: SKILL_SUMMARIES,
      signals: [
        { severity: 'high', area: 'content', title: 'إعادة تشغيل الصوت في Listening', detail: 'متوسط 4.6 إعادات لكل Session مقابل 2.9 في الفترة السابقة', link: '/behavior/friction/listening_replay' },
        { severity: 'medium', area: 'ux', title: 'انسحاب مرتفع من SPEAKING', detail: '31% من التمارين لم تكتمل', link: '/learning/SPEAKING' },
        { severity: 'medium', area: 'ux', title: 'أكبر تسرب في Activation: أول كلمة Active', detail: '58% من المستخدمين لم يصلوا إلى هذه المرحلة', link: '/funnel' },
        { severity: 'low', area: 'feedback', title: '3 ملاحظات جديدة من المستخدمين', detail: 'لم تُقرأ بعد', link: '/feedback' },
      ],
    })
  }

  difficulty(f: DifficultyFilters): Promise<DifficultyReport> {
    return wait(mockDifficulty(f))
  }

  learning(f: Filters): Promise<Learning> {
    return wait({
      period: period(f),
      skills: SKILLS.map((_, i) => ({ current: SKILL_SUMMARIES[i], previous: PREV_SUMMARIES[i] })),
      failures: FAILURES,
      categories: [
        { category: 'learning', label: 'مشكلة تعلم', count: 210 }, { category: 'ux', label: 'مشكلة UX', count: 96 },
        { category: 'content', label: 'مشكلة محتوى', count: 71 }, { category: 'ai', label: 'مشكلة AI', count: 12 },
      ],
      levels: {
        flows: [
          { skill: 'READING', from: 'A2', to: 'B1', count: 34, direction: 'up' }, { skill: 'READING', from: 'B1', to: 'B2', count: 21, direction: 'up' },
          { skill: 'SPEAKING', from: 'B2', to: 'B1', count: 18, direction: 'down' }, { skill: 'LISTENING', from: 'B1_PLUS', to: 'B1', count: 15, direction: 'down' },
          { skill: 'READING', from: 'B2', to: 'B1', count: 9, direction: 'down' },
        ],
        bySkill: [
          { skill: 'READING', up: 55, down: 12, manual: 50, system: 17 }, { skill: 'LISTENING', up: 14, down: 19, manual: 25, system: 8 },
          { skill: 'SPEAKING', up: 6, down: 22, manual: 24, system: 4 }, { skill: 'WRITING', up: 11, down: 7, manual: 12, system: 6 },
        ],
        byLevel: [{ level: 'B1', downgrades: 14, upgrades: 21 }, { level: 'B1_PLUS', downgrades: 15, upgrades: 4 }, { level: 'B2', downgrades: 27, upgrades: 8 }],
        distribution: [],
      },
      weeklyReview: {
        started: 410, completed: 322, users: 260, wordsReviewed: 3100, accuracy: 0.71, firstAttemptAccuracy: 0.64, medianMs: 240000, dropOff: 0.21,
        mostFailed: WORDS.slice(0, 6).map(([text, meaning]) => ({ text, meaning, failures: int(8, 30), attempts: int(30, 80), users: int(5, 20) })),
        trend: Array.from({ length: 8 }, (_, i) => ({ week: day((7 - i) * 7), reviews: int(30, 60), accuracy: 0.6 + r() * 0.15, firstAttempt: 0.55 + i * 0.015 })),
        afterEffect: { words: 640, firstTime: 0.58, nextTime: 0.71 },
      },
      mostFailedWords: WORDS.slice(0, 10).map(([text, meaning]) => ({
        text, meaning, failures: int(6, 40), users: int(3, 18), skills: [{ skill: pick(SKILLS), count: int(3, 20) }],
      })).sort((a, b) => b.failures - a.failures),
    })
  }

  skill(skill: string, f: Filters): Promise<SkillDetail> {
    const s = skill as Skill
    const i = SKILLS.indexOf(s)
    const days = f.days ?? 30
    return wait({
      period: period(f), skill: s, summary: SKILL_SUMMARIES[i], previous: PREV_SUMMARIES[i],
      content: [
        { key: 'completion', label: 'إكمال التمرين', value: 0.74, format: 'pct' },
        { key: 'replays_per_session', label: 'إعادات لكل Session', value: 3.1, format: 'num' },
        { key: 'level_changes', label: 'تغييرات المستوى', value: 22, format: 'int' },
        { key: 'median_answer', label: 'وقت الإجابة (وسيط)', value: 14000, format: 'ms' },
      ],
      failures: FAILURES[i],
      byUser: USERS.slice(0, 8).map((u) => ({ ...u, evidence: `${int(2, 9)} فشل · ${int(3, 20)} نجاح` })),
      byLevel: ['A2', 'B1', 'B1_PLUS', 'B2', 'C1'].map((level) => ({ level, sessions: int(5, 40), firstAttemptAccuracy: 0.5 + r() * 0.35, abandoned: int(0, 8) })),
      daily: Array.from({ length: days }, (_, d) => ({ date: day(days - 1 - d), passed: int(4, 20), failed: int(1, 9), sessions: int(3, 14) })),
      attempts: [{ attempts: '1', words: 120 }, { attempts: '2', words: 46 }, { attempts: '3', words: 18 }, { attempts: '4', words: 7 }, { attempts: '5+', words: 3 }],
      next: { recovered: 41, waiting: 23, deleted: 4, total: 68 },
      words: WORDS.slice(0, 8).map(([text, meaning]) => ({ text, meaning, failures: int(3, 20), users: int(2, 10), skills: [{ skill: s, count: int(3, 20) }] })),
      mostTranslated: s === 'READING' ? WORDS.slice(3, 10).map(([word]) => ({ word, count: int(5, 40) })) : null,
      levelFlows: [],
    })
  }

  behavior(f: Filters): Promise<Behavior> {
    return wait({
      period: period(f), tracked: true, friction: FRICTION,
      time: {
        metrics: [
          { key: 'median_session', label: 'وسيط مدة الـSession', value: 252000, format: 'ms' },
          { key: 'avg_session', label: 'متوسط مدة الـSession', value: 318000, format: 'ms' },
          { key: 'learning_time', label: 'وقت التعلم الفعلي', value: 3.6e9, format: 'ms' },
          { key: 'app_time', label: 'وقت التطبيق', value: 5.1e9, format: 'ms' },
          { key: 'time_per_question', label: 'الوقت لكل سؤال (وسيط)', value: 13000, format: 'ms' },
          { key: 'time_to_first_answer', label: 'من بدء التمرين إلى أول إجابة', value: 41000, format: 'ms' },
          { key: 'feedback_reading', label: 'وقت قراءة الـFeedback', value: 7000, format: 'ms' },
          { key: 'ai_p95', label: 'زمن استجابة الـAI (P95)', value: 6400, format: 'ms' },
        ],
        sessionDistribution: ['أقل من دقيقة', '1–3 دقائق', '3–5 دقائق', '5–10 دقائق', '10–20 دقيقة', '20–40 دقيقة', 'أكثر من 40 دقيقة'].map((label) => ({ label, count: int(10, 200) })),
        answerDistribution: ['< 5 ث', '5–15 ث', '15–30 ث', '30–60 ث', '1–2 د', '> 2 د'].map((label) => ({ label, count: int(20, 400) })),
        answerBySkill: SKILLS.map((skill) => ({ skill, median: int(5, 40) * 1000, p90: int(40, 120) * 1000, count: int(100, 900) })),
        aiByOperation: ['content', 'speaking_turn', 'writing', 'speaking_eval'].map((operation) => ({ operation, calls: int(100, 900), errors: int(0, 8), median: int(1200, 4000), p95: int(4000, 9000) })),
      },
      content: SKILLS.map((skill) => ({ skill, metrics: [
        { key: 'completion', label: 'إكمال التمرين', value: 0.6 + r() * 0.3, format: 'pct' },
        { key: 'x', label: skill === 'READING' ? 'ترجمات لكل Session' : skill === 'LISTENING' ? 'إعادات لكل Session' : 'محاولات لكل كلمة', value: 1 + r() * 4, format: 'num' },
        { key: 'level_changes', label: 'تغييرات المستوى', value: int(2, 30), format: 'int' },
      ] })),
      mostTranslated: WORDS.slice(0, 8).map(([word]) => ({ word, count: int(5, 50) })).sort((a, b) => b.count - a.count),
      screens: [{ screen: 'session', views: 1200, users: 300, medianMs: 240000, quickExits: 40 }, { screen: 'hub', views: 2100, users: 410, medianMs: 18000, quickExits: 0 }],
      errors: [{ code: 'NETWORK', count: 21, users: 9 }, { code: 'AI_BUSY', count: 4, users: 3 }],
    })
  }

  friction(key: string, f: Filters): Promise<FrictionDetail> {
    const item = FRICTION.find((x) => x.key === key) ?? FRICTION[0]
    return wait({
      period: period(f), item, users: USERS.slice(0, item.affectedUsers).map((u) => ({ ...u, evidence: `${int(2, 12)} حدثًا` })),
      outcome: { completed: 41, open: 3, abandoned: 17 },
      byLevel: [{ level: 'A2', sessions: 6 }, { level: 'B1', sessions: 29 }, { level: 'B2', sessions: 12 }],
      bySkill: [{ skill: item.skill ?? 'LISTENING', sessions: 47 }],
      byDay: Array.from({ length: 14 }, (_, i) => ({ date: day(13 - i), sessions: int(0, 7) })),
      performance: { affectedAccuracy: 0.52, othersAccuracy: 0.71 },
      content: [{ title: 'A Day at the Market', sessions: 9, level: 'B1' }, { title: 'The Science of Sleep', sessions: 6, level: 'B1' }],
    })
  }

  retention(f: Filters): Promise<Retention> {
    const curve = ['< يوم', '1–2 يوم', '2–3 أيام', '3–5 أيام', '5–7 أيام', '1–2 أسبوع', '2–4 أسابيع', '> 4 أسابيع']
      .map((label, i) => ({ label, minHours: [0, 24, 48, 72, 120, 168, 336, 672][i], attempts: int(30, 300), success: 0.9 - i * 0.06 - r() * 0.03 }))
    return this.learning(f).then((l) => ({
      period: period(f),
      kpis: [kpi('d1', 'D1 Retention', 0.61, 0.58, 'pct'), kpi('d7', 'D7 Retention', 0.42, 0.39, 'pct'), kpi('d30', 'D30 Retention', 0.27, 0.25, 'pct'),
        { key: 'returning', label: 'مستخدمون عائدون', value: 740, previous: null, format: 'int' },
        { key: 'recall_success', label: 'Recall Success', value: 0.73, previous: null, format: 'pct' },
        { key: 'recall_failure', label: 'Recall Failure', value: 0.27, previous: null, format: 'pct' }],
      cohorts: Array.from({ length: 8 }, (_, w) => ({
        cohort: day((7 - w) * 7), size: int(20, 60),
        weeks: Array.from({ length: 8 }, (_, k) => (k < 7 - w ? Math.max(0.08, 0.62 - k * 0.07 - r() * 0.05) : null)),
      })),
      recall: { curve, bySkill: SKILLS.map((skill) => ({ skill, curve: curve.map((c) => ({ ...c, success: c.success! - r() * 0.1 })) })), review: curve, samples: 1840, configuredGapDays: 2 },
      recovery: { failed: 420, recovered: 301, rate: 0.72, medianDays: 2.4 },
      weeklyReview: l.weeklyReview,
    }))
  }

  users(f: Filters & { q?: string }): Promise<{ total: number; segment: string | null; rows: UserRow[] }> {
    const rows = USERS.filter((u) => !f.q || u.name.includes(f.q))
    return wait({ total: rows.length, segment: f.segment ?? null, rows })
  }

  attention(): Promise<AttentionGroups> {
    const groups = FLAGS.map((key) => ({
      key, label: { recently_inactive: 'توقف مؤخرًا', high_abandonment: 'انسحاب مرتفع', repeated_failures: 'فشل متكرر', speaking_failure: 'فشل متكرر في Speaking', high_overdue: 'متأخرات كثيرة', hoarder: 'يضيف كثيرًا ويتقن قليلًا' }[key]!,
      description: '', users: USERS.filter((u) => u.flags.includes(key)).map((u) => ({ ...u, evidence: 'دليل تجريبي' })),
    })).filter((g) => g.users.length > 0)
    return wait({ total: groups.reduce((s, g) => s + g.users.length, 0), groups })
  }

  user(id: string): Promise<User360> {
    const row = USERS.find((u) => u.id === id) ?? USERS[0]
    return wait({
      header: { row, email: row.email, phone: row.phone, whatsapp: `https://wa.me/${row.phone?.slice(1)}`, onboarding: 'COMPLETE', interests: ['technology', 'football'], appVersion: '1.2.0', platform: 'ios', funnelStage: 'first_mastered' },
      states: { total: row.words, learning: row.words - row.mastered, mastered: row.mastered, active: row.mastered, archived: 1, deleted: 1, due: 4, overdue: 2 },
      periods: [['today', 'اليوم'], ['week', 'هذا الأسبوع'], ['month', 'هذا الشهر'], ['all', 'منذ التسجيل']].map(([key, label], i) => ({
        key, label, added: i * 4 + 1, passed: i * 7 + 2, failed: i * 2, mastered: i, archived: 0, sessions: i * 5 + 1,
      })),
      skills: SKILL_SUMMARIES.map((summary) => ({ summary, selectedLevel: 'B1', assessedLevel: 'B1' })),
      words: WORDS.map(([text, meaning], i) => ({
        id: `w${i}`, text, meaning, state: i < 3 ? 'ACTIVE' : 'LEARNING', currentSkill: i < 3 ? null : SKILLS[i % 5], addedAt: iso(i * 3),
        exposures: int(0, 6), due: i % 4 === 0, overdue: i % 7 === 0, failures: int(0, 4),
        skills: SKILLS.map((skill, k) => ({ skill, status: i < 3 || k < i % 5 ? 'PASSED' : k === i % 5 ? (i % 3 === 0 ? 'FAILED' : 'AVAILABLE') : 'PENDING', attempts: int(0, 3), failures: k === i % 5 && i % 3 === 0 ? 1 : 0 })),
      })),
      levels: [{ skill: 'READING', from: 'A2', to: 'B1', type: 'USER_MANUAL_CHANGE', reason: 'changed during a session', at: iso(5) }],
      feedback: [],
      attention: row.flags.map((key) => ({ key, label: key, evidence: 'دليل تجريبي' })),
      activity: Array.from({ length: 90 }, (_, i) => ({ date: day(89 - i), count: r() < 0.45 ? int(1, 12) : 0 })),
    })
  }

  timeline(): Promise<{ events: TimelineEvent[] }> {
    const steps: [string, string, TimelineEvent['tone'], Skill | null][] = [
      ['word_mastered', 'أتقن «perspective»', 'good', null], ['skill_passed', 'اجتاز Writing — perspective', 'good', 'WRITING'],
      ['session_started', 'بدأ Writing', 'neutral', 'WRITING'], ['skill_passed', 'اجتاز Listening — perspective', 'good', 'LISTENING'],
      ['answer', 'إجابة صحيحة — perspective', 'good', 'LISTENING'], ['answer', 'إجابة خاطئة — perspective', 'bad', 'LISTENING'],
      ['audio_replay', 'أعاد تشغيل الصوت', 'neutral', 'LISTENING'], ['audio_replay', 'أعاد تشغيل الصوت', 'neutral', 'LISTENING'],
      ['session_started', 'بدأ Listening', 'neutral', 'LISTENING'], ['skill_passed', 'اجتاز Reading — perspective', 'good', 'READING'],
      ['translation', 'فتح الترجمة — perspective', 'neutral', 'READING'], ['session_started', 'بدأ Reading', 'neutral', 'READING'],
      ['word_added', 'أضاف كلمة «perspective»', 'neutral', null], ['onboarding', 'أكمل اختبار المستوى', 'good', null], ['signup', 'التسجيل', 'neutral', null],
    ]
    return wait({ events: steps.map(([kind, title, tone, skill], i) => ({
      id: `t${i}`, at: iso(i * 0.6), kind, title, tone, skill, word: null, sessionId: null, detail: { المستوى: 'B1', المدة: `${int(5, 60)} ث` },
    })) })
  }

  compare(a: string, b: string): Promise<{ a: CohortSide; b: CohortSide }> {
    const side = (key: string, shift: number): CohortSide => ({
      key, label: key, size: int(40, 300),
      metrics: [
        { key: 'active_days', label: 'متوسط أيام النشاط', value: 6 + shift * 3, format: 'num' },
        { key: 'sessions', label: 'متوسط جلسات التعلم', value: 14 + shift * 6, format: 'num' },
        { key: 'mastered', label: 'متوسط الكلمات المتقنة', value: 4 + shift * 2, format: 'num' },
        { key: 'd7', label: 'D7 Retention', value: 0.4 + shift * 0.1, format: 'pct' },
      ],
      skills: SKILL_SUMMARIES.map((s) => ({ skill: s.skill, firstAttemptAccuracy: (s.firstAttemptAccuracy ?? 0) + shift * 0.05, passRate: s.passRate, abandonmentRate: s.abandonmentRate })),
    })
    return wait({ a: side(a, 0), b: side(b, -1) })
  }

  feedback(): Promise<FeedbackPage> {
    return wait({
      summary: { total: FEEDBACK.length, unread: FEEDBACK.filter((f) => f.status === 'NEW').length, lastWeek: 4, byCategory: [{ category: 'LISTENING', count: 2, unread: 1 }, { category: 'SPEAKING', count: 1, unread: 1 }, { category: 'OTHER', count: 1, unread: 1 }, { category: 'SPELLING', count: 1, unread: 0 }] },
      repeated: [{ term: 'الصوت', messages: 2, examples: ['f-0', 'f-3'] }, { term: 'سريع', messages: 2, examples: ['f-0', 'f-3'] }],
      items: FEEDBACK,
    })
  }
  async addNote(id: string, body: string) {
    FEEDBACK.find((f) => f.id === id)?.notes.push({ id: String(Date.now()), body, author: 'Owner', createdAt: new Date().toISOString() })
  }
  async setFeedbackHandled(id: string, handled: boolean) {
    const f = FEEDBACK.find((x) => x.id === id)
    if (f) f.status = handled ? 'HANDLED' : 'NEW'
  }

  inquiries() {
    return wait({ items: HISTORY })
  }
  async inquiry(id: string): Promise<Investigation> {
    const h = HISTORY.find((x) => x.id === id) ?? HISTORY[0]
    return this.ask(h.section, h.question)
  }
  ask(sectionOrNull: string | null, question: string, _f?: Filters | null, parentId?: string): Promise<Investigation> {
    const section = sectionOrNull ?? 'speaking'
    const inv: Investigation = {
      parentId: parentId ?? null, mode: section === 'discussion' ? 'discussion' : 'data',
      id: `q-${Date.now()}`, section, sectionLabel: section, question, createdAt: new Date().toISOString(), author: 'Owner',
      summary: 'الانسحاب من Speaking يتركز بعد أول رد لم يستخدم الكلمة المطلوبة، وأعلى ما يكون عند مستوى B1+.',
      evidence: [
        { label: 'Speaking — الانسحاب', value: 0.31, format: 'pct', previous: 0.24 },
        { label: 'Speaking — دقة المحاولة الأولى', value: 0.58, format: 'pct', previous: 0.61 },
        { label: 'استخدام الكلمة المطلوبة', value: 0.47, format: 'pct', context: 'الإجابات التي استخدمت كلمة مستهدفة' },
      ],
      charts: [{ id: 'failures_speaking', type: 'bar', title: 'أسباب الفشل في Speaking', unit: 'int', labels: REASONS.SPEAKING.map((x) => x[1]), series: [{ name: 'حالات', values: REASONS.SPEAKING.map(() => int(4, 30)) }] }],
      affectedUsers: USERS.slice(0, 6).map((u) => ({ ...u, evidence: 'انسحب من Speaking' })), affectedLabel: 'انسحبوا من Speaking',
      where: [{ dimension: 'المستوى', value: 'B1_PLUS', detail: 'أدنى دقة: 49%' }, { dimension: 'السبب', value: 'لم يستخدم الكلمة المطلوبة', detail: 'مشكلة تعلم' }],
      comparison: { title: 'Speaking: الحالية مقابل السابقة', aLabel: 'الحالية', bLabel: 'السابقة', rows: [{ label: 'الانسحاب', a: 0.31, b: 0.24, format: 'pct' }, { label: 'دقة المحاولة الأولى', a: 0.58, b: 0.61, format: 'pct' }] },
      interpretation: ['الانسحاب ارتفع من 24% إلى 31%.', 'أكثر أسباب الفشل «لم يستخدم الكلمة المطلوبة».'],
      hypotheses: ['قد لا يكون واضحًا للمتعلم أن عليه استخدام الكلمة في رده (UX).', 'قد تكون أسئلة المحادثة عند B1+ أصعب من المستوى (محتوى).'],
      investigate: [{ title: 'افتح Timeline من انسحبوا', why: 'هل انسحبوا بعد أول رد خاطئ؟' }],
      interpretedBy: 'ai', dataNote: 'بيانات تجريبية — ليست من قاعدة البيانات.', periodFrom: iso(30), periodTo: iso(0),
    }
    return wait(inv, 900)
  }

  aiConversations() {
    return wait({ items: AI_CONVERSATIONS.filter((c) => !c.archived) })
  }
  aiConversation(id: string) {
    const c = AI_CONVERSATIONS.find((x) => x.id === id) ?? AI_CONVERSATIONS[0]
    return wait({ conversation: c, messages: AI_MESSAGES[c.id] ?? [] })
  }
  async aiSend(text: string, conversationId?: string) {
    const id = conversationId ?? `ai-${Date.now()}`
    if (!conversationId) AI_CONVERSATIONS.unshift({ id, title: text.slice(0, 40), archived: false, createdAt: iso(0), updatedAt: iso(0) })
    const user: AiMessage = { id: `m-${Date.now()}`, role: 'user', content: text, failed: false, createdAt: iso(0), inquiryId: null, sources: [], attachments: [] }
    const reply: AiMessage = {
      id: `m-${Date.now() + 1}`, role: 'assistant', failed: false, createdAt: iso(0), inquiryId: null,
      content: '**بيانات تجريبية.** خلال آخر 7 أيام:\n\n1. **النشاط:** 42 متعلمًا نشطًا مقابل 37 في الأسبوع السابق.\n2. **Listening:** الانسحاب 31% (n=84 تمرينًا) ويستحق الفحص.\n\n| المقياس | الحالية | السابقة |\n|---|---|---|\n| النشطون | 42 | 37 |\n| Sessions | 410 | 395 |\n\nأقترح أن نبدأ بفحص Listening حسب المستوى.',
      sources: [{ tool: 'health', args: '{"days":7}', why: 'صورة عامة', meta: { from: iso(6).slice(0, 10), to: iso(0).slice(0, 10), learners: 120, sample: '120 متعلمًا' }, cached: false, error: null, at: iso(0) }],
      attachments: [],
    }
    ;(AI_MESSAGES[id] ??= []).push(user, reply)
    await wait(null, 900)
    return { conversation: { id, title: AI_CONVERSATIONS.find((c) => c.id === id)!.title }, user, reply }
  }
  async aiRegenerate(conversationId: string) {
    const list = AI_MESSAGES[conversationId] ?? []
    const last = list[list.length - 1]
    return { reply: { ...last, id: `m-${Date.now()}`, content: last?.content ?? '' } }
  }
  async aiPatch(id: string, patch: { title?: string; archived?: boolean }) {
    const c = AI_CONVERSATIONS.find((x) => x.id === id)
    if (c) Object.assign(c, patch)
  }
  async aiDelete(id: string) {
    const i = AI_CONVERSATIONS.findIndex((x) => x.id === id)
    if (i >= 0) AI_CONVERSATIONS.splice(i, 1)
  }
  async aiSaveInvestigation() {
    return { id: HISTORY[0].id }
  }
  day(_id: string, date: string): Promise<DayDetail> {
    return wait({
      date, phoneReported: true,
      summary: { appOpens: 3, appSessions: 2, appMs: 1_260_000, learningMs: 840_000, sessions: 2, started: 2, practice: 0, completed: 2, abandoned: 0, questions: 14, attempts: 17,
        firstAttemptAccuracy: 0.79, passed: 4, failed: 1, wordsAdded: 2, enteredActive: 0, reviews: 0, translations: 5, replays: 2, hints: 0, notificationsOpened: 1 },
      skills: [
        { skill: 'READING' as Skill, sessions: 1, started: 1, practice: 0, completed: 1, abandoned: 0, learningMs: 480_000, questions: 8, attempts: 9, firstAttemptAccuracy: 0.88, passed: 3, failed: 0, levels: ['B1'] },
        { skill: 'SPEAKING' as Skill, sessions: 1, started: 1, practice: 0, completed: 1, abandoned: 0, learningMs: 360_000, questions: 6, attempts: 8, firstAttemptAccuracy: 0.67, passed: 1, failed: 1, levels: ['B1'] },
      ],
      wordsAdded: [{ id: 'w1', text: 'reliable', deleted: false }, { id: 'w2', text: 'vivid', deleted: false }],
      events: [],
    })
  }
  async setFollowUp(id: string, on: string | null) {
    const h = HISTORY.find((x) => x.id === id)
    if (h) h.followUpOn = on
  }
  rerun(id: string) {
    const h = HISTORY.find((x) => x.id === id) ?? HISTORY[0]
    return this.ask(h.section, h.question, null, id)
  }
  definitions(): Promise<Definitions> {
    return wait({ metrics: MOCK_METRICS, events: [{ name: 'skill_attempt_submitted', source: 'server' as const, where: 'analytics_events', meaning: 'كل محاولة إجابة' }],
      brief: [{ requested: 'notification_sent', status: 'partial' as const, where: 'reminders_planned', note: 'المخطط لا المرسل' }], thresholds: { minimumSample: 3 } })
  }
  missions(f: Filters): Promise<MissionsPage> {
    const days = Array.from({ length: 30 }, (_, i) => i)
    const kpi = (key: string, label: string, value: number | null, previous: number | null, format: Kpi['format']): Kpi => ({ key, label, value, previous, format, hint: null })
    return wait({
      period: period(f),
      kpis: [
        kpi('missions_generated', 'مهام أُنشئت', 412, 377, 'int'), kpi('mission_completion_rate', 'إكمال المهمة اليومية', 0.58, 0.51, 'pct'),
        kpi('mission_items_completed', 'متوسط الأنشطة المكتملة', 7.4, 6.8, 'num'), kpi('mission_duration_ms', 'مدة المهمة (وسيط)', 1_140_000, 1_260_000, 'ms'),
        kpi('mission_return_rate', 'العودة لمهمة اليوم التالي', 0.47, 0.44, 'pct'), kpi('core_duties_completion', 'إكمال واجبات المهارات', 0.66, 0.61, 'pct'),
        kpi('supplemental_completion', 'إكمال مراجعة التدعيم', 0.79, 0.74, 'pct'), kpi('supplemental_accuracy', 'دقة مراجعة التدعيم', 0.54, 0.5, 'pct'),
        kpi('supplemental_accuracy_active', 'دقة التدعيم: كلمات Active', 0.61, 0.6, 'pct'), kpi('supplemental_accuracy_learning', 'دقة التدعيم: كلمات قيد التعلم', 0.49, 0.45, 'pct'),
        kpi('difficult_words_improved', 'تحسن الكلمات الصعبة', 0.68, null, 'pct'), kpi('difficult_words_reinforced', 'كلمات صعبة دُعّمت', 133, 98, 'int'),
        kpi('repeats_avoided', 'تجنب التكرار', 1, 1, 'pct'), kpi('film_engagement', 'مشاهدة فيلم الأسبوع', 0.71, 0.64, 'pct'),
        kpi('film_review_completion', 'إكمال أسئلة الفيلم', 0.82, 0.77, 'pct'),
      ],
      byType: [
        { type: 'CORE_SKILL_DUTIES', label: 'واجبات المهارات', generated: 288, started: 231, completed: 160, completionRate: 0.56 },
        { type: 'SUPPLEMENTAL_VOCABULARY_REVIEW', label: 'تدعيم الكلمات الصعبة', generated: 72, started: 49, completed: 41, completionRate: 0.57 },
        { type: 'WEEKLY_FILM', label: 'فيلم الأسبوع', generated: 52, started: 40, completed: 33, completionRate: 0.63 },
      ],
      modes: [{ mode: 'MULTIPLE_CHOICE', count: 27 }, { mode: 'READING', count: 14 }, { mode: 'LISTENING', count: 8 }],
      trend: days.map((i) => ({ date: iso(29 - i), generated: 11 + (i * 7) % 6, started: 8 + (i * 5) % 5, completed: 5 + (i * 3) % 5 })),
      hardest: WORDS.slice(0, 8).map(([text, meaning], i) => ({ text, meaning, times: 14 - i, learners: 9 - i, wrong: 10 - i })),
      films: { made: 52, failed: 1, wordsUsed: 0.83, tokens: 158_000, models: [{ model: 'openai/gpt-oss-120b', count: 49 }, { model: 'gemini-3.1-flash-lite', count: 3 }] },
    })
  }

  private missionSettingsView: MissionSettingsView = { settings: MISSION_SETTINGS, defaults: MISSION_SETTINGS, updatedAt: null, canEdit: true }
  private rewardRows: AchievementRow[] = [
    achievement('WORDS_5', 'WORD_COLLECTION', 'WORDS_ADDED', 5, 'أول 5 كلمات', 'First 5 Words', 10, 1),
    achievement('WORDS_10', 'WORD_COLLECTION', 'WORDS_ADDED', 10, '10 كلمات', '10 Words', 15, 2),
    achievement('ACTIVE_1', 'ACTIVE_VOCABULARY', 'ACTIVE_WORDS', 1, 'أول كلمة نشطة', 'First Active Word', 30, 21),
    achievement('READING_MASTER', 'SKILL_MASTERY', 'READING_PASSED', 20, 'متقن القراءة', 'Reading Master', 100, 41),
    achievement('DAYS_5', 'CONSISTENCY', 'LEARNING_DAYS', 5, '5 أيام تعلّم', '5 Learning Days', 30, 61),
    achievement('FIRST_FILM', 'SPECIAL', 'FILMS_COMPLETED', 1, 'أول فيلم أسبوعي', 'First Weekly Film', 50, 82),
  ]
  private rewardView: RewardSettingsView = {
    settings: REWARD_SETTINGS, defaults: REWARD_SETTINGS, updatedAt: null, canEdit: true,
    metrics: ['WORDS_ADDED', 'ACTIVE_WORDS', 'SKILLS_COMPLETED', 'READING_PASSED', 'LEARNING_DAYS', 'CONSISTENT_WEEKS', 'FILMS_COMPLETED'],
    categories: ['WORD_COLLECTION', 'ACTIVE_VOCABULARY', 'SKILL_MASTERY', 'CONSISTENCY', 'SPECIAL'],
  }
  rewards(f: Filters): Promise<RewardsPage> {
    const kpi = (key: string, label: string, value: number, previous: number, format: Kpi['format']): Kpi => ({ key, label, value, previous, format, hint: null })
    const count = (r: RewardRank, i: number) => ({ key: r.key, name: r.nameAr, color: r.color, active: r.active, learners: 14 - i * 6 })
    return wait({
      period: period(f), learners: 24, started: 20,
      kpis: [kpi('achievements_unlocked', 'إنجازات فُتحت', 61, 44, 'int'), kpi('xp_awarded', 'نقاط مُنحت', 8420, 7010, 'int'),
        kpi('shield_learners', 'متعلمون لديهم درع', 0.58, 0.41, 'pct'), kpi('achievement_learners', 'متعلمون لديهم إنجاز', 0.83, 0.7, 'pct')],
      shields: this.rewardView.settings.shields.map(count), avatars: this.rewardView.settings.avatarStages.map(count),
      xpByReason: [['SKILL_PASSED', 412], ['WORD_ACTIVATED', 18], ['DAILY_MISSION', 77], ['ACHIEVEMENT', 61]]
        .map(([reason, n]) => ({ reason: reason as string, points: (n as number) * 10, count: n as number })),
      achievements: this.rewardRows,
    })
  }
  rewardSettings(): Promise<RewardSettingsView> { return wait(this.rewardView) }
  saveRewardSettings(settings: RewardSettings): Promise<RewardSettingsView> {
    this.rewardView = { ...this.rewardView, settings, updatedAt: new Date().toISOString() }
    return wait(this.rewardView)
  }
  saveAchievement(key: string, a: AchievementInput): Promise<void> {
    const old = this.rewardRows.find((r) => r.key === key)
    const row = { ...a, key, holders: old?.holders ?? 0, unlockedInPeriod: old?.unlockedInPeriod ?? 0 }
    this.rewardRows = old ? this.rewardRows.map((r) => (r.key === key ? row : r)) : [...this.rewardRows, row]
    return wait(undefined)
  }

  missionSettings(): Promise<MissionSettingsView> { return wait(this.missionSettingsView) }
  saveMissionSettings(settings: MissionSettings): Promise<MissionSettingsView> {
    this.missionSettingsView = { ...this.missionSettingsView, settings, updatedAt: new Date().toISOString() }
    return wait(this.missionSettingsView)
  }

  notifications(f: Filters, windowHours = 24): Promise<NotificationsPage> {
    const figures = (sent: number, ctr: number, start: number, done: number): NotificationFigures => {
      const opened = Math.round(sent * ctr), started = Math.round(opened * start), completed = Math.round(started * done)
      return {
        sent, delivered: Math.round(sent * 0.7), opened, failed: Math.round(sent * 0.03), started, intended: Math.round(started * 0.8), completed,
        learners: Math.round(sent / 5), learnersStarted: Math.round(started / 2.5), learnersCompleted: Math.round(completed / 2.5),
        learnersStartedAfter: Math.round(sent / 8), learnersCompletedAfter: Math.round(sent / 11),
        ctr: sent ? opened / sent : null, toPractice: sent ? started / sent : null, toCompletion: sent ? completed / sent : null,
      }
    }
    const kpi = (key: string, label: string, value: number, previous: number, format: Kpi['format']): Kpi => ({ key, label, value, previous, format, hint: null })
    const byType: NotificationsPage['byType'] = [
      { type: 'SKILL_READY', label: 'مهارة جاهزة', figures: figures(210, 0.34, 0.72, 0.8) },
      { type: 'DAILY_MISSION', label: 'المهمة اليومية', figures: figures(260, 0.21, 0.55, 0.74) },
      { type: 'VOCABULARY_REVIEW', label: 'مراجعة المفردات', figures: figures(74, 0.28, 0.6, 0.85) },
      { type: 'WEEKLY_FILM', label: 'فيلم الأسبوع', figures: figures(38, 0.47, 0.8, 0.77) },
      { type: 'PROGRESS', label: 'تقدم', figures: figures(52, 0.19, 0.4, 0.7) },
    ]
    return wait({
      period: period(f), windowHours,
      kpis: [
        kpi('notification_learners_practised', 'متعلمون تدربوا بعد إشعار', 46, 39, 'int'), kpi('notification_learners_completed', 'متعلمون أكملوا بعد إشعار', 36, 31, 'int'),
        kpi('notifications_sent', 'إشعارات أُرسلت', 634, 590, 'int'), kpi('notifications_delivered', 'إشعارات تأكد وصولها', 444, 401, 'int'),
        kpi('notification_ctr', 'نسبة فتح الإشعار (CTR)', 0.27, 0.24, 'pct'), kpi('notification_to_practice', 'إشعار → بدء تمرين', 0.17, 0.14, 'pct'),
        kpi('notification_to_completion', 'إشعار → إكمال تمرين', 0.13, 0.11, 'pct'), kpi('notification_optout_rate', 'إيقاف الإشعارات', 0.04, 0.05, 'pct'),
      ],
      totals: figures(634, 0.27, 0.63, 0.78), byType,
      byCampaign: MOCK_CAMPAIGNS.filter((c) => c.language === 'ar').map((c, i) => ({
        id: c.id, name: c.campaignName, language: c.language, type: c.type, title: c.titleTemplate, isActive: c.isActive, figures: figures(130 - i * 20, 0.3 - i * 0.03, 0.6, 0.8) })),
      byHour: [{ hour: 8, figures: figures(140, 0.31, 0.6, 0.8) }, { hour: 14, figures: figures(94, 0.2, 0.5, 0.7) }, { hour: 20, figures: figures(400, 0.28, 0.66, 0.8) }],
      trend: Array.from({ length: 30 }, (_, i) => ({ date: iso(29 - i).slice(0, 10), sent: 18 + (i * 7) % 8, opened: 5 + (i * 5) % 4, started: 3 + (i * 3) % 3, completed: 2 + i % 3 })),
      optOut: { turnedOff: 4, of: 98, rate: 0.041, offNow: 9, blockedNow: 6, learners: 112, lastType: [{ type: 'DAILY_MISSION', label: 'المهمة اليومية', count: 3 }, { type: 'PROGRESS', label: 'تقدم', count: 1 }] },
      preferredTimes: [{ time: 'MORNING', learners: 24 }, { time: 'AFTERNOON', learners: 15 }, { time: 'EVENING', learners: 73 }],
      users: USERS.slice(0, 4).map((u) => ({ ...u, evidence: 'فتح 3 من الإشعارات دون أن يبدأ نشاطًا بعد أيٍّ منها' })),
      legacy: {
        kpis: [kpi('planned', 'تذكيرات مخططة', 340, 610, 'int'), kpi('opened', 'فتح التذكير', 41, 70, 'int'), kpi('conversion', 'تذكير → تمرين', 0.44, 0.39, 'pct')],
        journey: [{ key: 'planned', label: 'مخطط', count: 340 }, { key: 'opened', label: 'فُتح', count: 41 }, { key: 'started', label: 'بدأ تمرينًا', count: 18 }, { key: 'completed', label: 'أكمل التمرين', count: 13 }],
        notes: ['بيانات تجريبية.'],
      },
    })
  }

  private notificationView: NotificationSettingsView = { settings: NOTIFICATION_SETTINGS, defaults: NOTIFICATION_SETTINGS, updatedAt: null, canEdit: true }
  notificationSettings(): Promise<NotificationSettingsView> { return wait(this.notificationView) }
  saveNotificationSettings(settings: NotificationSettings): Promise<NotificationSettingsView> {
    this.notificationView = { ...this.notificationView, settings, updatedAt: new Date().toISOString() }
    return wait(this.notificationView)
  }
  notificationCampaigns(): Promise<NotificationCampaigns> {
    return wait({
      canEdit: true, maxTitle: 80, maxBody: 180, campaigns: MOCK_CAMPAIGNS,
      situations: [
        { situation: 'SKILL_READY', type: 'SKILL_READY', typeLabel: 'مهارة جاهزة', deepLink: '/session/{skill}', variables: ['skill', 'words', 'count'] },
        { situation: 'MISSION_WAITING', type: 'DAILY_MISSION', typeLabel: 'المهمة اليومية', deepLink: '/mission', variables: [] },
        { situation: 'WEEKLY_FILM', type: 'WEEKLY_FILM', typeLabel: 'فيلم الأسبوع', deepLink: '/weekly-film', variables: [] },
      ],
    })
  }
  editNotificationCampaign(id: string, c: { titleTemplate: string; bodyTemplate: string; isActive: boolean }): Promise<NotificationCampaign> {
    const row = MOCK_CAMPAIGNS.find((x) => x.id === id)!
    Object.assign(row, c, { previewTitle: c.titleTemplate, previewBody: c.bodyTemplate })
    return wait({ ...row })
  }
  addNotificationCampaign(c: CampaignInput): Promise<NotificationCampaign> {
    const row = campaign(`c-${Date.now()}`, c.campaignName, c.situation, 'SKILL_READY', c.language, c.titleTemplate, c.bodyTemplate)
    MOCK_CAMPAIGNS.push(row)
    return wait(row)
  }
  decisions(): Promise<{ items: DecisionRow[]; counts: { proposed: number; active: number; due: number; closed: number } }> {
    return wait({ items: DECISIONS.map((d) => d.row), counts: { proposed: 1, active: 1, due: 1, closed: 1 } })
  }
  decision(id: string): Promise<DecisionDetail> {
    const d = DECISIONS.find((x) => x.row.id === id) ?? DECISIONS[0]
    return wait({
      decision: { ...d.input, id: d.row.id, segmentLabel: d.input.segment ?? null, status: d.row.status, verdict: d.row.verdict, approvedBy: 'Owner', approvedAt: d.row.approvedAt,
        implementedOn: d.row.implementedOn, reviewOn: d.row.reviewOn, reviewState: d.row.reviewState, actualOutcome: null, author: 'Owner', createdAt: d.row.createdAt, updatedAt: d.row.updatedAt, metrics: d.input.metrics ?? [] },
      inquiry: null, changes: [], evaluation: d.row.implementedOn ? MOCK_EVALUATION : null, review: null, reviewedAt: null,
      evaluationNote: d.row.implementedOn ? 'قياس حي.' : 'لم يُنفَّذ القرار بعد.', history: [{ action: 'decision.proposed', detail: d.row.title, at: d.row.createdAt, actor: 'Owner' }],
    })
  }
  async proposeDecision(d: DecisionInput) {
    const id = `d-${Date.now()}`
    DECISIONS.unshift({ input: d, row: { id, title: d.title, area: d.area, status: 'PROPOSED', verdict: null, assignee: d.assignee ?? null, approvedAt: null, implementedOn: null,
      reviewOn: d.reviewOn ?? null, reviewState: 'scheduled', reviewedAt: null, metrics: (d.metrics ?? []).map((m) => m.key), inquiryId: d.inquiryId ?? null, author: 'Owner', createdAt: iso(0), updatedAt: iso(0) } })
    return { id }
  }
  async editDecision(id: string, d: DecisionInput) {
    const x = DECISIONS.find((y) => y.row.id === id)
    if (x) { x.input = d; x.row.title = d.title }
  }
  async transition(id: string, t: { action: string; on?: string | null; verdict?: string | null }) {
    const x = DECISIONS.find((y) => y.row.id === id)
    if (!x) return
    if (t.action === 'approve') x.row.status = 'APPROVED'
    if (t.action === 'reject') x.row.status = 'REJECTED'
    if (t.action === 'implement') { x.row.status = 'IMPLEMENTED'; x.row.implementedOn = t.on ?? iso(0).slice(0, 10) }
    if (t.action === 'close') { x.row.status = 'CLOSED'; x.row.verdict = (t.verdict?.toUpperCase() ?? 'INCONCLUSIVE') as DecisionRow['verdict'] }
  }
  changes(): Promise<{ items: ChangeRow[]; kinds: string[] }> {
    return wait({ items: CHANGES.map((c) => c.row), kinds: ['content', 'translation', 'speaking', 'notifications', 'scheduling', 'ai_feedback', 'performance', 'ux', 'other'] })
  }
  change(id: string): Promise<ChangeDetail> {
    const c = CHANGES.find((x) => x.row.id === id) ?? CHANGES[0]
    return wait({
      change: { ...c.input, id: c.row.id, segmentLabel: c.input.segment ?? null, comparisonLabel: c.input.comparisonSegment ?? null, metrics: c.input.metrics ?? [],
        windowDays: c.input.windowDays ?? 14, sideEffects: null, result: null, recommendation: null, verdict: c.row.verdict, author: 'Owner', createdAt: iso(5), updatedAt: iso(1) },
      decision: null, evaluation: { ...MOCK_EVALUATION, comparisonPopulation: c.input.comparisonSegment ?? null }, frozen: null, history: [],
    })
  }
  async recordChange(c: ChangeInput) {
    const id = `c-${Date.now()}`
    CHANGES.unshift({ input: c, row: { id, title: c.title, kind: c.kind, isExperiment: c.isExperiment, version: c.version ?? null, shippedOn: c.shippedOn,
      segment: c.segment ?? null, comparisonSegment: c.comparisonSegment ?? null, decisionId: c.decisionId ?? null, verdict: null, metrics: (c.metrics ?? []).map((m) => m.key), author: 'Owner', concluded: false } })
    return { id }
  }
  async editChange(id: string, c: ChangeInput) {
    const x = CHANGES.find((y) => y.row.id === id)
    if (x) { x.input = c; x.row.title = c.title }
  }
  async concludeChange(id: string, c: { verdict?: string | null }) {
    const x = CHANGES.find((y) => y.row.id === id)
    if (x && c.verdict) { x.row.verdict = c.verdict.toUpperCase() as ChangeRow['verdict']; x.row.concluded = true }
  }

  system() {
    return wait({
      configuration: { skillIntervalDays: 2, weeklyReviewPeriodDays: 7, weeklyReviewMaturityDays: 7, maxAttemptsPerItem: 3, reportingUtcOffsetHours: 3 },
      thresholds: { overdueDays: 3, abandonAfterHours: 24, inactiveDays: 3, sessionCapMinutes: 60, weakAccuracy: 0.6, minimumSample: 3 },
      tracking: [{ name: 'skill_attempt_submitted', source: 'SERVER', count: 1200 }, { name: 'audio_replayed', source: 'CLIENT', count: 340 }],
      versions: [{ version: '1.2.0', platform: 'ios', users: 140 }, { version: '1.2.0', platform: 'android', users: 210 }],
      admins: [{ name: 'Owner', email: 'owner@wordos.app', role: 'OWNER' }],
    })
  }
  funnel(f: Filters, q: FunnelQuery = {}): Promise<FunnelReport> {
    const build = (rows: [string, string, number][], reasons: StopReason[]): FunnelResult => {
      const stages = rows.map(([key, label, count], i) => {
        const before = i === 0 ? count : rows[i - 1][2]
        const missing = before - count
        const lost = Math.round(missing * 0.8)
        return {
          key, label, hint: '', count, conversion: i === 0 ? null : count / before, dropOff: i === 0 ? null : 1 - count / before, share: count / rows[0][2], missing, lost,
          avgFromStartMs: i * 40 * 3_600_000, medianFromStartMs: i * 30 * 3_600_000, avgFromPreviousMs: i === 0 ? null : 40 * 3_600_000, medianFromPreviousMs: i === 0 ? null : 30 * 3_600_000, timeSample: count,
          reasons: missing === 0 ? [] : reasons.map((r) => ({ ...r, count: r.lost ? lost : missing - lost })),
        }
      })
      const at = stages.reduce((m, s, i) => (s.lost > stages[m].lost ? i : m), 1)
      const worst = { from: stages[at - 1].key, fromLabel: stages[at - 1].label, to: stages[at].key, toLabel: stages[at].label, lost: stages[at].lost, reached: stages[at - 1].count, lossRate: stages[at].lost / stages[at - 1].count }
      return { population: rows[0][2], tooRecent: 0, stages, mostLost: worst, steepest: worst }
    }
    const share = (count: number, of: number) => ({ count, of, rate: count / of })
    return wait({
      period: period(f), windowDays: q.window ?? null, minimumDaysToActive: 8, inactiveDays: 3, skill: null,
      students: build([['registered', 'التسجيل', 320], ['first_word', 'أول كلمة', 249], ['first_practice', 'أول تمرين', 221], ['first_skill_passed', 'أول مهارة مجتازة', 170], ['second_skill_passed', 'ثاني مهارة مجتازة', 98], ['first_active', 'أول كلمة Active', 41]],
        [{ key: 'gone', label: 'توقف', count: 0, lost: true }, { key: 'still_active', label: 'ما زال نشطًا', count: 0, lost: false }]),
      words: build([['added', 'أُضيفت', 3120], ['meaning', 'اختير معناها', 3120], ['first_started', 'بدأ أول تمرين', 2600], ['first_passed', 'اجتازت أول مهارة', 2100], ['second_passed', 'اجتازت ثاني مهارة', 1500], ['all_passed', 'اجتازت المهارات الخمس', 620], ['activated', 'أصبحت Active', 620]],
        [{ key: 'learner_stopped', label: 'المتعلم توقف عن التطبيق', count: 0, lost: true }, { key: 'waiting', label: 'تنتظر الفجوة الزمنية', count: 0, lost: false }]),
      wordLoss: [{ key: 'learner_stopped', label: 'المتعلم توقف عن التطبيق', count: 1400, lost: true }, { key: 'struggling', label: 'المتعلم نشط والكلمة تتعثر', count: 420, lost: true }, { key: 'not_practised', label: 'لم يُفتح تمرينها', count: 260, lost: true }, { key: 'deleted', label: 'حذفها المتعلم', count: 90, lost: true }, { key: 'waiting', label: 'تنتظر الفجوة', count: 330, lost: false }],
      bySkill: SKILLS.map((skill, i) => ({ skill, position: i + 1, arrived: 3000 - i * 500, started: 2700 - i * 480, passed: 2500 - i * 470, students: 220 - i * 30, startRate: 0.9, passRate: 0.92, dropOff: 0.17, lost: 300, medianToStartMs: 50 * 3_600_000, medianToPassMs: 420_000, reasons: [{ key: 'learner_stopped', label: 'المتعلم توقف عن التطبيق', count: 300, lost: true }] })),
      times: [{ key: 'registration_to_word', label: 'من التسجيل إلى أول كلمة', level: 'student' as const, sample: 249, avgMs: 9_000_000, medianMs: 600_000, p90Ms: 90_000_000, hint: '' }, { key: 'word_to_active', label: 'من إضافة الكلمة إلى Active', level: 'word' as const, sample: 620, avgMs: 1_300_000_000, medianMs: 1_000_000_000, p90Ms: 2_000_000_000, hint: '' }],
      breakdowns: [{ key: 'platform', label: 'المنصة', note: 'أول منصة ظهر عليها المتعلم', rows: [{ value: 'android', label: 'android', size: 210, counts: [210, 160, 140, 105, 60, 24], reached: 0.11, mostLost: null }, { value: 'ios', label: 'ios', size: 110, counts: [110, 89, 81, 65, 38, 17], reached: 0.15, mostLost: null }] }],
      cohorts: Array.from({ length: 5 }, (_, i) => ({ cohort: day(i * 7 + 6), until: day(i * 7), size: 60, measured: 60, open: i < 2, firstWord: share(47, 60), firstPractice: share(41, 60), firstSkill: share(32, 60), firstActive: share(i < 2 ? 0 : 9, 60), d1: share(24, 60), d7: share(15, 60), d30: i < 5 ? { count: 0, of: 0, rate: null } : share(9, 60) })),
      retentionWindowDays: 3, platforms: ['android', 'ios'], versions: ['1.4.0', 'dev'], weeks: [day(6), day(13)],
    })
  }
  stoppedStudents() {
    return wait({ total: 4, rows: USERS.slice(0, 4) })
  }
  stoppedWords() {
    return wait({ total: 1, words: [{ id: 'w1', text: 'reliable', meaning: 'موثوق', addedAt: iso(9), currentSkill: 'LISTENING' as Skill, reason: 'struggling', reasonLabel: 'المتعلم نشط والكلمة تتعثر', lost: true, userId: USERS[0].id, userName: USERS[0].name }] })
  }
  validation(days: number) {
    return wait({
      period: period({ days }), sessionTimeoutMinutes: 30, events: 5400,
      checks: [
        { key: 'duplicate_event_ids', label: 'معرّفات أحداث مكررة', status: 'ok' as const, count: 0, meaning: 'يمنعها فهرس فريد على EventId.', examples: [] },
        { key: 'echoed_opens', label: 'فتح مكرر دون مغادرة التطبيق', status: 'warn' as const, count: 120, meaning: 'من إصدارات قديمة. لا يُعد في أي لوحة.', examples: ['app_open #1'] },
      ],
      comparison: [{ key: 'app_opens', label: 'مرات فتح التطبيق', format: 'int' as const, before: 300, after: 180, prevBefore: 170, prevAfter: 165, why: 'كان كل استعادة للتركيز تُعد فتحًا.' }],
      echoesByVersion: [{ version: 'dev', platform: 'android', count: 120, users: 2 }],
      echoesByUser: [{ id: USERS[0].id, name: USERS[0].name, count: 110 }],
    })
  }
  audit() {
    return wait({ items: [{ id: 1, action: 'user.viewed', targetId: USERS[0].id, detail: null, address: '127.0.0.1', createdAt: iso(0), actor: 'Owner' }] })
  }
}

// ── Decisions and changes (ADR-132), invented ───────────────────────────────

const MOCK_METRICS: MeasureDef[] = [
  { key: 'learning_learners', label: 'النشطون تعليميًا', area: 'engagement', format: 'int', goodWhenUp: true, definition: 'متعلم بدأ نشاطًا تعليميًا.', formula: 'تمرين أو مراجعة داخل الفترة.', source: 'skill_sessions, weekly_reviews', sampleUnit: 'متعلم', limitation: null, revised: '2026-11-03' },
  { key: 'speaking.abandonment_rate', label: 'Speaking: الانسحاب', area: 'speaking', format: 'pct', goodWhenUp: false, definition: 'تمارين بدأت ولم تكتمل.', formula: 'منسحب / بدأ.', source: 'skill_sessions', sampleUnit: 'تمرين', limitation: null, revised: '2026-11-03' },
  { key: 'reading.first_attempt_accuracy', label: 'Reading: دقة المحاولة الأولى', area: 'reading', format: 'pct', goodWhenUp: true, definition: 'صحيح من أول محاولة.', formula: 'FirstAttemptCorrect / أسئلة.', source: 'session_items', sampleUnit: 'سؤال', limitation: null, revised: '2026-11-03' },
  { key: 'retention_d7', label: 'Retention D7', area: 'retention', format: 'pct', goodWhenUp: true, definition: 'عودة في اليوم 7 أو بعده.', formula: 'عادوا / مؤهلون.', source: 'users', sampleUnit: 'متعلم', limitation: null, revised: '2026-11-03' },
]

const MOCK_EVALUATION: Evaluation = {
  computedAt: iso(0), population: 'كل المتعلمين', populationSize: 120,
  before: { from: iso(20).slice(0, 10), to: iso(7).slice(0, 10), days: 14 }, after: { from: iso(6).slice(0, 10), to: iso(-7).slice(0, 10), days: 14 },
  afterComplete: false, comparisonPopulation: null,
  targeted: [{ key: 'speaking.abandonment_rate', label: 'Speaking: الانسحاب', format: 'pct', direction: 'down', target: 0.2, before: 0.31, beforeSample: 84, after: 0.24, afterSample: 40,
    change: -0.07, relativeChange: -0.226, outcome: 'improved', targetMet: false, comparisonBefore: null, comparisonAfter: null, comparisonSample: null, netOfComparison: null }],
  guardrails: [{ key: 'sessions', label: 'Sessions', format: 'int', direction: 'up', target: null, before: 410, beforeSample: 410, after: 395, afterSample: 170,
    change: -15, relativeChange: -0.036, outcome: 'flat', targetMet: null, comparisonBefore: null, comparisonAfter: null, comparisonSample: null, netOfComparison: null }],
  overlappingChanges: [], cautions: ['بيانات تجريبية.', 'لا توجد مجموعة مقارنة: التغير ارتباط زمني وليس دليلًا على السبب.'],
  summary: 'من 1 مقاييس مستهدفة: تحسن 1.',
}

const DECISIONS: { row: DecisionRow; input: DecisionInput }[] = [
  {
    input: { title: 'تقصير أول محادثة في Speaking', area: 'speaking', problem: 'الانسحاب من Speaking 31%', action: 'ثلاث أدوار بدل خمسة للمحادثة الأولى',
      hypothesis: 'المحادثة الأولى طويلة للمبتدئين', metrics: [{ key: 'speaking.abandonment_rate', direction: 'down', target: 0.2 }], reviewOn: iso(-7).slice(0, 10) },
    row: { id: 'd-1', title: 'تقصير أول محادثة في Speaking', area: 'speaking', status: 'IMPLEMENTED', verdict: null, assignee: 'فريق التطبيق', approvedAt: iso(9),
      implementedOn: iso(6).slice(0, 10), reviewOn: iso(-7).slice(0, 10), reviewState: 'scheduled', reviewedAt: null, metrics: ['speaking.abandonment_rate'], inquiryId: null, author: 'Owner', createdAt: iso(10), updatedAt: iso(6) },
  },
]

const CHANGES: { row: ChangeRow; input: ChangeInput }[] = [
  {
    input: { title: 'مثال جملة عند الترجمة', kind: 'translation', isExperiment: true, description: 'B1 يرون مثالًا عند فتح الترجمة', shippedOn: iso(5).slice(0, 10),
      segment: 'level:B1', comparisonSegment: 'level:A2', metrics: [{ key: 'reading.first_attempt_accuracy', direction: 'up' }], windowDays: 14 },
    row: { id: 'c-1', title: 'مثال جملة عند الترجمة', kind: 'translation', isExperiment: true, version: '1.4.0', shippedOn: iso(5).slice(0, 10), segment: 'level:B1',
      comparisonSegment: 'level:A2', decisionId: null, verdict: null, metrics: ['reading.first_attempt_accuracy'], author: 'Owner', concluded: false },
  },
]

const AI_CONVERSATIONS: AiConversation[] = [
  { id: 'ai-1', title: 'وضع Listening هذا الشهر', archived: false, createdAt: iso(2), updatedAt: iso(2) },
]
const AI_MESSAGES: Record<string, AiMessage[]> = {}

function mockDifficulty(f: DifficultyFilters): DifficultyReport {
  const types = ['TARGET_WORD', 'COMPREHENSION', 'SPEAKING_CONVERSATION', 'WRITING_TASK', 'SPELLING_TASK']
  const templates = ['reading-v3', 'listening-v2', 'conversation-v2', 'WRITE_SENTENCE', 'TILES/AUDIO']
  const evaluators = ['answer-key-v1', 'answer-key-v1', 'speaking-eval-v2', 'writing-eval-v4', 'answer-key-v1']
  const versions = ['1.4.0']
  const normalMs = { READING: 20000, LISTENING: 25000, SPEAKING: 30000, SPELLING: 15000, WRITING: 60000 }
  const settings = {
    minimumAttempts: 30, minimumActivities: 10, minimumLearners: 5, minimumFirst: 10, minimumTimed: 10,
    maxResponseMs: 600000, firstWeight: 35, retryWeight: 25, abandonWeight: 25, timeWeight: 15,
    highFailure: .4, highRetry: .35, highAbandonment: .25, slowMultiple: 1.5, repeatedErrors: 3, normalMs,
  }
  const rows = SKILLS.map((skill, i) => {
    const first = [90, 80, 55, 50, 85][i]
    const retry = [10, 20, 40, 50, 15][i]
    const abandoned = [5, 10, 30, 25, 10][i]
    const scale = [1, 1.2, 1.6, 1.7, 1.1][i]
    const passed = [70, 60, 35, 30, 65][i]
    const errors = skill === 'WRITING' ? 6 : 0
    return {
      skill, exerciseType: types[i], template: templates[i], evaluationVersion: evaluators[i],
      learners: 58, started: 100, completed: 100 - abandoned, passed, abandoned, retried: retry,
      attempts: 300, firstAttempts: 200, timed: 300, evaluationErrors: errors, errorActivities: errors, repeatedEvaluationErrors: errors > 0,
      firstAttemptAccuracy: first / 100, overallAccuracy: (first - 5) / 100, failureRate: (105 - first) / 100,
      passRate: passed / 100, retryRate: retry / 100, abandonmentRate: abandoned / 100,
      averageResponseMs: normalMs[skill] * scale, normalMs: normalMs[skill],
      averageAttemptsPerCompletion: 3, averageAttemptsPerWord: 1.4, averageRecoveryHours: 55, recoveredWords: 35,
      index: [7.25, 17.5, 42.25, 46.75, 13][i], insufficient: [],
      flags: [...(first <= 55 ? ['failure', 'retry', 'abandonment', 'slow'] : []), ...(errors ? ['evaluation'] : [])],
    }
  }).filter(r => (!f.skill || f.skill === r.skill) && (!f.exerciseType || f.exerciseType === r.exerciseType)
    && (!f.template || f.template === r.template) && (!f.evaluationVersion || f.evaluationVersion === r.evaluationVersion)
    && (!f.version || versions.includes(f.version)))
  return {
    period: period(f), settings, abandonAfterHours: 24, types, templates, versions, evaluators: [...new Set(evaluators)],
    skills: rows.map(r => ({ ...r, exerciseType: null, template: null, evaluationVersion: null })),
    ranking: rows.toSorted((a, b) => b.index - a.index).map(r => r.skill), exercises: rows,
  }
}
