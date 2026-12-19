import { useState } from 'react'
import { api } from '../api'
import type { FunnelQuery } from '../api/client'
import type { CohortPerformance, Filters, FunnelReport, FunnelResult, Share } from '../api/types'
import { SKILL_COLOR } from '../components/charts/Charts'
import { FunnelChart, Reasons } from '../components/Funnel'
import { Card, Empty, Help, Loader, Tabs } from '../components/ui'
import { filterKey, useFilters } from '../lib/filters'
import { duration, formatDate, formatValue, skillLabel } from '../lib/format'
import { useAsync } from '../lib/useAsync'

const WINDOWS = [{ value: '', label: 'حتى الآن' }, { value: '7', label: '7 أيام' }, { value: '14', label: '14 يومًا' }, { value: '30', label: '30 يومًا' }]

/**
 * The learning funnel (ADR-144): where students stop, where words stop, and
 * which of the two it was. Every figure is the backend's.
 */
export function FunnelPage() {
  const { filters, params, setParams } = useFilters()
  const window = params.get('window') ?? ''
  const cohortBy = params.get('cohortBy') === 'day' ? 'day' : 'week'
  const query: FunnelQuery = { window: window ? Number(window) : undefined, cohortBy }
  const state = useAsync(() => api.funnel(filters, query), [filterKey(filters), window, cohortBy])
  const put = (k: string, v: string) => {
    const next = new URLSearchParams(params)
    if (v) next.set(k, v); else next.delete(k)
    setParams(next, { replace: true })
  }
  return (
    <>
      <div className="page-head">
        <div>
          <h1>قمع التعلم</h1>
          <p>من التسجيل إلى أول كلمة Active: أين يتوقف الطلاب، وأين تتوقف الكلمات؟ الفترة في الأعلى هي تاريخ التسجيل للطلاب وتاريخ الإضافة للكلمات.</p>
        </div>
      </div>
      <Loader state={state}>{(d) => (
        <>
          <div className="row wrap" style={{ gap: 10 }}>
            <span className="row" style={{ gap: 6 }}><span className="muted" style={{ fontSize: 12.5 }}>مدة القياس</span>
              <Help text="«حتى الآن» يعطي من سجّل مبكرًا وقتًا أطول. اختيار مدة يقيس الجميع على أول N يومًا، ويستبعد من لم يكملها بعد." />
              <Tabs value={window} onChange={(v) => put('window', v)} items={WINDOWS} /></span>
            <Pick label="المنصة" value={filters.platform} options={d.platforms} onChange={(v) => put('platform', v)} />
            <Pick label="الإصدار" value={filters.version} options={d.versions} onChange={(v) => put('version', v)} />
            <Pick label="أسبوع التسجيل" value={filters.cohort} options={d.weeks} name={(w) => `أسبوع ${formatDate(w)}`} onChange={(v) => put('cohort', v)} />
          </div>
          <Body d={d} filters={filters} query={query} onCohortBy={(v) => put('cohortBy', v === 'day' ? 'day' : '')} cohortBy={cohortBy} />
        </>
      )}</Loader>
    </>
  )
}

function Pick({ label, value, options, name, onChange }: { label: string; value?: string; options: string[]; name?: (v: string) => string; onChange: (v: string) => void }) {
  return (
    <select className="select" aria-label={label} value={value ?? ''} onChange={(e) => onChange(e.target.value)}>
      <option value="">{label}: الكل</option>
      {options.map((o) => <option key={o} value={o}>{o === 'unknown' ? 'غير معروف' : name ? name(o) : o}</option>)}
    </select>
  )
}

function Body({ d, filters, query, cohortBy, onCohortBy }: { d: FunnelReport; filters: Filters; query: FunnelQuery; cohortBy: 'week' | 'day'; onCohortBy: (v: 'week' | 'day') => void }) {
  return (
    <>
      <div className="grid g-2">
        <Answer title="أين نخسر أكثر الطلاب؟" r={d.students} unit="طالبًا" empty="لم يسجل أحد في هذه الفترة" />
        <Answer title="أين نخسر أكثر الكلمات؟" r={d.words} unit="كلمة" empty="لم تُضف كلمات في هذه الفترة" />
      </div>
      {d.windowDays !== null && d.windowDays < d.minimumDaysToActive && (
        <div className="note" style={{ fontSize: 12.5 }}>لا يمكن لكلمة أن تصبح Active قبل {d.minimumDaysToActive} أيام بسبب الفجوات بين المهارات، فلا تصل إلى المرحلة الأخيرة خلال {d.windowDays} أيام إلا كلمة قدّم المالك جدولها.</div>
      )}
      <Card title={`قمع الطلاب${d.skill ? ` — ${skillLabel(d.skill)}` : ''}`} subtitle={<Population r={d.students} noun="طالب سجّل" window={d.windowDays} />}>
        {d.students.population === 0 ? <Empty title="لم يسجل أحد في هذه الفترة" text="وسّع الفترة في الأعلى." />
          : <FunnelChart stages={d.students.stages} kind="student" filters={filters} query={query} worst={d.students.mostLost} />}
      </Card>
      <Card title={`قمع الكلمات${d.skill ? ` — ${skillLabel(d.skill)}` : ''}`} subtitle={<Population r={d.words} noun="كلمة أُضيفت" window={d.windowDays} />}>
        {d.words.population === 0 ? <Empty title="لم تُضف كلمات في هذه الفترة" /> : (
          <div className="stack lg">
            <FunnelChart stages={d.words.stages} kind="word" filters={filters} query={query} worst={d.words.mostLost} />
            <WordLoss d={d} />
          </div>
        )}
      </Card>
      <Skills d={d} />
      <Times d={d} />
      <Breakdowns d={d} />
      <Cohorts d={d} by={cohortBy} onBy={onCohortBy} />
      <div className="muted" style={{ fontSize: 12.5 }}>
        «خسارة» = لم يصل وبلا نشاط منذ {d.inactiveDays} أيام، أو كلمة محذوفة أو متعثرة. من ما زال نشطًا أو ينتظر الفجوة الزمنية يظهر في التسرّب ولا يُعد خسارة.
        الأزمنة تستبعد من قدّم المالك جدولهم.
      </div>
    </>
  )
}

function Answer({ title, r, unit, empty }: { title: string; r: FunnelResult; unit: string; empty: string }) {
  const w = r.mostLost
  const other = r.steepest && r.steepest.to !== w?.to ? r.steepest : null
  return (
    <Card title={title}>
      {r.population === 0 ? <div className="muted">{empty}</div> : !w ? <div className="muted">لا خسارة حتى الآن — من لم يكملوا ما زالوا في الطريق.</div> : (
        <div>
          <div style={{ fontSize: 17, fontWeight: 600 }}>بعد <bdi>«{w.fromLabel}»</bdi> وقبل <bdi>«{w.toLabel}»</bdi></div>
          <div className="text-2" style={{ marginTop: 4 }}><b className="num" style={{ color: 'var(--bad)' }}>{w.lost}</b> {unit} من {w.reached} وصلوا إلى هناك ({formatValue(w.lossRate, 'pct')})</div>
          {other && <div className="muted" style={{ fontSize: 12.5, marginTop: 6 }}>وأعلى نسبة خسارة: قبل <bdi>«{other.toLabel}»</bdi> — <bdi>{formatValue(other.lossRate, 'pct')}</bdi> ({other.lost} من {other.reached})</div>}
        </div>
      )}
    </Card>
  )
}

function Population({ r, noun, window }: { r: FunnelResult; noun: string; window: number | null }) {
  return <>{formatValue(r.population, 'int')} {noun}{window !== null && <> · أول {window} يومًا لكل واحد{r.tooRecent > 0 && <> · استُبعد {r.tooRecent} لم يكملوها بعد</>}</>} · اضغط أي مرحلة لترى من لم يصل إليها</>
}

/** The question the word funnel exists for: did the student stop, or the word? */
function WordLoss({ d }: { d: FunnelReport }) {
  const n = (...keys: string[]) => d.wordLoss.filter((r) => keys.includes(r.key)).reduce((a, r) => a + r.count, 0)
  const groups = [
    { label: 'الطالب توقف عن التطبيق', hint: 'كلماته تقف معه', count: n('learner_stopped'), color: 'var(--series-2)' },
    { label: 'الطالب نشط والكلمة لا تتحرك', hint: `تتعثر في مهارتها ${n('struggling')} · لم يُفتح تمرينها ${n('not_practised')}`, count: n('struggling', 'not_practised'), color: 'var(--series-1)' },
    { label: 'حذفها الطالب', hint: '', count: n('deleted'), color: 'var(--series-3)' },
    { label: 'تنتظر الفجوة الزمنية', hint: 'ليست خسارة', count: n('waiting'), color: 'var(--text-3)' },
  ]
  const total = groups.reduce((a, g) => a + g.count, 0)
  if (total === 0) return null
  return (
    <div>
      <div style={{ fontWeight: 600, fontSize: 13, marginBottom: 8 }}>{total} كلمة لم تصبح Active — لماذا؟</div>
      <div className="loss-bar">{groups.filter((g) => g.count > 0).map((g) => <span key={g.label} style={{ flex: g.count, background: g.color }} title={`${g.label}: ${g.count}`} />)}</div>
      <div className="evidence-grid" style={{ marginTop: 10 }}>
        {groups.map((g) => (
          <div key={g.label} className="evidence"><div className="l row" style={{ gap: 6 }}><span className="dot" style={{ background: g.color }} />{g.label}</div>
            <div className="v">{g.count} <span className="muted" style={{ fontSize: 13, fontWeight: 400 }}>{formatValue(g.count / total, 'pct')}</span></div>
            {g.hint && <div className="muted" style={{ fontSize: 11.5 }}>{g.hint}</div>}</div>
        ))}
      </div>
    </div>
  )
}

function Skills({ d }: { d: FunnelReport }) {
  return (
    <Card flush title="الكلمات عبر المهارات الخمس" subtitle="لكل مهارة: كم كلمة وصلت إليها، وكم دخلت تمرينها، وكم اجتازتها">
      <div className="table-wrap"><table className="table">
        <thead><tr><th>المهارة</th><th className="n">وصلت</th><th className="n">دخلت تمرينًا</th><th className="n">اجتازت</th><th className="n">التسرّب</th><th className="n">حتى التمرين</th><th className="n">حتى الاجتياز</th><th>من لم يجتز</th></tr></thead>
        <tbody>{d.bySkill.map((s) => (
          <tr key={s.skill}>
            <td><span style={{ color: SKILL_COLOR[s.skill] }}>●</span> {s.position}. {skillLabel(s.skill)}<div className="muted" style={{ fontSize: 11.5 }}>{s.students} طالبًا</div></td>
            <td className="n">{s.arrived}</td>
            <td className="n">{s.started} <span className="muted">{formatValue(s.startRate, 'pct')}</span></td>
            <td className="n">{s.passed} <span className="muted">{formatValue(s.passRate, 'pct')}</span></td>
            <td className="n" style={{ fontWeight: 600, color: (s.dropOff ?? 0) >= 0.4 ? 'var(--bad)' : undefined }}>{formatValue(s.dropOff, 'pct')}</td>
            <td className="n">{s.medianToStartMs === null ? '—' : duration(s.medianToStartMs)}</td>
            <td className="n">{s.medianToPassMs === null ? '—' : duration(s.medianToPassMs)}</td>
            <td style={{ minWidth: 220 }}><Reasons reasons={s.reasons} /></td>
          </tr>
        ))}</tbody>
      </table></div>
    </Card>
  )
}

function Times({ d }: { d: FunnelReport }) {
  const [level, setLevel] = useState<'student' | 'word' | 'skill_gap'>('student')
  return (
    <Card flush title="الوقت بين المراحل" subtitle="الوسيط أصدق من المتوسط حين يتأخر قليلون كثيرًا"
      actions={<Tabs value={level} onChange={setLevel} items={[{ value: 'student', label: 'للطالب' }, { value: 'word', label: 'للكلمة' }, { value: 'skill_gap', label: 'بين المهارات' }]} />}>
      <div className="table-wrap"><table className="table">
        <thead><tr><th>من — إلى</th><th className="n">الوسيط</th><th className="n">المتوسط</th><th className="n">أبطأ 10%</th><th className="n">العينة</th></tr></thead>
        <tbody>{d.times.filter((t) => t.level === level).map((t) => (
          <tr key={t.key}><td><div style={{ fontWeight: 500 }}>{t.label}</div><div className="muted" style={{ fontSize: 11.5 }}>{t.hint}</div></td>
            {[t.medianMs, t.avgMs, t.p90Ms].map((v, i) => <td key={i} className="n" style={i === 0 ? { fontWeight: 600 } : undefined}>{v === null ? '—' : duration(v)}</td>)}
            <td className="n muted">{t.sample}</td></tr>
        ))}</tbody>
      </table></div>
    </Card>
  )
}

const shade = (v: number | null) => {
  if (v === null) return { background: 'transparent' }
  const step = Math.min(4, Math.max(0, Math.ceil(v * 5) - 1))
  return { background: `var(--seq-${step})`, color: step === 4 ? 'var(--heat-ink)' : step === 3 ? '#fff' : 'var(--text)' }
}

function Breakdowns({ d }: { d: FunnelReport }) {
  const [key, setKey] = useState(d.breakdowns[0]?.key ?? 'platform')
  const b = d.breakdowns.find((x) => x.key === key)
  return (
    <Card title="من يتسرّب؟" subtitle={b?.note} actions={<Tabs value={key} onChange={setKey} items={d.breakdowns.map((x) => ({ value: x.key, label: x.label }))} />}>
      {!b || b.rows.length === 0 ? <Empty /> : (
        <div className="table-wrap"><table className="cohort">
          <thead><tr><th style={{ textAlign: 'start' }}>{b.label}</th><th>الطلاب</th>{d.students.stages.slice(1).map((s) => <th key={s.key}>{s.label}</th>)}<th style={{ textAlign: 'start' }}>أكبر خسارة قبل</th></tr></thead>
          <tbody>{b.rows.map((r) => (
            <tr key={r.value}><td className="label">{r.label}</td><td className="num">{r.size}</td>
              {r.counts.slice(1).map((c, i) => <td key={i} style={shade(c / r.size)} title={`${c} من ${r.size}`}>{formatValue(Math.round((c / r.size) * 100) / 100, 'pct')}</td>)}
              <td className="label">{r.mostLost ? `${r.mostLost.toLabel} (${r.mostLost.lost})` : '—'}</td></tr>
          ))}</tbody>
        </table></div>
      )}
      {b && b.rows.some((r) => r.size < 5) && <div className="muted" style={{ fontSize: 12, marginTop: 8 }}>مجموعة من أقل من 5 طلاب تتغير نسبتها كثيرًا بطالب واحد.</div>}
    </Card>
  )
}

function Cohorts({ d, by, onBy }: { d: FunnelReport; by: 'week' | 'day'; onBy: (v: 'week' | 'day') => void }) {
  const cell = (s: Share, key: string) => <td key={key} style={shade(s.rate)} title={`${s.count} من ${s.of}`}>{s.rate === null ? '—' : formatValue(Math.round(s.rate * 100) / 100, 'pct')}</td>
  const columns: [keyof CohortPerformance, string][] = [['firstWord', 'أول كلمة'], ['firstPractice', 'أول تمرين'], ['firstSkill', 'أول مهارة'], ['firstActive', 'أول Active'], ['d1', 'D1 تعلّم'], ['d7', 'D7 تعلّم'], ['d30', 'D30 تعلّم']]
  return (
    <Card title="أداء الدفعات" subtitle="كل صف دفعة سجّلت معًا. الأسبوع يبدأ السبت، ويُعرض كاملًا ولو بدأت الفترة في منتصفه"
      actions={<Tabs value={by} onChange={onBy} items={[{ value: 'week', label: 'أسبوعيًا' }, { value: 'day', label: 'يوميًا' }]} />}>
      {d.cohorts.length === 0 ? <Empty title="لا تسجيلات في الفترة" /> : (
        <>
          <div className="table-wrap"><table className="cohort">
            <thead><tr><th style={{ textAlign: 'start' }}>سجّلوا</th><th>العدد</th>{columns.map(([k, l]) => <th key={k}>{l}</th>)}</tr></thead>
            <tbody>{d.cohorts.map((c) => (
              <tr key={c.cohort}><td className="label">{formatDate(c.cohort)}{by === 'week' && ` – ${formatDate(c.until)}`}{c.open && <span className="badge warn" style={{ marginInlineStart: 6 }} title="لم يمضِ وقت يكفي للوصول إلى Active">مفتوحة</span>}</td>
                <td className="num">{c.size}</td>{columns.map(([k]) => cell(c[k] as Share, k))}</tr>
            ))}</tbody>
          </table></div>
          <div className="muted" style={{ fontSize: 12, marginTop: 8 }}>
            D1 وD7 وD30 هنا تعلّم فعلي: أجاب عن سؤال خلال {d.retentionWindowDays} أيام تبدأ من ذلك اليوم، لأن المسار نفسه يطلب انتظار {d.retentionWindowDays - 1} يوم بين المهارات. تظهر — حتى تمر النافذة كاملة. هذا غير Retention في صفحتها، التي تقيس العودة إلى التطبيق.
          </div>
        </>
      )}
    </Card>
  )
}
