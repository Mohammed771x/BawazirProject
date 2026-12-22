import { Pencil, Plus, RotateCcw, Save, Trash2 } from 'lucide-react'
import { useCallback, useState, type ReactNode } from 'react'
import { api } from '../api'
import type { AchievementInput, AchievementRow, RankCount, RewardCampaign, RewardRank, RewardSettings, RewardSettingsView, RewardsPage as Data } from '../api/types'
import { Card, Drawer, Empty, KpiTile, Loader, Tabs } from '../components/ui'
import { filterKey, useFilters } from '../lib/filters'
import { formatDateTime, formatValue } from '../lib/format'
import { useAsync } from '../lib/useAsync'

const METRIC: Record<string, string> = {
  WORDS_ADDED: 'كلمات مضافة', ACTIVE_WORDS: 'كلمات Active', SKILLS_COMPLETED: 'مهارات مجتازة',
  READING_PASSED: 'كلمات اجتازت القراءة', LISTENING_PASSED: 'كلمات اجتازت الاستماع', SPEAKING_PASSED: 'كلمات اجتازت التحدث',
  SPELLING_PASSED: 'كلمات اجتازت الإملاء', WRITING_PASSED: 'كلمات اجتازت الكتابة', LEARNING_DAYS: 'أيام تعلّم',
  CONSISTENT_WEEKS: 'أسابيع منتظمة', WEEKLY_CYCLES: 'دورات أسبوعية كاملة', DAILY_MISSIONS: 'مهام يومية مكتملة',
  WEEKLY_REVIEWS: 'مراجعات أسبوعية', FILMS_COMPLETED: 'أفلام أسبوعية مع أسئلتها', FIRST_ACTIVE_WITHIN_DAYS: 'أول كلمة Active خلال (يوم) من الانضمام',
}
const CATEGORY: Record<string, string> = {
  WORD_COLLECTION: 'جمع الكلمات', ACTIVE_VOCABULARY: 'المفردات النشطة', SKILL_MASTERY: 'إتقان المهارات', CONSISTENCY: 'الانتظام', SPECIAL: 'إنجازات خاصة',
}
const REASON: Record<string, string> = {
  SKILL_PASSED: 'كلمة اجتازت مهارة', WORD_ACTIVATED: 'كلمة أصبحت Active', DAILY_MISSION: 'إكمال المهمة اليومية', WEEKLY_REVIEW: 'إكمال المراجعة الأسبوعية',
  WEEKLY_FILM: 'فيلم الأسبوع وأسئلته', CONSISTENT_WEEK: 'أسبوع منتظم', ACHIEVEMENT: 'إنجاز', SHIELD: 'درع', AVATAR: 'مرحلة الشخصية',
}
/** What the server calls a field it refused, in the page's words. */
const FIELD: Record<string, string> = {
  xp: 'النقاط', shields: 'الدروع', avatarStages: 'مراحل الشخصية', campaigns: 'الحملات', consistentWeekDays: 'أيام الأسبوع المنتظم',
  upcomingCount: 'عدد الإنجازات القادمة', titleAr: 'الاسم بالعربية', titleEn: 'الاسم بالإنجليزية', descriptionAr: 'الوصف بالعربية', descriptionEn: 'الوصف بالإنجليزية', threshold: 'العدد المطلوب', endsOn: 'تاريخ الانتهاء', startsOn: 'تاريخ البداية',
}
const inWords = (e: Error) => e.message.replace(/[A-Za-z]+/g, (w) => FIELD[w] ?? w)
const KEY = /^[A-Z][A-Z0-9_]{1,39}$/

/**
 * Achievements, XP, shields and the avatar (ADR-151): how far learners have
 * come, and every switch and value behind it.
 *
 * Nothing here reaches a word or a due date. Rewards are read off the
 * pipeline's records and are written nowhere near them.
 */
export function RewardsPage() {
  const [tab, setTab] = useState<'figures' | 'achievements' | 'ranks' | 'settings'>('figures')
  return (
    <>
      <div className="page-head">
        <div>
          <h1>المكافآت والإنجازات</h1>
          <p>ما وصل إليه المتعلمون في «رحلتي»، ومفاتيح كل مكافأة وقيمها. لا شيء هنا يغيّر حالة كلمة أو موعد مهارة.</p>
        </div>
        <Tabs value={tab} onChange={setTab} items={[{ value: 'figures', label: 'الأرقام' }, { value: 'achievements', label: 'الإنجازات' },
          { value: 'ranks', label: 'الدروع والشخصية' }, { value: 'settings', label: 'التشغيل والنقاط' }]} />
      </div>
      {tab === 'figures' && <Figures />}
      {tab === 'achievements' && <Achievements />}
      {(tab === 'ranks' || tab === 'settings') && <Settings part={tab} />}
    </>
  )
}

// ── Figures ──────────────────────────────────────────────────────────────────

function Figures() {
  const { filters } = useFilters()
  const state = useAsync(() => api.rewards(filters), [filterKey(filters)])
  return <Loader state={state}>{(d) => <Body d={d} />}</Loader>
}

function Body({ d }: { d: Data }) {
  if (d.started === 0) {
    return <div className="card"><Empty title="لم يفتح أحد «رحلتي» بعد" text="تُحسب المكافآت حين يفتح المتعلم إصدارًا من التطبيق يعرضها، ومنها ما استحقه من قبل." /></div>
  }
  return (
    <>
      <div className="kpis">{d.kpis.map((k) => <KpiTile key={k.key} kpi={k} />)}</div>
      <div className="grid g-2">
        <Ranks title="توزيع الدروع" rows={d.shields} none={{ label: 'بلا درع', learners: d.started - d.shields.reduce((n, r) => n + r.learners, 0) }} total={d.started} />
        <Ranks title="مراحل الشخصية" rows={d.avatars} total={d.started} />
      </div>
      <Card title="من أين تأتي النقاط" subtitle="في الفترة المختارة" flush>
        {d.xpByReason.every((x) => x.points === 0) ? <Empty title="لا نقاط في هذه الفترة" /> : (
          <div className="table-wrap"><table className="table">
            <thead><tr><th>المصدر</th><th></th><th className="n">مرات</th><th className="n">نقاط</th></tr></thead>
            <tbody>{d.xpByReason.map((x) => (
              <tr key={x.reason}><td>{REASON[x.reason] ?? x.reason}</td>
                <td style={{ width: '45%' }}><Share of={x.points} in={Math.max(...d.xpByReason.map((y) => y.points))} color="var(--brand)" /></td>
                <td className="n">{formatValue(x.count, 'int')}</td><td className="n">{formatValue(x.points, 'int')}</td></tr>
            ))}</tbody>
          </table></div>
        )}
      </Card>
      <p className="muted" style={{ fontSize: 12.5 }}>
        {d.started} من {d.learners} متعلمًا حُسبت مكافآتهم. تُحسب عند فتح «رحلتي» أو الصفحة الرئيسية في إصدار يعرضها.
      </p>
    </>
  )
}

function Share({ of: part, in: whole, color }: { of: number; in: number; color: string }) {
  return (
    <div style={{ height: 8, borderRadius: 8, background: 'var(--border)', overflow: 'hidden' }}>
      <div style={{ height: '100%', width: `${whole ? (part / whole) * 100 : 0}%`, background: color }} /></div>
  )
}

function Ranks({ title, rows, none, total }: { title: string; rows: RankCount[]; none?: { label: string; learners: number }; total: number }) {
  const line = (key: string, name: ReactNode, n: number, color: string) => (
    <tr key={key}><td>{name}</td><td style={{ width: '45%' }}>
      <Share of={n} in={total} color={color} /></td>
      <td className="n">{n}</td><td className="n">{formatValue(total ? n / total : null, 'pct')}</td></tr>
  )
  return (
    <Card title={title} subtitle="أعلى ما وصل إليه كل متعلم الآن" flush>
      <div className="table-wrap"><table className="table">
        <thead><tr><th>الرتبة</th><th></th><th className="n">متعلمون</th><th className="n">النسبة</th></tr></thead>
        <tbody>
          {none && line('none', none.label, none.learners, 'var(--text-3)')}
          {rows.map((r) => line(r.key, <>{r.name}{!r.active && <span className="badge" style={{ marginInlineStart: 6 }}>متوقف</span>}</>, r.learners, r.color))}
        </tbody>
      </table></div>
    </Card>
  )
}

// ── Achievements ─────────────────────────────────────────────────────────────

const NEW: AchievementInput = {
  category: 'SPECIAL', metric: 'ACTIVE_WORDS', threshold: 1, titleAr: '', titleEn: '', descriptionAr: '', descriptionEn: '', xp: 50, active: true, sortOrder: 100,
  startsOn: null, endsOn: null,
}
const contentOf = ({ category, metric, threshold, titleAr, titleEn, descriptionAr, descriptionEn, xp, active, sortOrder, startsOn, endsOn }: AchievementRow): AchievementInput =>
  ({ category, metric, threshold, titleAr, titleEn, descriptionAr, descriptionEn, xp, active, sortOrder, startsOn, endsOn })

function Achievements() {
  const { filters } = useFilters()
  const [version, setVersion] = useState(0)
  const state = useAsync(() => Promise.all([api.rewards(filters), api.rewardSettings()]), [filterKey(filters), version])
  return <Loader state={state}>{([d, view]) => <AchievementTable rows={d.achievements} view={view} onSaved={() => setVersion((v) => v + 1)} />}</Loader>
}

function AchievementTable({ rows, view, onSaved }: { rows: AchievementRow[]; view: RewardSettingsView; onSaved: () => void }) {
  const [editing, setEditing] = useState<{ key: string | null; value: AchievementInput } | null>(null)
  const [busy, setBusy] = useState<string | null>(null)
  const [error, setError] = useState<Error | null>(null)
  const close = useCallback(() => setEditing(null), [])

  const flip = async (a: AchievementRow) => {
    setBusy(a.key); setError(null)
    try { await api.saveAchievement(a.key, { ...contentOf(a), active: !a.active }); onSaved() }
    catch (e) { setError(e as Error) }
    finally { setBusy(null) }
  }
  return (
    <>
      <div className="note" style={{ fontSize: 13 }}>
        الإنجاز المتوقف لا يظهر للمتعلمين ولا يُمنح، ومن حصل عليه يحتفظ به ويعود للظهور عند تشغيله. لا حذف هنا لهذا السبب.
        {!view.canEdit && ' التعديل للمالك فقط.'}
      </div>
      {error && <div className="note" role="alert" style={{ color: 'var(--bad)' }}>لم يُحفظ. {inWords(error)}</div>}
      <Card title={`الإنجازات (${rows.length})`} flush actions={view.canEdit && (
        <button className="btn primary sm" onClick={() => setEditing({ key: null, value: NEW })}><Plus />إنجاز جديد</button>)}>
        <div className="table-wrap"><table className="table">
          <thead><tr><th>مفعّل</th><th>الإنجاز</th><th>الفئة</th><th>الشرط</th><th className="n">النقاط</th><th className="n">حصلوا عليه</th><th className="n">في الفترة</th><th></th></tr></thead>
          <tbody>{rows.map((a) => {
            const off = !a.active || view.settings.disabledCategories.includes(a.category) || !view.settings.achievementsEnabled || !view.settings.enabled
            return (
              <tr key={a.key} style={off ? { opacity: 0.6 } : undefined}>
                <td><input type="checkbox" aria-label={`تفعيل ${a.titleAr}`} checked={a.active} disabled={!view.canEdit || busy !== null} onChange={() => flip(a)} /></td>
                <td><div>{a.titleAr}</div><div className="muted" style={{ fontSize: 12 }}>{a.descriptionAr}</div></td>
                <td>{CATEGORY[a.category] ?? a.category}{a.active && off && <div className="muted" style={{ fontSize: 12 }}>الفئة متوقفة</div>}</td>
                <td>{METRIC[a.metric] ?? a.metric}: <b>{a.threshold}</b>
                  {(a.startsOn || a.endsOn) && <div className="muted" style={{ fontSize: 12 }}>{a.startsOn ?? '…'} ← {a.endsOn ?? '…'}</div>}</td>
                <td className="n">{a.xp}</td><td className="n">{a.holders}</td><td className="n">{a.unlockedInPeriod}</td>
                <td>{view.canEdit && <button className="btn ghost sm" aria-label={`تعديل ${a.titleAr}`} onClick={() => setEditing({ key: a.key, value: contentOf(a) })}><Pencil /></button>}</td>
              </tr>
            )
          })}</tbody>
        </table></div>
      </Card>
      <Drawer open={!!editing} onClose={close} title={editing?.key ? 'تعديل إنجاز' : 'إنجاز جديد'}>
        {editing && <AchievementForm key={editing.key ?? 'new'} current={editing.key} start={editing.value} view={view} taken={rows.map((r) => r.key)}
          onDone={() => { setEditing(null); onSaved() }} />}
      </Drawer>
    </>
  )
}

function AchievementForm({ current, start, view, taken, onDone }: {
  current: string | null; start: AchievementInput; view: RewardSettingsView; taken: string[]; onDone: () => void
}) {
  const [key, setKey] = useState(current ?? '')
  const [a, setA] = useState(start)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<Error | null>(null)
  const set = (patch: Partial<AchievementInput>) => setA({ ...a, ...patch })
  const clash = !current && taken.includes(key)
  const ready = KEY.test(key) && !clash && !Number.isNaN(a.threshold) && !Number.isNaN(a.xp) && !Number.isNaN(a.sortOrder)
    && [a.titleAr, a.titleEn, a.descriptionAr, a.descriptionEn].every((t) => t.trim())
  const save = async () => {
    setBusy(true); setError(null)
    try { await api.saveAchievement(key, a); onDone() }
    catch (e) { setError(e as Error); setBusy(false) }
  }
  const text = (k: 'titleAr' | 'titleEn' | 'descriptionAr' | 'descriptionEn', label: string) => (
    <div className="field"><label htmlFor={k}>{label}</label>
      <input id={k} className={`input ${k.endsWith('En') ? 'ltr' : ''}`} value={a[k]} onChange={(e) => set({ [k]: e.target.value })} /></div>
  )
  const day = (k: 'startsOn' | 'endsOn', label: string) => (
    <div className="field"><label htmlFor={k}>{label}</label>
      <input id={k} type="date" className="input ltr" value={a[k] ?? ''} onChange={(e) => set({ [k]: e.target.value || null })} /></div>
  )
  return (
    <>
      <div className="field"><label htmlFor="key">المعرّف (أحرف إنجليزية كبيرة، ولا يتغير بعد الحفظ)</label>
        <input id="key" className="input ltr" value={key} disabled={!!current} placeholder="ACTIVE_75" onChange={(e) => setKey(e.target.value.toUpperCase().replace(/[^A-Z0-9_]/g, '_'))} />
        {clash && <span style={{ color: 'var(--bad)', fontSize: 12.5 }}>هذا المعرّف مستخدم.</span>}</div>
      {text('titleAr', 'الاسم بالعربية')}{text('titleEn', 'الاسم بالإنجليزية')}
      {text('descriptionAr', 'كيف يُكتسب، بالعربية')}{text('descriptionEn', 'كيف يُكتسب، بالإنجليزية')}
      <div className="field"><label htmlFor="category">الفئة</label>
        <select id="category" className="select" value={a.category} onChange={(e) => set({ category: e.target.value })}>
          {view.categories.map((c) => <option key={c} value={c}>{CATEGORY[c] ?? c}</option>)}</select></div>
      <div className="field"><label htmlFor="metric">يُقاس بـ</label>
        <select id="metric" className="select" value={a.metric} onChange={(e) => set({ metric: e.target.value })}>
          {view.metrics.map((m) => <option key={m} value={m}>{METRIC[m] ?? m}</option>)}</select></div>
      <div className="row" style={{ gap: 12, flexWrap: 'wrap' }}>
        {([['threshold', 'العدد المطلوب'], ['xp', 'النقاط'], ['sortOrder', 'الترتيب']] as const).map(([k, label]) => (
          <div key={k} className="field" style={{ width: 120 }}><label htmlFor={k}>{label}</label>
            <input id={k} type="number" className="input ltr" value={Number.isNaN(a[k]) ? '' : a[k]} onChange={(e) => set({ [k]: e.target.valueAsNumber })} /></div>
        ))}
      </div>
      <div className="row" style={{ gap: 12, flexWrap: 'wrap' }}>{day('startsOn', 'يبدأ (اختياري)')}{day('endsOn', 'آخر يوم (اختياري)')}</div>
      <p className="muted" style={{ fontSize: 12.5 }}>مع تاريخ، يُحسب ما تعلّمه الطالب داخل المدة فقط. دون تاريخ يُحسب كل ما أنجزه منذ انضمامه.</p>
      <label className="row" style={{ gap: 6 }}><input type="checkbox" checked={a.active} onChange={(e) => set({ active: e.target.checked })} />مفعّل</label>
      {error && <div className="note" role="alert" style={{ color: 'var(--bad)' }}>لم يُحفظ. {inWords(error)}</div>}
      <button className="btn primary" disabled={!ready || busy} onClick={save}><Save />{busy ? 'جارٍ الحفظ…' : 'حفظ'}</button>
    </>
  )
}

// ── Settings ─────────────────────────────────────────────────────────────────

function Settings({ part }: { part: 'ranks' | 'settings' }) {
  const state = useAsync(() => api.rewardSettings(), [])
  return <Loader state={state}>{(v) => <Form view={v} part={part} />}</Loader>
}

type FlagKey = { [K in keyof RewardSettings]: RewardSettings[K] extends boolean ? K : never }[keyof RewardSettings]

/** An emptied box is NaN, which JSON would send as "no value". */
const incomplete = (v: unknown): boolean =>
  typeof v === 'number' ? Number.isNaN(v) : typeof v === 'object' && v !== null && Object.values(v).some(incomplete)

function Form({ view, part }: { view: RewardSettingsView; part: 'ranks' | 'settings' }) {
  const [saved, setSaved] = useState(view)
  const [s, setS] = useState<RewardSettings>(view.settings)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<Error | null>(null)
  const [done, setDone] = useState(false)

  const edit = saved.canEdit && !busy
  const dirty = JSON.stringify(s) !== JSON.stringify(saved.settings)
  const set = (patch: Partial<RewardSettings>) => { setDone(false); setS({ ...s, ...patch }) }
  const save = async () => {
    setBusy(true); setError(null)
    try { const v = await api.saveRewardSettings(s); setSaved(v); setS(v.settings); setDone(true) }
    catch (e) { setError(e as Error) }
    finally { setBusy(false) }
  }
  const flag = (k: FlagKey, label: string, hint?: string) => (
    <Row label={label} hint={hint}><input type="checkbox" aria-label={label} disabled={!edit} checked={s[k]} onChange={(e) => set({ [k]: e.target.checked })} /></Row>
  )
  const defaults = part === 'ranks' ? { ...s, shields: saved.defaults.shields, avatarStages: saved.defaults.avatarStages }
    : { ...saved.defaults, shields: s.shields, avatarStages: s.avatarStages }

  return (
    <>
      <div className="note" style={{ fontSize: 13 }}>
        يسري التعديل عند فتح المتعلم للتطبيق. ما مُنح لا يُسحب ولا تتغير قيمته، وما أُوقف يعود لأصحابه عند تشغيله.
        {saved.updatedAt ? ` آخر حفظ ${formatDateTime(saved.updatedAt)}.` : ' لم تُعدَّل بعد: هذه هي القيم الافتراضية.'}
        {!saved.canEdit && ' التعديل للمالك فقط.'}
      </div>
      {part === 'settings' ? (
        <>
          <div className="grid g-2">
            <Card title="ما الذي يعمل">
              <div className="stack">
                {flag('enabled', 'نظام المكافآت كله', 'وهو مطفأ، تختفي «رحلتي» من التطبيق ولا يُمنح شيء')}
                {flag('xpEnabled', 'نقاط الخبرة XP')}
                {flag('achievementsEnabled', 'الإنجازات')}
                {flag('shieldsEnabled', 'الدروع')}
                {flag('avatarEnabled', 'تطور الشخصية')}
                {flag('campaignsEnabled', 'الحملات الخاصة')}
                {flag('milestoneXpEnabled', 'نقاط إضافية مع الإنجاز والدرع والمرحلة')}
              </div>
            </Card>
            <Card title="فئات الإنجازات">
              <div className="stack">
                {saved.categories.map((c) => (
                  <Row key={c} label={CATEGORY[c] ?? c}><input type="checkbox" aria-label={CATEGORY[c] ?? c} disabled={!edit} checked={!s.disabledCategories.includes(c)}
                    onChange={(e) => set({ disabledCategories: saved.categories.filter((x) => (x === c ? !e.target.checked : s.disabledCategories.includes(x))) })} /></Row>
                ))}
              </div>
            </Card>
            <Card title="قيمة كل عمل بالنقاط" subtitle="تُمنح مرة واحدة لكل عمل. التدريب المكرر وفتح التطبيق بلا نقاط.">
              <div className="stack">{s.xp.map((r, i) => {
                const change = (patch: Partial<typeof r>) => set({ xp: s.xp.map((x, j) => (j === i ? { ...x, ...patch } : x)) })
                return (
                  <Row key={r.reason} label={REASON[r.reason] ?? r.reason}>
                    <span className="row" style={{ gap: 10 }}>
                      <NumberBox label={`نقاط: ${REASON[r.reason] ?? r.reason}`} value={r.points} disabled={!edit} onChange={(points) => change({ points })} />
                      <input type="checkbox" aria-label={`تفعيل: ${REASON[r.reason] ?? r.reason}`} disabled={!edit} checked={r.enabled} onChange={(e) => change({ enabled: e.target.checked })} />
                    </span>
                  </Row>
                )
              })}</div>
            </Card>
            <Card title="القواعد">
              <div className="stack">
                <Row label="أيام التعلّم في الأسبوع المنتظم" hint="واحدة للجميع، ولا تتبع هدف الطالب الذي يختاره">
                  <NumberBox label="أيام الأسبوع المنتظم" value={s.consistentWeekDays} disabled={!edit} onChange={(consistentWeekDays) => set({ consistentWeekDays })} /></Row>
                <Row label="كم إنجازًا قادمًا يظهر للطالب"><NumberBox label="عدد القادم" value={s.upcomingCount} disabled={!edit} onChange={(upcomingCount) => set({ upcomingCount })} /></Row>
              </div>
            </Card>
          </div>
          <Campaigns s={s} edit={edit} onChange={(campaigns) => set({ campaigns })} />
        </>
      ) : (
        <>
          <Ladder title="الدروع" subtitle="كل درع يطلب شيئين مختلفين على الأقل، ولا يطلب أقل من الذي قبله" ranks={s.shields} metrics={saved.metrics} edit={edit}
            onChange={(shields) => set({ shields })} />
          <Ladder title="مراحل الشخصية" subtitle="المرحلة الأولى للجميع بلا شروط" ranks={s.avatarStages} metrics={saved.metrics} edit={edit}
            onChange={(avatarStages) => set({ avatarStages })} />
        </>
      )}
      {error && <div className="note" role="alert" style={{ color: 'var(--bad)' }}>لم تُحفظ الإعدادات. {inWords(error)}</div>}
      {saved.canEdit && (
        <div className="row" style={{ gap: 8, justifyContent: 'flex-start' }}>
          <button className="btn primary" disabled={!dirty || busy || incomplete(s)} onClick={save}><Save />{busy ? 'جارٍ الحفظ…' : 'حفظ'}</button>
          <button className="btn ghost" disabled={busy} onClick={() => { setDone(false); setS(defaults) }}><RotateCcw />القيم الافتراضية</button>
          {dirty && <span className="muted" style={{ fontSize: 13 }}>تعديلات لم تُحفظ</span>}
          {done && !dirty && <span role="status" className="badge good">حُفظت</span>}
        </div>
      )}
    </>
  )
}

function Ladder({ title, subtitle, ranks, metrics, edit, onChange }: {
  title: string; subtitle: string; ranks: RewardRank[]; metrics: string[]; edit: boolean; onChange: (r: RewardRank[]) => void
}) {
  const change = (i: number, patch: Partial<RewardRank>) => onChange(ranks.map((r, j) => (j === i ? { ...r, ...patch } : r)))
  // The one that is met by a date and not by a count cannot be a step of a ladder.
  const usable = metrics.filter((m) => m !== 'FIRST_ACTIVE_WITHIN_DAYS')
  const add = () => {
    const last = ranks[ranks.length - 1]
    let n = ranks.length + 1
    while (ranks.some((r) => r.key === `RANK_${n}`)) n++
    onChange([...ranks, { ...last, key: `RANK_${n}`, nameAr: '', nameEn: '', look: Math.min(5, last.look + 1), requirements: last.requirements.map((q) => ({ ...q, target: q.target * 2 })) }])
  }
  return (
    <Card title={title} subtitle={subtitle} actions={edit && <button className="btn sm" onClick={add}><Plus />إضافة رتبة أعلى</button>}>
      <div className="grid g-2">{ranks.map((r, i) => (
        <div key={r.key} className="stack" style={{ border: '1px solid var(--border)', borderInlineStart: `4px solid ${r.color}`, borderRadius: 12, padding: 14, minWidth: 0 }}>
          <div className="row" style={{ gap: 8, flexWrap: 'wrap' }}>
            <input className="input" style={{ width: 150 }} aria-label={`${r.key}: الاسم بالعربية`} placeholder="الاسم بالعربية" disabled={!edit} value={r.nameAr} onChange={(e) => change(i, { nameAr: e.target.value })} />
            <input className="input ltr" style={{ width: 150 }} aria-label={`${r.key}: الاسم بالإنجليزية`} placeholder="English name" disabled={!edit} value={r.nameEn} onChange={(e) => change(i, { nameEn: e.target.value })} />
            <input type="color" aria-label={`${r.key}: اللون`} disabled={!edit} value={r.color} onChange={(e) => change(i, { color: e.target.value.toUpperCase() })} />
            <select className="select" aria-label={`${r.key}: الشكل`} disabled={!edit} value={r.look} onChange={(e) => change(i, { look: Number(e.target.value) })}>
              {[1, 2, 3, 4, 5].map((l) => <option key={l} value={l}>الشكل {l}</option>)}</select>
          </div>
          <Row label="نقاط عند الوصول"><NumberBox label={`${r.key}: النقاط`} value={r.xp} disabled={!edit} onChange={(xp) => change(i, { xp })} /></Row>
          <Row label="مفعّل"><input type="checkbox" aria-label={`${r.key}: مفعّل`} disabled={!edit} checked={r.active} onChange={(e) => change(i, { active: e.target.checked })} /></Row>
          {r.requirements.map((q, k) => {
            const put = (patch: Partial<typeof q>) => change(i, { requirements: r.requirements.map((x, j) => (j === k ? { ...x, ...patch } : x)) })
            return (
              <div key={q.metric} className="row" style={{ gap: 8 }}>
                <select className="select" style={{ flex: 1, minWidth: 0 }} aria-label={`${r.key}: شرط ${k + 1}`} disabled={!edit} value={q.metric} onChange={(e) => put({ metric: e.target.value })}>
                  {usable.filter((m) => m === q.metric || !r.requirements.some((x) => x.metric === m)).map((m) => <option key={m} value={m}>{METRIC[m] ?? m}</option>)}</select>
                <NumberBox label={`${r.key}: ${METRIC[q.metric] ?? q.metric}`} value={q.target} disabled={!edit} onChange={(target) => put({ target })} />
                {edit && <button className="btn ghost sm" aria-label="حذف الشرط" onClick={() => change(i, { requirements: r.requirements.filter((_, j) => j !== k) })}><Trash2 /></button>}
              </div>
            )
          })}
          {edit && r.requirements.length < usable.length && (
            <button className="btn ghost sm" style={{ alignSelf: 'flex-start' }} onClick={() => change(i, {
              requirements: [...r.requirements, { metric: usable.find((m) => !r.requirements.some((x) => x.metric === m))!, target: 1 }] })}><Plus />شرط</button>
          )}
        </div>
      ))}</div>
    </Card>
  )
}

function Campaigns({ s, edit, onChange }: { s: RewardSettings; edit: boolean; onChange: (c: RewardCampaign[]) => void }) {
  const change = (i: number, patch: Partial<RewardCampaign>) => onChange(s.campaigns.map((c, j) => (j === i ? { ...c, ...patch } : c)))
  const add = () => {
    const today = new Date().toLocaleDateString('en-CA')
    let n = s.campaigns.length + 1
    while (s.campaigns.some((c) => c.key === `CAMPAIGN_${n}`)) n++
    onChange([...s.campaigns, { key: `CAMPAIGN_${n}`, nameAr: '', nameEn: '', from: today, to: today, multiplier: 2, active: true, reasons: [] }])
  }
  return (
    <Card title="الحملات الخاصة" subtitle="أيام تتضاعف فيها نقاط ما يُتعلَّم خلالها. تظهر للطالب مع آخر يوم فيها."
      actions={edit && <button className="btn sm" onClick={add}><Plus />حملة جديدة</button>}>
      {s.campaigns.length === 0 ? <Empty title="لا حملات" /> : (
        <div className="stack lg">{s.campaigns.map((c, i) => (
          <div key={c.key} className="stack" style={{ borderBottom: '1px solid var(--border)', paddingBottom: 14 }}>
            <div className="row" style={{ gap: 8, flexWrap: 'wrap' }}>
              <label className="row" style={{ gap: 5 }}><input type="checkbox" disabled={!edit} checked={c.active} onChange={(e) => change(i, { active: e.target.checked })} />مفعّلة</label>
              <input className="input" style={{ width: 170 }} aria-label={`${c.key}: الاسم بالعربية`} placeholder="الاسم بالعربية" disabled={!edit} value={c.nameAr} onChange={(e) => change(i, { nameAr: e.target.value })} />
              <input className="input ltr" style={{ width: 170 }} aria-label={`${c.key}: الاسم بالإنجليزية`} placeholder="English name" disabled={!edit} value={c.nameEn} onChange={(e) => change(i, { nameEn: e.target.value })} />
              <input type="date" className="input ltr" style={{ width: 150 }} aria-label={`${c.key}: من`} disabled={!edit} value={c.from} onChange={(e) => e.target.value && change(i, { from: e.target.value })} />
              <span>إلى</span>
              <input type="date" className="input ltr" style={{ width: 150 }} aria-label={`${c.key}: إلى`} disabled={!edit} value={c.to} onChange={(e) => e.target.value && change(i, { to: e.target.value })} />
              <span>×</span><NumberBox label={`${c.key}: المضاعف`} step={0.5} value={c.multiplier} disabled={!edit} onChange={(multiplier) => change(i, { multiplier })} />
              {edit && <button className="btn ghost sm" aria-label={`حذف ${c.nameAr || c.key}`} onClick={() => onChange(s.campaigns.filter((_, j) => j !== i))}><Trash2 /></button>}
            </div>
            <div className="row" style={{ gap: 12, flexWrap: 'wrap', fontSize: 13 }}>
              <span className="muted">تشمل{c.reasons.length === 0 && ' كل الأعمال'}:</span>
              {s.xp.map((r) => (
                <label key={r.reason} className="row" style={{ gap: 5 }}><input type="checkbox" disabled={!edit} checked={c.reasons.includes(r.reason)}
                  onChange={(e) => change(i, { reasons: e.target.checked ? [...c.reasons, r.reason] : c.reasons.filter((x) => x !== r.reason) })} />{REASON[r.reason] ?? r.reason}</label>
              ))}
            </div>
          </div>
        ))}</div>
      )}
    </Card>
  )
}

function NumberBox({ label, value, disabled, onChange, step = 1 }: { label: string; value: number; disabled: boolean; onChange: (n: number) => void; step?: number }) {
  return <input className="input ltr" style={{ width: 96 }} type="number" step={step} min={0} aria-label={label} disabled={disabled}
    value={Number.isNaN(value) ? '' : value} onChange={(e) => onChange(e.target.valueAsNumber)} />
}

function Row({ label, hint, children }: { label: string; hint?: string; children: ReactNode }) {
  return (
    <div className="row between" style={{ gap: 12, flexWrap: 'wrap' }}>
      <div style={{ minWidth: 0 }}><div style={{ fontSize: 13.5 }}>{label}</div>{hint && <div className="muted" style={{ fontSize: 12 }}>{hint}</div>}</div>
      {children}
    </div>
  )
}
