import { RotateCcw, Save } from 'lucide-react'
import { useState, type ReactNode } from 'react'
import { api } from '../api'
import type { MissionSettings, MissionSettingsView, MissionsPage as Data, ReinforcementMode } from '../api/types'
import { BarChart, ChartFrame, LineChart, seriesColor } from '../components/charts/Charts'
import { Card, Empty, KpiTile, Loader, Tabs } from '../components/ui'
import { filterKey, useFilters } from '../lib/filters'
import { formatDate, formatDateTime, formatValue } from '../lib/format'
import { useAsync } from '../lib/useAsync'

const MODE: Record<ReinforcementMode, string> = {
  MULTIPLE_CHOICE: 'اختبر ذاكرتك', READING: 'اقرأ كلماتك', LISTENING: 'استمع إلى كلماتك',
}

/**
 * The Daily Mission (ADR-145): whether days are finished, what learners choose
 * when nothing is due, the weekly film — and the rules behind all of it.
 *
 * Apart from the skills pages on purpose. Nothing counted here is an official
 * pass, and no figure about the five skills includes it.
 */
export function MissionsPage() {
  const [tab, setTab] = useState<'figures' | 'settings'>('figures')
  return (
    <>
      <div className="page-head">
        <div>
          <h1>المهمة اليومية</h1>
          <p>هل يُكمل المتعلمون يومهم، وماذا يختارون حين لا يكون عليهم واجب. لا شيء هنا اجتياز رسمي لمهارة.</p>
        </div>
        <Tabs value={tab} onChange={setTab} items={[{ value: 'figures', label: 'الأرقام' }, { value: 'settings', label: 'الإعدادات' }]} />
      </div>
      {tab === 'figures' ? <Figures /> : <Settings />}
    </>
  )
}

function Figures() {
  const { filters } = useFilters()
  const state = useAsync(() => api.missions(filters), [filterKey(filters)])
  return <Loader state={state}>{(d) => <Body d={d} />}</Loader>
}

const MAIN = ['mission_completion_rate', 'mission_items_completed', 'mission_duration_ms', 'mission_return_rate']
const MODES_IN_CHART = ['reinforcement_multiple_choice', 'reinforcement_reading', 'reinforcement_listening']

function Body({ d }: { d: Data }) {
  if (d.kpis.find((k) => k.key === 'missions_generated')?.value === 0) {
    return <div className="card"><Empty title="لا مهام في هذه الفترة" text="تُنشأ المهمة حين يفتح المتعلم إصدارًا من التطبيق يعرضها." /></div>
  }
  const main = MAIN.map((k) => d.kpis.find((x) => x.key === k)).filter((k) => k !== undefined)
  const rest = d.kpis.filter((k) => !MAIN.includes(k.key) && !MODES_IN_CHART.includes(k.key))
  const labels = d.trend.map((t) => formatDate(t.date))
  return (
    <>
      <div className="kpis">{main.map((k) => <KpiTile key={k.key} kpi={k} />)}</div>
      <div className="grid g-main">
        <Card title="المهام يوميًا">
          <ChartFrame labels={labels} unit="int" series={[
            { name: 'أُنشئت', values: d.trend.map((t) => t.generated) }, { name: 'بدأت', values: d.trend.map((t) => t.started) },
            { name: 'اكتملت', values: d.trend.map((t) => t.completed) }]}>
            <LineChart labels={labels} unit="int" series={[
              { name: 'أُنشئت', values: d.trend.map((t) => t.generated), color: seriesColor(0) },
              { name: 'بدأت', values: d.trend.map((t) => t.started), color: seriesColor(1) },
              { name: 'اكتملت', values: d.trend.map((t) => t.completed), color: seriesColor(2) }]} />
          </ChartFrame>
        </Card>
        <Card title="كيف يختارون المراجعة" subtitle="حين لا توجد واجبات مستحقة">
          {d.modes.every((m) => m.count === 0) ? <Empty title="لم يختر أحد بعد" /> : (
            <BarChart labels={d.modes.map((m) => MODE[m.mode])} unit="int" series={[{ name: 'مهام', values: d.modes.map((m) => m.count) }]} />
          )}
        </Card>
      </div>
      <Card title="حسب نوع اليوم" flush>
        <div className="table-wrap"><table className="table">
          <thead><tr><th>النوع</th><th className="n">أُنشئت</th><th className="n">بدأت</th><th className="n">اكتملت</th><th className="n">نسبة الإكمال</th></tr></thead>
          <tbody>{d.byType.map((t) => (
            <tr key={t.type}><td>{t.label}</td><td className="n">{t.generated}</td><td className="n">{t.started}</td><td className="n">{t.completed}</td>
              <td className="n">{formatValue(t.completionRate, 'pct')}</td></tr>
          ))}</tbody>
        </table></div>
      </Card>
      <div className="kpis">{rest.map((k) => <KpiTile key={k.key} kpi={k} />)}</div>
      <div className="grid g-2">
        <Card title="أصعب الكلمات في التدعيم" subtitle="الأكثر خطأً من أول محاولة" flush>
          {d.hardest.length === 0 ? <Empty title="لم تُعرض كلمات بعد" /> : (
            <div className="table-wrap"><table className="table">
              <thead><tr><th>الكلمة</th><th>المعنى</th><th className="n">خطأ أول مرة</th><th className="n">مرات</th><th className="n">متعلمون</th></tr></thead>
              <tbody>{d.hardest.map((w) => (
                <tr key={w.text + w.meaning}><td className="ltr" style={{ textAlign: 'start' }}>{w.text}</td><td>{w.meaning}</td>
                  <td className="n">{w.wrong}</td><td className="n">{w.times}</td><td className="n">{w.learners}</td></tr>
              ))}</tbody>
            </table></div>
          )}
        </Card>
        <Card title="إنتاج الأفلام" subtitle="طلب نصي واحد لكل فيلم؛ الرسم في التطبيق والأصوات بلا تكلفة">
          <table className="table"><tbody>
            <tr><td>أفلام جاهزة</td><td className="n">{d.films.made}</td></tr>
            <tr><td>تعذر إنتاجها</td><td className="n">{d.films.failed}</td></tr>
            <tr><td>كلمات الأسبوع التي ظهرت في الفيلم</td><td className="n">{formatValue(d.films.wordsUsed, 'pct')}</td></tr>
            <tr><td>tokens</td><td className="n">{formatValue(d.films.tokens, 'int')}</td></tr>
            {d.films.models.map((m) => <tr key={m.model}><td className="ltr" style={{ textAlign: 'right' }}>{m.model}</td><td className="n">{m.count}</td></tr>)}
          </tbody></table>
        </Card>
      </div>
    </>
  )
}

// ── Settings ─────────────────────────────────────────────────────────────────

const DAYS: [string, string][] = [['SATURDAY', 'السبت'], ['SUNDAY', 'الأحد'], ['MONDAY', 'الإثنين'], ['TUESDAY', 'الثلاثاء'],
  ['WEDNESDAY', 'الأربعاء'], ['THURSDAY', 'الخميس'], ['FRIDAY', 'الجمعة']]

const WEIGHT: [string, string][] = [['incorrectAttempts', 'مجموع الأخطاء'], ['firstAttemptAccuracy', 'دقة المحاولة الأولى'], ['overallAccuracy', 'الدقة الإجمالية'],
  ['recentMistakes', 'الأخطاء الحديثة'], ['retries', 'إعادات المحاولة'], ['previousReview', 'آخر مراجعة تدعيم'], ['timeSinceRecall', 'الوقت منذ آخر تذكر']]

function Settings() {
  const state = useAsync(() => api.missionSettings(), [])
  return <Loader state={state}>{(v) => <Form view={v} />}</Loader>
}

function Form({ view }: { view: MissionSettingsView }) {
  const [saved, setSaved] = useState(view)
  const [s, setS] = useState<MissionSettings>(view.settings)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<Error | null>(null)
  const [done, setDone] = useState(false)

  const edit = saved.canEdit && !busy
  const dirty = JSON.stringify(s) !== JSON.stringify(saved.settings)
  // An emptied box is NaN, which JSON would send as "no value".
  const incomplete = [...Object.values(s), ...Object.values(s.weights)].some((v) => typeof v === 'number' && Number.isNaN(v))
  const set = (patch: Partial<MissionSettings>) => { setDone(false); setS({ ...s, ...patch }) }
  const save = async () => {
    setBusy(true); setError(null)
    try { const v = await api.saveMissionSettings(s); setSaved(v); setS(v.settings); setDone(true) }
    catch (e) { setError(e as Error) }
    finally { setBusy(false) }
  }

  const num = (k: NumberKey, label: string, hint?: string, step = 1) => (
    <Row label={label} hint={hint}>
      <input className="input ltr" style={{ width: 96 }} type="number" step={step} aria-label={label} disabled={!edit}
        value={Number.isNaN(s[k]) ? '' : s[k]} onChange={(e) => set({ [k]: e.target.valueAsNumber })} />
    </Row>
  )
  const flag = (k: FlagKey, label: string, hint?: string) => (
    <Row label={label} hint={hint}><input type="checkbox" aria-label={label} disabled={!edit} checked={s[k]} onChange={(e) => set({ [k]: e.target.checked })} /></Row>
  )
  const day = (k: 'restDay' | 'weekStartsOn', label: string, hint?: string) => (
    <Row label={label} hint={hint}><select className="select" aria-label={label} disabled={!edit} value={s[k]} onChange={(e) => set({ [k]: e.target.value })}>
      {DAYS.map(([v, l]) => <option key={v} value={v}>{l}</option>)}</select></Row>
  )

  return (
    <>
      <div className="note" style={{ fontSize: 13 }}>
        تُطبَّق على المهام التي تُنشأ بعد الحفظ؛ مهمة اليوم تبقى بكلماتها. لا شيء هنا يغيّر مواعيد المهارات أو حالة أي كلمة.
        {saved.updatedAt ? ` آخر حفظ ${formatDateTime(saved.updatedAt)}.` : ' لم تُعدَّل بعد: هذه هي القيم الافتراضية.'}
        {!saved.canEdit && ' التعديل للمالك فقط.'}
      </div>
      <div className="grid g-2">
        <Card title="التشغيل والأسبوع">
          <div className="stack">
            {flag('enabled', 'المهمة اليومية مفعّلة')}
            {flag('restDayEnabled', 'يوم راحة أسبوعي', 'فيه فيلم الأسبوع بدل واجبات المهارات')}
            {day('restDay', 'يوم الراحة والفيلم')}
            {day('weekStartsOn', 'بداية أسبوع التعلم', 'يستمر سبعة أيام؛ كلماته هي كلمات الفيلم')}
            {flag('capDutiesAtDailyTarget', 'جلسة واحدة لكل مهارة في اليوم', 'الباقي يظهر «بانتظارك لاحقًا» بحسب هدف المتعلم')}
          </div>
        </Card>
        <Card title="تدعيم الكلمات الصعبة">
          <div className="stack">
            {flag('reinforcementEnabled', 'مفعّل')}
            <Row label="الطرق المتاحة">
              <span className="row" style={{ gap: 12, flexWrap: 'wrap' }}>{(Object.keys(MODE) as ReinforcementMode[]).map((m) => (
                <label key={m} className="row" style={{ gap: 5, fontSize: 13 }}>
                  <input type="checkbox" disabled={!edit} checked={s.modes.includes(m)}
                    onChange={(e) => set({ modes: (Object.keys(MODE) as ReinforcementMode[]).filter((x) => x === m ? e.target.checked : s.modes.includes(x)) })} />{MODE[m]}
                </label>))}</span>
            </Row>
            {num('reinforcementWords', 'أقصى عدد كلمات', '1–20')}
            {num('reviewCooldownDays', 'أيام التهدئة قبل إعادة الكلمة')}
            {flag('preventRepeats', 'منع تكرار الكلمات المراجَعة حديثًا', 'حتى لو نقص العدد عن الحد')}
          </div>
        </Card>
        <Card title="متى تُعد الكلمة صعبة" subtitle="يكفي تحقق أحد الشروط، بعد الحد الأدنى من المحاولات">
          <div className="stack">
            {num('minAttemptHistory', 'أقل عدد محاولات للحكم')}
            {num('minIncorrectAttempts', 'أخطاء إجمالية')}
            {num('lowAccuracy', 'أو دقة أقل من', '0–1', 0.05)}
            {num('minRecentMistakes', 'أو أخطاء حديثة')}
            {num('recentDays', 'الحديث يعني خلال (يوم)')}
          </div>
        </Card>
        <Card title="أوزان الأولوية" subtitle="نسبية: لا يلزم أن تجمع 100">
          <div className="stack">{WEIGHT.map(([k, label]) => (
            <Row key={k} label={label}><input className="input ltr" style={{ width: 96 }} type="number" min={0} max={100} aria-label={label} disabled={!edit}
              value={Number.isNaN(s.weights[k]) ? '' : s.weights[k]} onChange={(e) => set({ weights: { ...s.weights, [k]: e.target.valueAsNumber } })} /></Row>
          ))}</div>
        </Card>
        <Card title="فيلم الأسبوع">
          <div className="stack">
            {flag('filmEnabled', 'مفعّل', 'وهو مطفأ، يصبح يوم الراحة يومًا عاديًا بواجباته')}
            {flag('filmAutoGenerate', 'يُجهَّز عند فتح التطبيق يوم الراحة', 'وإلا فعند طلب المتعلم')}
            {num('filmMinWords', 'أقل عدد كلمات لإنتاج فيلم')}
            {num('filmMaxWords', 'أقصى كلمات تحملها القصة', 'الأسئلة بعدها تشمل كلمات الأسبوع كلها')}
            {num('filmTargetLines', 'عدد أسطر الحوار', '22 ≈ 90 ثانية')}
          </div>
        </Card>
        <Card title="بعد الفيلم والتخزين">
          <div className="stack">
            {num('filmStoryQuestions', 'أسئلة عن القصة')}
            {num('filmMaxAttempts', 'محاولات الإنتاج', 'بعدها تُفتح الأسئلة دون فيلم')}
            {num('filmAudioRetentionDays', 'أيام الاحتفاظ بالأصوات', 'نحو 0.4 MB لكل فيلم')}
          </div>
        </Card>
      </div>
      {error && <div className="note" role="alert" style={{ color: 'var(--bad)' }}>لم تُحفظ الإعدادات. {error.message}</div>}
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

type NumberKey = { [K in keyof MissionSettings]: MissionSettings[K] extends number ? K : never }[keyof MissionSettings]
type FlagKey = { [K in keyof MissionSettings]: MissionSettings[K] extends boolean ? K : never }[keyof MissionSettings]

function Row({ label, hint, children }: { label: string; hint?: string; children: ReactNode }) {
  return (
    <div className="row between" style={{ gap: 12, flexWrap: 'wrap' }}>
      <div style={{ minWidth: 0 }}><div style={{ fontSize: 13.5 }}>{label}</div>{hint && <div className="muted" style={{ fontSize: 12 }}>{hint}</div>}</div>
      {children}
    </div>
  )
}
