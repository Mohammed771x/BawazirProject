import { useState } from 'react'
import { api } from '../api'
import type { DifficultyFilters, DifficultyReport, DifficultyRow, Format } from '../api/types'
import { HBars, SKILL_COLOR } from '../components/charts/Charts'
import { Card, Empty, Loader } from '../components/ui'
import { filterKey, useFilters } from '../lib/filters'
import { formatValue, SKILL_AR } from '../lib/format'
import { useAsync } from '../lib/useAsync'

const names: Record<string, string> = {
  COMPREHENSION: 'فهم المحتوى', TARGET_WORD: 'معنى الكلمة', SPEAKING_CONVERSATION: 'محادثة',
  SPELLING_TASK: 'تهجئة', WRITING_TASK: 'كتابة جملة', UNKNOWN: 'غير معروف', 'answer-key-v1': 'مفتاح الإجابة v1',
  failure: 'أخطاء كثيرة', retry: 'إعادات كثيرة', slow: 'إجابة بطيئة', evaluation: 'تعذّر التقييم مرارًا',
  abandonment: 'انسحاب مرتفع', attempts: 'المحاولات', first: 'الإجابات الأولى', time: 'الأزمنة',
  learners: 'الطلاب', activities: 'التمارين',
}
const name = (s: string) => names[s] ?? s
const pct = (v: number | null) => formatValue(v, 'pct')
const num = (v: number | null) => formatValue(v, 'num')
const ms = (v: number | null) => formatValue(v, 'ms')

export function DifficultyPage() {
  const { filters, params, setParams } = useFilters()
  const f: DifficultyFilters = {
    ...filters,
    exerciseType: params.get('exerciseType') || undefined,
    template: params.get('template') || undefined,
    evaluationVersion: params.get('evaluationVersion') || undefined,
  }
  const change = (patch: DifficultyFilters) => {
    const next = new URLSearchParams(params)
    for (const [k, v] of Object.entries(patch)) {
      if (!v) next.delete(k)
      else next.set(k, String(v))
    }
    setParams(next, { replace: true })
  }
  const state = useAsync(() => api.difficulty(f), [filterKey(f)])
  return <>
    <div className="page-head">
      <div>
        <h1>صعوبة المهارات</h1>
        <p>قارن التمارين الرسمية التي فُتحت خلال الفترة، ثم افحص نوع السؤال والقالب وإصدار التقييم.</p>
      </div>
    </div>
    <Loader state={state}>{d => <>
      <Card title="تفاصيل العيّنة" actions={<button className="btn ghost sm" onClick={() => change({
        exerciseType: '', template: '', evaluationVersion: '', version: '', cohort: '',
      })}>مسح فلاتر التفاصيل</button>}>
        <div className="difficulty-filters">
          {([
            ['version', 'إصدار التطبيق وقت الإجابة', d.versions],
            ['exerciseType', 'نوع السؤال', d.types],
            ['template', 'قالب التمرين', d.templates],
            ['evaluationVersion', 'إصدار التقييم', d.evaluators],
          ] as const).map(([key, label, values]) => (
            <label key={key}>{label}
              <select className="select" value={f[key] ?? ''} onChange={e => change({ [key]: e.target.value })}>
                <option value="">الكل</option>
                {Array.from(new Set([...values, ...(f[key] ? [f[key]] : [])])).map(v => <option key={v} value={v}>{name(v)}</option>)}
              </select>
            </label>
          ))}
          <label>أسبوع التسجيل
            <input className="input ltr" type="date" value={f.cohort ?? ''} onChange={e => change({ cohort: e.target.value })} />
          </label>
        </div>
      </Card>
      <DifficultyBody key={filterKey(f)} data={d} onSelect={change} />
    </>}</Loader>
  </>
}

type Metric = 'firstAttemptAccuracy' | 'retryRate' | 'abandonmentRate' | 'averageResponseMs'
const charts: [Metric, string, Format][] = [
  ['firstAttemptAccuracy', 'دقة المحاولة الأولى', 'pct'],
  ['retryRate', 'التمارين التي احتاجت إعادة', 'pct'],
  ['abandonmentRate', 'الانسحاب من التمرين', 'pct'],
  ['averageResponseMs', 'متوسط زمن الإجابة', 'ms'],
]

function Score({ row }: { row: DifficultyRow }) {
  return row.index == null
    ? <span className="difficulty-low">بيانات غير كافية<small>ينقص عدد {row.insufficient.map(name).join('، ')}</small></span>
    : <b className="badge brand">{num(row.index)}</b>
}

function SkillName({ row }: { row: DifficultyRow }) {
  return <span className="row"><span className="dot" style={{ background: SKILL_COLOR[row.skill] }} />{SKILL_AR[row.skill]}</span>
}

export function DifficultyBody({ data: d, onSelect }: {
  data: DifficultyReport
  onSelect: (patch: DifficultyFilters) => void
}) {
  const o = d.settings
  const [mode, setMode] = useState('all')
  const [limit, setLimit] = useState(25)
  const rows = d.exercises.filter(r => {
    if (mode === 'repeated') return r.repeatedEvaluationErrors
    if (mode === 'errors') return r.evaluationErrors > 0
    if (mode === 'flags') return r.flags.length > 0
    return true
  })
  const ranked = d.ranking.map(skill => d.skills.find(r => r.skill === skill)!)
  const item = (r: DifficultyRow) => ({ label: SKILL_AR[r.skill], color: SKILL_COLOR[r.skill] })
  return <>
    <div className="grid g-2">
      <Card title="ترتيب الصعوبة" subtitle="من 100 نقطة. الدرجة الأعلى تعني صعوبة أكبر ضمن العيّنة المحددة.">
        {ranked.length ? <HBars unit="num" max={100} items={ranked.map(r => ({
          ...item(r), value: r.index, sub: `${r.attempts} محاولة مقيّمة`,
        }))} /> : <Empty title="بيانات غير كافية" text="تظهر أحجام العينات في جدول المقارنة." />}
        <p className="difficulty-note">المؤشر يساعد على تحديد ما يستحق المراجعة. اختلاف المستوى أو تصميم السؤال أو المقيّم قد يغيّر الترتيب.</p>
      </Card>
      <Card title="كيف تُحسب الدرجة؟" subtitle="الأوزان والحدود قابلة للتعديل من إعدادات الخادم.">
        <div className="difficulty-weights">
          {([['خطأ المحاولة الأولى', o.firstWeight], ['الإعادة', o.retryWeight],
            ['الانسحاب', o.abandonWeight], ['تجاوز الزمن المعتاد', o.timeWeight]] as const).map(([key, value]) =>
            <div key={key}><strong>{value}%</strong><span>{key}</span></div>)}
        </div>
        <p className="difficulty-note">تُحسب كل نسبة من صفر إلى واحد وتُضرب في وزنها. يبدأ أثر الزمن بعد تجاوز الزمن المرجعي ويبلغ أقصاه عند ضعفه. الأزمنة المرجعية تقديرات أولية قابلة للضبط.</p>
        <p className="difficulty-note">يشترط الترتيب {o.minimumAttempts} محاولة مقيّمة و{o.minimumActivities} تمارين و{o.minimumLearners} طلاب على الأقل
          {o.firstWeight > 0 && `، مع ${o.minimumFirst} إجابات أولى`}{o.timeWeight > 0 && ` و${o.minimumTimed} قياسات زمن`}. تظهر أرقام العيّنات الأصغر في الجدول فقط.</p>
      </Card>
    </div>

    <Card flush title="مقارنة الأداء" subtitle="تُحسب نسب الاجتياز والإعادة والانسحاب من التمارين المفتوحة. تشير الشرطة إلى غياب القياس.">
      <div className="table-wrap">
        <table className="table difficulty-table">
          <thead><tr>
            <th>المهارة</th><th>المؤشر</th><th>الطلاب</th><th>المحاولات</th><th>أول محاولة</th>
            <th>الدقة الكلية</th><th>الاجتياز</th><th>الإعادة</th><th>الانسحاب</th>
            <th>متوسط الإجابة</th><th>محاولات لكل اجتياز</th>
          </tr></thead>
          <tbody>{d.skills.map(r => <tr key={r.skill}>
            <td><SkillName row={r} /></td><td><Score row={r} /></td>
            <td>{r.learners}</td><td>{r.attempts}<small>أولى {r.firstAttempts}</small></td>
            <td>{pct(r.firstAttemptAccuracy)}</td><td>{pct(r.overallAccuracy)}</td>
            <td>{pct(r.passRate)}<small dir="ltr">{r.passed} / {r.started}</small></td>
            <td>{pct(r.retryRate)}<small>{r.retried} تمرين</small></td>
            <td>{pct(r.abandonmentRate)}<small>{r.abandoned} تمرين</small></td>
            <td>{ms(r.averageResponseMs)}<small>{r.timed} قياس</small></td>
            <td>{num(r.averageAttemptsPerCompletion)}</td>
          </tr>)}</tbody>
        </table>
      </div>
    </Card>

    <div className="grid g-2">
      {charts.map(([metric, title, unit]) => <Card key={metric} title={title}
        subtitle={metric === 'averageResponseMs' ? 'زمن رد الطالب، ويُقاس في المحادثة لكل دور.' : undefined}>
        {ranked.length ? <HBars unit={unit} max={unit === 'pct' ? 1 : undefined}
          items={d.skills.filter(r => r.index != null).map(r => ({ ...item(r), value: r[metric] }))} />
          : <Empty title="بيانات غير كافية" />}
      </Card>)}
    </div>

    <Card flush title="تشخيص التمارين" subtitle="اختر مجموعة لعزلها في جميع الرسوم. الاجتياز والانسحاب يخصّان التمرين كاملًا. قد يضم أكثر من نوع سؤال، فلا تجمع صفوف الجدول."
      actions={<select aria-label="تصفية المؤشرات" className="select" value={mode} onChange={e => { setMode(e.target.value); setLimit(25) }}>
        <option value="all">كل المجموعات</option><option value="flags">مؤشرات تستحق المراجعة</option>
        <option value="errors">تعذّر التقييم الآلي</option>
        <option value="repeated">أعطال التقييم المتكررة ({o.repeatedErrors} فأكثر)</option>
      </select>}>
      {!rows.length ? <Empty title="لا توجد تمارين مطابقة" /> : <div className="table-wrap">
        <table className="table difficulty-table">
          <thead><tr><th>التمرين</th><th>القالب والمقيّم</th><th>العيّنة</th><th>المؤشر</th>
            <th>الإجابات الخاطئة</th><th>الإعادة</th><th>الانسحاب</th><th>زمن الإجابة</th>
            <th>أعطال التقييم</th><th>إشارات للمراجعة</th></tr></thead>
          <tbody>{rows.slice(0, limit).map(r => <tr key={JSON.stringify([r.skill, r.exerciseType, r.template, r.evaluationVersion])}>
            <td><button className="btn ghost sm" onClick={() => onSelect({
              skill: r.skill, exerciseType: r.exerciseType!, template: r.template!, evaluationVersion: r.evaluationVersion!,
            })}><SkillName row={r} /></button><small>{name(r.exerciseType!)}</small></td>
            <td><bdi>{name(r.template!)}</bdi><small><bdi>{name(r.evaluationVersion!)}</bdi></small></td>
            <td>{r.attempts} محاولة<small>{r.started} تمرين · {r.learners} طالب</small></td>
            <td><Score row={r} /></td><td>{pct(r.failureRate)}</td><td>{pct(r.retryRate)}</td>
            <td>{pct(r.abandonmentRate)}</td><td>{ms(r.averageResponseMs)}<small>المعتاد {ms(r.normalMs)}</small></td>
            <td>{r.evaluationErrors}<small>في {r.errorActivities} تمرين</small></td>
            <td>{r.flags.length ? r.flags.map(k => <span key={k} className="badge warn">{name(k)}</span>) : '—'}</td>
          </tr>)}</tbody>
        </table>
        {rows.length > limit && <button className="btn ghost" onClick={() => setLimit(limit + 25)}>عرض المزيد</button>}
      </div>}
    </Card>
    <Card title="تأخّر اجتياز الكلمات" subtitle="المدة من أول إخفاق مسجّل حتى اجتياز الكلمة في المهارة نفسها. تشمل فاصل التكرار المتباعد، وتستبعد الكلمات التي ما زالت قيد التعلّم.">
      <div className="table-wrap">
        <table className="table difficulty-table">
          <thead><tr><th>المهارة</th><th>تمارين مكتملة</th><th>محاولات لكل كلمة اجتازت</th><th>كلمات اجتازت بعد إخفاق</th>
            <th>متوسط المدة بالساعات</th><th>زمن الإجابة المرجعي</th></tr></thead>
          <tbody>{d.skills.map(r => <tr key={r.skill}>
            <td><SkillName row={r} /></td><td>{r.completed}</td><td>{num(r.averageAttemptsPerWord)}</td>
            <td>{r.recoveredWords}</td><td>{num(r.averageRecoveryHours)}</td><td>{ms(r.normalMs)}</td>
          </tr>)}</tbody>
        </table>
      </div>
    </Card>
    <details className="card difficulty-rules">
      <summary>تعاريف القياس وحدود التنبيه</summary>
      <p>يتبع التمرين تاريخ فتحه ومستوى الطالب المسجل عند الفتح. يستبعد التحليل التدريب الحر. يُعدّ التمرين مجتازًا عند إكماله ونجاح كل كلماته المستهدفة. متوسط المحاولات لكل اجتياز يحسب الإجابات المقيّمة في التمارين المجتازة.</p>
      <p>تعني الإعادة تكرار إجابة أو عودة كلمة سبق تقييمها في المهارة. يُحسب الانسحاب عند ترك التمرين أو استبداله أو مرور أكثر من {d.abandonAfterHours} ساعة على آخر تفاعل فيه دون إكماله.</p>
      <p>في المحادثة تُقيَّم كل كلمة عند نهاية الحوار. لا يُحسب تعذّر التقييم الآلي إجابة خاطئة. قد يغيب إصدار المقيّم إذا انقطع الاتصال أو كان السجل قديمًا.</p>
      <p>تظهر إشارات المراجعة بدءًا من {pct(o.highFailure)} إجابات خاطئة أو {pct(o.highRetry)} إعادة أو {pct(o.highAbandonment)} انسحاب أو {num(o.slowMultiple)} ضعف الزمن المعتاد أو {o.repeatedErrors} أعطال تقييم. تُستبعد الأزمنة التي تتجاوز {ms(o.maxResponseMs)}.</p>
    </details>
  </>
}
