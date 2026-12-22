import { Plus, RotateCcw, Save } from 'lucide-react'
import { useState } from 'react'
import { api } from '../api'
import type {
  CampaignInput, NotificationCampaign, NotificationCampaigns, NotificationFigures, NotificationSettings, NotificationSettingsView,
  NotificationsPage as Data,
} from '../api/types'
import { ChartFrame, LineChart, seriesColor } from '../components/charts/Charts'
import { SettingRow as Row } from '../components/SettingRow'
import { Card, Empty, KpiTile, Loader, Tabs } from '../components/ui'
import { UserTable } from '../components/UserTable'
import { filterKey, useFilters } from '../lib/filters'
import { formatDate, formatDateTime, formatValue } from '../lib/format'
import { useAsync } from '../lib/useAsync'

const TIME = { MORNING: 'الصباح', AFTERNOON: 'الظهيرة', EVENING: 'المساء' } as const

const SITUATION: Record<string, string> = {
  SKILL_READY: 'كلمات جديدة جاهزة في مهارة', MISSION_WAITING: 'مهمة اليوم لم تبدأ', MISSION_UNFINISHED: 'مهمة بدأت ولم تكتمل',
  REVIEW_CHALLENGE: 'المراجعة الأسبوعية جاهزة', REVIEW_DIFFICULT: 'لا واجبات، وهناك كلمات صعبة', WEEKLY_FILM: 'فيلم الأسبوع',
  ALMOST_ACTIVE: 'كلمات على بُعد مهارة من Active', FIRST_WORD: 'لم يضف أي كلمة بعد',
}

/**
 * Notifications, judged by the learning they lead to (ADR-147). Opening one is
 * a step and never the result, so the first figures are people who practised.
 */
export function NotificationsPage() {
  const [tab, setTab] = useState<'figures' | 'texts' | 'settings'>('figures')
  return (
    <>
      <div className="page-head">
        <div>
          <h1>الإشعارات</h1>
          <p>هل تدفع الإشعارات المتعلمين إلى التعلم فعلًا؟ الفتح خطوة، والنتيجة نشاط بدأ واكتمل.</p>
        </div>
        <Tabs value={tab} onChange={setTab} items={[{ value: 'figures', label: 'الأرقام' }, { value: 'texts', label: 'النصوص' }, { value: 'settings', label: 'القواعد' }]} />
      </div>
      {tab === 'figures' ? <Figures /> : tab === 'texts' ? <Texts /> : <Settings />}
    </>
  )
}

// ── Figures ──────────────────────────────────────────────────────────────────

const WINDOWS = [1, 6, 24, 48, 72, 168]

function Figures() {
  const { filters } = useFilters()
  const [hours, setHours] = useState<number>()
  const state = useAsync(() => api.notifications(filters, hours), [filterKey(filters), hours])
  return <Loader state={state}>{(d) => <Body d={d} onWindow={setHours} />}</Loader>
}

function Body({ d, onWindow }: { d: Data; onWindow: (hours: number) => void }) {
  const t = d.totals
  const labels = d.trend.map((x) => formatDate(x.date))
  const steps = [
    { label: 'أُرسل', count: t.sent }, { label: 'فُتح', count: t.opened },
    { label: 'بدأ نشاطًا', count: t.started }, { label: 'أكمل النشاط', count: t.completed },
  ]
  const series = [
    { name: 'أُرسل', values: d.trend.map((x) => x.sent) }, { name: 'فُتح', values: d.trend.map((x) => x.opened) },
    { name: 'بدأ', values: d.trend.map((x) => x.started) }, { name: 'أكمل', values: d.trend.map((x) => x.completed) },
  ]
  if (t.sent + t.failed === 0) {
    return (
      <>
        <div className="card"><Empty title="لا إشعارات في هذه الفترة" text="تبدأ مع أول متعلم يحدّث التطبيق إلى 1.5.0." /></div>
        <Legacy d={d} />
      </>
    )
  }
  return (
    <>
      <div className="note row between" style={{ fontSize: 13, gap: 12, flexWrap: 'wrap' }}>
        <span>«بدأ» و«أكمل» = فتح الإشعار ثم بدأ تمرينًا أو مراجعة أو فيلمًا خلال نافذة الإسناد. الفتح وحده لا يُحسب تعلمًا.</span>
        <label className="row" style={{ gap: 6 }}>نافذة الإسناد
          <select className="select" value={d.windowHours} onChange={(e) => onWindow(Number(e.target.value))}>
            {[...new Set([...WINDOWS, d.windowHours])].sort((a, b) => a - b).map((h) => <option key={h} value={h}>{h === 1 ? 'ساعة' : h < 48 ? `${h} ${h <= 10 ? 'ساعات' : 'ساعة'}` : h === 48 ? 'يومان' : `${h / 24} أيام`}</option>)}
          </select>
        </label>
      </div>
      <div className="kpis">{d.kpis.slice(0, 4).map((k) => <KpiTile key={k.key} kpi={k} />)}</div>
      <div className="kpis">{d.kpis.slice(4).map((k) => <KpiTile key={k.key} kpi={k} />)}</div>

      <Card title="أي نوع يؤدي إلى تعلم؟" subtitle="النسب من المُرسل؛ «المقصود» نشاط الإشعار نفسه، كتمرين الاستماع بعد إشعار الاستماع" flush>
        <FiguresTable rows={d.byType.map((x) => ({ key: x.type, label: x.label, figures: x.figures }))} first="النوع" />
      </Card>

      <div className="grid g-2">
        <Card title="من الإرسال إلى الإكمال" subtitle="كل مرحلة من التي قبلها">
          <div className="stack">{steps.map((s, i) => (
            <div key={s.label}>
              <div className="row between" style={{ fontSize: 13 }}>
                <span>{s.label}</span>
                <span className="num">{formatValue(s.count, 'int')}{i > 0 && <span className="muted"> · {formatValue(steps[i - 1].count > 0 ? s.count / steps[i - 1].count : null, 'pct')}</span>}</span>
              </div>
              <div className="stage-bar" style={{ height: 10 }}><span style={{ width: `${(s.count / Math.max(1, t.sent)) * 100}%`, background: seriesColor(0), display: 'block', height: '100%', borderRadius: 6 }} /></div>
            </div>
          ))}</div>
        </Card>
        <Card title="المتعلمون" subtitle="أشخاص لا إشعارات">
          <table className="table"><tbody>
            <tr><td>وصلهم إشعار</td><td className="n">{t.learners}</td></tr>
            <tr><td>فتحوا وبدأوا نشاطًا</td><td className="n">{t.learnersStarted}</td></tr>
            <tr><td>فتحوا وأكملوا نشاطًا</td><td className="n">{t.learnersCompleted}</td></tr>
            <tr><td>بدأوا خلال {d.windowHours} ساعة من الإرسال، فتحوه أم لا</td><td className="n">{t.learnersStartedAfter}</td></tr>
            <tr><td>أكملوا خلال {d.windowHours} ساعة من الإرسال، فتحوه أم لا</td><td className="n">{t.learnersCompletedAfter}</td></tr>
          </tbody></table>
          <p className="muted" style={{ fontSize: 12, marginTop: 8 }}>السطران الأخيران يشملان من كان سيتدرب على أي حال؛ لا يُنسبان إلى الإشعار.</p>
        </Card>
      </div>

      <Card title="يوميًا">
        <ChartFrame labels={labels} unit="int" series={series}>
          <LineChart labels={labels} unit="int" series={series.map((s, i) => ({ ...s, color: seriesColor(i) }))} />
        </ChartFrame>
      </Card>

      <Card title="أي صياغة أنجح؟" subtitle="صياغتان مفعّلتان للموقف نفسه تُقسم بينهما الإشعارات" flush>
        <FiguresTable first="الصياغة" rows={d.byCampaign.map((c) => ({
          key: c.id, figures: c.figures,
          label: <span dir={c.language === 'ar' ? 'rtl' : 'ltr'}>{c.title} <span className="muted" style={{ fontSize: 12 }}>{c.language === 'ar' ? 'عربي' : 'EN'}{c.isActive ? '' : ' · متوقفة'}</span></span>,
        }))} />
      </Card>

      <div className="grid g-2">
        <Card title="ساعة الإرسال" subtitle="بتوقيت التقارير" flush>
          <FiguresTable first="الساعة" compact rows={d.byHour.map((h) => ({ key: String(h.hour), label: `${String(h.hour).padStart(2, '0')}:00`, figures: h.figures }))} />
        </Card>
        <Card title="من أوقفها، وماذا اختار الباقون">
          <table className="table"><tbody>
            <tr><td>أوقفوها في الفترة</td><td className="n">{d.optOut.turnedOff} من {d.optOut.of}</td></tr>
            <tr><td>موقوفة الآن من التطبيق</td><td className="n">{d.optOut.offNow} من {d.optOut.learners}</td></tr>
            <tr><td>مفعّلة في التطبيق وممنوعة من إعدادات الهاتف</td><td className="n">{d.optOut.blockedNow}</td></tr>
            {d.optOut.lastType.map((x) => <tr key={x.type}><td>آخر إشعار قبل الإيقاف: {x.label}</td><td className="n">{x.count}</td></tr>)}
            {d.preferredTimes.map((x) => <tr key={x.time}><td>يفضّلون {TIME[x.time]}</td><td className="n">{x.learners}</td></tr>)}
          </tbody></table>
        </Card>
      </div>

      <Card flush title="يفتحون الإشعار ولا يتعلمون" subtitle={`${d.users.length} مستخدمًا — اضغط لفتح User 360`}>
        <UserTable rows={d.users} evidenceLabel="الدليل" compact empty="لا أحد في هذه الفترة" />
      </Card>
      <Legacy d={d} />
    </>
  )
}

function FiguresTable({ rows, first, compact }: { rows: { key: string; label: React.ReactNode; figures: NotificationFigures }[]; first: string; compact?: boolean }) {
  if (rows.length === 0) return <Empty title="لا بيانات" />
  return (
    <div className="table-wrap"><table className="table">
      <thead><tr>
        <th>{first}</th><th className="n">أُرسل</th>{!compact && <th className="n">تأكد وصوله</th>}<th className="n">فُتح</th>{!compact && <th className="n">CTR</th>}
        <th className="n">بدأ</th>{!compact && <th className="n">منه المقصود</th>}<th className="n">أكمل</th>{!compact && <th className="n">→ بدء</th>}<th className="n">→ إكمال</th>
      </tr></thead>
      <tbody>{rows.map(({ key, label, figures: f }) => (
        <tr key={key}>
          <td>{label}</td><td className="n">{f.sent}</td>{!compact && <td className="n">{f.delivered}</td>}<td className="n">{f.opened}</td>{!compact && <td className="n">{formatValue(f.ctr, 'pct')}</td>}
          <td className="n">{f.started}</td>{!compact && <td className="n">{f.intended}</td>}<td className="n">{f.completed}</td>
          {!compact && <td className="n"><strong>{formatValue(f.toPractice, 'pct')}</strong></td>}<td className="n"><strong>{formatValue(f.toCompletion, 'pct')}</strong></td>
        </tr>
      ))}</tbody>
    </table></div>
  )
}

/** Older builds keep their own reminders until they are updated, and cannot say which one was tapped. */
function Legacy({ d }: { d: Data }) {
  if (!d.legacy) return null
  return (
    <details className="card">
      <summary style={{ cursor: 'pointer' }}>التذكيرات القديمة — إصدارات التطبيق قبل 1.5.0</summary>
      <ul className="muted" style={{ fontSize: 13, paddingInlineStart: 18 }}>{d.legacy.notes.map((n, i) => <li key={i}>{n}</li>)}</ul>
      <table className="table"><tbody>
        {d.legacy.journey.map((s) => <tr key={s.key}><td>{s.label}</td><td className="n">{s.count}</td></tr>)}
      </tbody></table>
    </details>
  )
}

// ── The sentences ────────────────────────────────────────────────────────────

function Texts() {
  const state = useAsync(() => api.notificationCampaigns(), [])
  return <Loader state={state}>{(v) => <TextList view={v} />}</Loader>
}

function TextList({ view }: { view: NotificationCampaigns }) {
  const [rows, setRows] = useState(view.campaigns)
  const [adding, setAdding] = useState<string | null>(null)
  return (
    <>
      <div className="note" style={{ fontSize: 13 }}>
        يُطبَّق التعديل حين يفتح كل متعلم تطبيقه، دون إصدار جديد؛ وما أُرسل يبقى بنصه. إيقاف كل صياغات موقف يوقف إشعاراته.
        {!view.canEdit && ' التعديل للمالك فقط.'}
      </div>
      {view.situations.map((s) => (
        <Card key={s.situation} title={SITUATION[s.situation] ?? s.situation}
          subtitle={<>{s.typeLabel} · يفتح <span className="ltr">{s.deepLink}</span>{s.variables.length > 0 && <> · المتغيرات <span className="ltr">{s.variables.map((v) => `{${v}}`).join(' ')}</span></>}</>}
          actions={view.canEdit && <button className="btn ghost" onClick={() => setAdding(adding === s.situation ? null : s.situation)}><Plus />صياغة أخرى</button>}>
          <div className="grid g-2">
            {rows.filter((c) => c.situation === s.situation).map((c) => (
              <TextForm key={c.id} campaign={c} view={view} onSaved={(n) => setRows(rows.map((x) => (x.id === n.id ? n : x)))} />
            ))}
            {adding === s.situation && <NewText situation={s.situation} view={view} onAdded={(n) => { setRows([...rows, n]); setAdding(null) }} />}
          </div>
        </Card>
      ))}
    </>
  )
}

function Fields({ language, title, body, view, disabled, onChange }: {
  language: 'ar' | 'en'; title: string; body: string; view: NotificationCampaigns; disabled: boolean; onChange: (p: { title?: string; body?: string }) => void
}) {
  const dir = language === 'ar' ? 'rtl' : 'ltr'
  return (
    <>
      <input className="input" dir={dir} aria-label="العنوان" maxLength={view.maxTitle} disabled={disabled} value={title} onChange={(e) => onChange({ title: e.target.value })} />
      <textarea className="input" dir={dir} aria-label="النص" rows={2} style={{ height: 'auto', minHeight: 64 }} maxLength={view.maxBody} disabled={disabled} value={body} onChange={(e) => onChange({ body: e.target.value })} />
    </>
  )
}

function TextForm({ campaign: c, view, onSaved }: { campaign: NotificationCampaign; view: NotificationCampaigns; onSaved: (c: NotificationCampaign) => void }) {
  const [title, setTitle] = useState(c.titleTemplate)
  const [body, setBody] = useState(c.bodyTemplate)
  const [active, setActive] = useState(c.isActive)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<Error | null>(null)
  const dirty = title !== c.titleTemplate || body !== c.bodyTemplate || active !== c.isActive
  const save = async () => {
    setBusy(true); setError(null)
    try { onSaved(await api.editNotificationCampaign(c.id, { titleTemplate: title, bodyTemplate: body, isActive: active })) }
    catch (e) { setError(e as Error) }
    finally { setBusy(false) }
  }
  return (
    <div className="stack" style={{ opacity: active ? 1 : 0.65 }}>
      <div className="row between" style={{ fontSize: 13 }}>
        <span><strong>{c.language === 'ar' ? 'عربي' : 'English'}</strong> <span className="muted ltr">{c.campaignName}</span></span>
        <label className="row" style={{ gap: 5 }}><input type="checkbox" disabled={!view.canEdit || busy} checked={active} onChange={(e) => setActive(e.target.checked)} />مفعّلة</label>
      </div>
      <Fields language={c.language} title={title} body={body} view={view} disabled={!view.canEdit || busy}
        onChange={(p) => { if (p.title !== undefined) setTitle(p.title); if (p.body !== undefined) setBody(p.body) }} />
      <div className="note" dir={c.language === 'ar' ? 'rtl' : 'ltr'} style={{ fontSize: 13 }} aria-label="معاينة">
        <strong>{c.previewTitle}</strong><div>{c.previewBody}</div>
      </div>
      {error && <div role="alert" style={{ color: 'var(--bad)', fontSize: 13 }}>لم يُحفظ. {error.message}</div>}
      {dirty && <div><button className="btn primary" disabled={busy} onClick={save}><Save />{busy ? 'جارٍ الحفظ…' : 'حفظ'}</button></div>}
    </div>
  )
}

function NewText({ situation, view, onAdded }: { situation: string; view: NotificationCampaigns; onAdded: (c: NotificationCampaign) => void }) {
  const [c, setC] = useState<CampaignInput>({ campaignName: '', situation, language: 'ar', titleTemplate: '', bodyTemplate: '' })
  const [error, setError] = useState<Error | null>(null)
  const add = async () => {
    setError(null)
    try { onAdded(await api.addNotificationCampaign(c)) } catch (e) { setError(e as Error) }
  }
  return (
    <div className="stack">
      <div className="row" style={{ gap: 8 }}>
        <input className="input ltr" placeholder="short_name" aria-label="الاسم" maxLength={64} value={c.campaignName} onChange={(e) => setC({ ...c, campaignName: e.target.value })} />
        <select className="select" aria-label="اللغة" value={c.language} onChange={(e) => setC({ ...c, language: e.target.value as 'ar' | 'en' })}><option value="ar">عربي</option><option value="en">English</option></select>
      </div>
      <Fields language={c.language} title={c.titleTemplate} body={c.bodyTemplate} view={view} disabled={false}
        onChange={(p) => setC({ ...c, titleTemplate: p.title ?? c.titleTemplate, bodyTemplate: p.body ?? c.bodyTemplate })} />
      {error && <div role="alert" style={{ color: 'var(--bad)', fontSize: 13 }}>لم تُضف. {error.message}</div>}
      <div><button className="btn primary" disabled={!c.campaignName.trim() || !c.titleTemplate.trim() || !c.bodyTemplate.trim()} onClick={add}><Plus />إضافة</button></div>
    </div>
  )
}

// ── The rules ────────────────────────────────────────────────────────────────

function Settings() {
  const state = useAsync(() => api.notificationSettings(), [])
  return <Loader state={state}>{(v) => <Form view={v} />}</Loader>
}

type NumberKey = { [K in keyof NotificationSettings]: NotificationSettings[K] extends number ? K : never }[keyof NotificationSettings]

function Form({ view }: { view: NotificationSettingsView }) {
  const [saved, setSaved] = useState(view)
  const [s, setS] = useState(view.settings)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<Error | null>(null)
  const [done, setDone] = useState(false)
  const edit = saved.canEdit && !busy
  const dirty = JSON.stringify(s) !== JSON.stringify(saved.settings)
  const incomplete = Object.values(s).some((v) => typeof v === 'number' && Number.isNaN(v))
  const set = (patch: Partial<NotificationSettings>) => { setDone(false); setS({ ...s, ...patch }) }
  const save = async () => {
    setBusy(true); setError(null)
    try { const v = await api.saveNotificationSettings(s); setSaved(v); setS(v.settings); setDone(true) }
    catch (e) { setError(e as Error) }
    finally { setBusy(false) }
  }
  const num = (k: NumberKey, label: string, hint?: string) => (
    <Row label={label} hint={hint}><input className="input ltr" style={{ width: 96 }} type="number" aria-label={label} disabled={!edit}
      value={Number.isNaN(s[k]) ? '' : s[k]} onChange={(e) => set({ [k]: e.target.valueAsNumber })} /></Row>
  )
  return (
    <>
      <div className="note" style={{ fontSize: 13 }}>
        تُطبَّق حين يفتح كل متعلم تطبيقه. الأوقات بساعة هاتفه، واختياره للوقت وساعات الهدوء يبقى له.
        {saved.updatedAt ? ` آخر حفظ ${formatDateTime(saved.updatedAt)}.` : ' لم تُعدَّل بعد: هذه هي القيم الافتراضية.'}
        {!saved.canEdit && ' التعديل للمالك فقط.'}
      </div>
      <div className="grid g-2">
        <Card title="الأوقات">
          <div className="stack">
            <Row label="الإشعارات مفعّلة" hint="إيقافها يوقفها عن الجميع"><input type="checkbox" aria-label="الإشعارات مفعّلة" disabled={!edit} checked={s.enabled} onChange={(e) => set({ enabled: e.target.checked })} /></Row>
            {num('morningHour', 'ساعة الصباح', '0–23')}
            {num('afternoonHour', 'ساعة الظهيرة')}
            {num('eveningHour', 'ساعة المساء')}
            <Row label="لمن لم يختر وقتًا"><select className="select" aria-label="لمن لم يختر وقتًا" disabled={!edit} value={s.defaultPreferredTime} onChange={(e) => set({ defaultPreferredTime: e.target.value as NotificationSettings['defaultPreferredTime'] })}>
              {Object.entries(TIME).map(([v, l]) => <option key={v} value={v}>{l}</option>)}</select></Row>
          </div>
        </Card>
        <Card title="كم مرة">
          <div className="stack">
            {num('maxPerDay', 'أقصى عدد في اليوم', 'الأول في الوقت المفضل، والباقي في الأوقات التالية لموضوع آخر')}
            {num('maxPerWeek', 'أقصى عدد في سبعة أيام')}
            {num('reviewEveryDays', 'أيام بين إشعارَي مراجعة')}
            {num('progressEveryDays', 'أيام بين إشعارَي تقدم')}
          </div>
        </Card>
        <Card title="ساعات الهدوء الافتراضية" subtitle="لمتعلم جديد؛ يغيّرها من إعداداته">
          <div className="stack">{num('quietFromHour', 'من')}{num('quietUntilHour', 'إلى')}</div>
        </Card>
        <Card title="المدى والقياس">
          <div className="stack">
            {num('horizonDays', 'أيام تُجهَّز مسبقًا', 'من ينقطع عن التطبيق تتوقف إشعاراته بعدها')}
            {num('attributionHours', 'نافذة الإسناد (ساعة)', 'نشاط يبدأ خلالها بعد الفتح يُنسب إلى الإشعار')}
          </div>
        </Card>
      </div>
      {error && <div className="note" role="alert" style={{ color: 'var(--bad)' }}>لم تُحفظ القواعد. {error.message}</div>}
      {saved.canEdit && (
        <div className="row" style={{ gap: 8, justifyContent: 'flex-start' }}>
          <button className="btn primary" disabled={!dirty || busy || incomplete} onClick={save}><Save />{busy ? 'جارٍ الحفظ…' : 'حفظ'}</button>
          <button className="btn ghost" disabled={busy} onClick={() => { setDone(false); setS(saved.defaults) }}><RotateCcw />القيم الافتراضية</button>
          {dirty && <span className="muted" style={{ fontSize: 13 }}>تعديلات لم تُحفظ</span>}
          {done && !dirty && <span role="status" className="badge good">حُفظت</span>}
        </div>
      )}
    </>
  )
}
