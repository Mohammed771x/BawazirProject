import { BookOpen, ClipboardCheck, ShieldCheck } from 'lucide-react'
import { useState } from 'react'
import { Link } from 'react-router-dom'
import { api } from '../api'
import type { Definitions, EventValidation } from '../api/types'
import { useAuth } from '../auth/AuthContext'
import { Card, Empty, Loader, Tabs } from '../components/ui'
import { formatDateTime, formatValue } from '../lib/format'
import { useAsync } from '../lib/useAsync'

const CONFIG_LABEL: Record<string, string> = {
  skillIntervalDays: 'الفجوة بين المهارات (أيام)', weeklyReviewPeriodDays: 'دورة Weekly Review (أيام)',
  weeklyReviewMaturityDays: 'نضج الكلمة للمراجعة (أيام)', maxAttemptsPerItem: 'أقصى محاولات للسؤال', reportingUtcOffsetHours: 'منطقة التقارير (UTC+)',
  sessionTimeoutMinutes: 'مهلة الجلسة بلا نشاط (دقائق)', overdueDays: 'متأخرة بعد (أيام)', abandonAfterHours: 'منسحب بعد (ساعات)', inactiveDays: 'غير نشط بعد (أيام)',
  sessionCapMinutes: 'أطول Session تُحتسب (دقائق)', weakAccuracy: 'عتبة الضعف (دقة)', minimumSample: 'أقل عينة', longIdleSeconds: 'توقف طويل (ثوانٍ)',
  immediateBackSeconds: 'رجوع فوري (ثوانٍ)', replayStruggle: 'إعادات تعني صعوبة', maxListedUsers: 'أقصى مستخدمين في قائمة',
}

const ACTION_LABEL: Record<string, string> = {
  'user.viewed': 'فتح User 360', 'inquiry.created': 'أنشأ تحقيقًا', 'feedback.note': 'أضاف ملاحظة داخلية',
  'feedback.handled': 'أغلق ملاحظة', 'feedback.reopened': 'أعاد فتح ملاحظة',
  'inquiry.followup': 'حدد موعد متابعة', 'inquiry.rerun': 'أعاد تحقيقًا',
  'decision.proposed': 'اقترح قرارًا', 'decision.edited': 'عدّل قرارًا', 'decision.approve': 'اعتمد قرارًا',
  'decision.reject': 'رفض اقتراحًا', 'decision.implement': 'سجّل تنفيذ قرار', 'decision.reschedule': 'غيّر موعد تقييم',
  'decision.outcome': 'سجّل نتيجة', 'decision.close': 'أغلق قرارًا',
  'change.recorded': 'سجّل تغييرًا', 'change.edited': 'عدّل تغييرًا', 'change.concluded': 'كتب نتيجة تغيير',
  'settings.missions': 'غيّر إعدادات المهمة اليومية', 'settings.rewards': 'غيّر إعدادات المكافآت',
  'achievement.add': 'أضاف إنجازًا', 'achievement.edit': 'عدّل إنجازًا',
}

const COVERAGE: Record<string, [string, string]> = {
  recorded: ['مسجل', 'good'], derived: ['مشتق', 'brand'], partial: ['جزئي', 'warn'], missing: ['غير موجود', 'bad'],
}

/**
 * The data dictionary (brief §15), printed from the backend's own catalogue —
 * the definitions the pages, the evaluations and the AI all compute from.
 */
function Dictionary({ d }: { d: Definitions }) {
  const [tab, setTab] = useState<'metrics' | 'events' | 'brief'>('metrics')
  return (
    <Card flush title={<span className="row"><BookOpen size={16} />قاموس المقاييس والأحداث</span>}
      subtitle="مطبوع من الكود نفسه — كل رقم في الموقع وفي تقييم القرارات يُحسب بهذه التعريفات"
      actions={<Tabs value={tab} onChange={setTab} items={[{ value: 'metrics', label: `المقاييس (${d.metrics.length})` }, { value: 'events', label: 'الأحداث' }, { value: 'brief', label: 'تغطية الأحداث المطلوبة' }]} />}>
      <div className="table-wrap">
        {tab === 'metrics' && (
          <table className="table">
            <thead><tr><th>المقياس</th><th>التعريف وطريقة الحساب</th><th>المصدر</th><th>القيود</th><th>آخر تعديل</th></tr></thead>
            <tbody>{d.metrics.map((m) => (
              <tr key={m.key}>
                <td><div style={{ fontWeight: 500 }}>{m.label}</div><div className="ltr muted" style={{ fontSize: 11, textAlign: 'right' }}>{m.key}</div></td>
                <td style={{ fontSize: 12.5 }}><div>{m.definition}</div><div className="text-2">{m.formula}</div><div className="muted">العينة: {m.sampleUnit} · {m.goodWhenUp ? 'الأفضل أعلى' : 'الأفضل أدنى'}</div></td>
                <td className="ltr muted" style={{ fontSize: 11.5, textAlign: 'right' }}>{m.source}</td>
                <td style={{ fontSize: 12 }} className="text-2">{m.limitation ?? '—'}</td>
                <td className="muted" style={{ fontSize: 12 }}>{m.revised}</td>
              </tr>
            ))}</tbody>
          </table>
        )}
        {tab === 'events' && (
          <table className="table">
            <thead><tr><th>الحدث</th><th>المصدر</th><th>أين يُخزَّن</th><th>المعنى</th></tr></thead>
            <tbody>{d.events.map((e) => (
              <tr key={e.name}><td className="ltr" style={{ textAlign: 'right', fontSize: 12.5 }}>{e.name}</td>
                <td><span className="badge">{e.source === 'client' ? 'التطبيق' : e.source === 'server' ? 'الخادم' : 'جدول قائم'}</span></td>
                <td className="ltr muted" style={{ fontSize: 11.5, textAlign: 'right' }}>{e.where}</td><td style={{ fontSize: 12.5 }}>{e.meaning}</td></tr>
            ))}</tbody>
          </table>
        )}
        {tab === 'brief' && (
          <table className="table">
            <thead><tr><th>الحدث المطلوب</th><th>الحالة</th><th>أين</th><th>ملاحظة</th></tr></thead>
            <tbody>{d.brief.map((b) => {
              const [l, t] = COVERAGE[b.status] ?? [b.status, '']
              return (
                <tr key={b.requested}><td className="ltr" style={{ textAlign: 'right', fontSize: 12.5 }}>{b.requested}</td><td><span className={`badge ${t}`}>{l}</span></td>
                  <td className="ltr muted" style={{ fontSize: 11.5, textAlign: 'right' }}>{b.where}</td><td style={{ fontSize: 12.5 }} className="text-2">{b.note ?? ''}</td></tr>
              )
            })}</tbody>
          </table>
        )}
      </div>
    </Card>
  )
}

const CHECK: Record<string, [string, string]> = {
  ok: ['سليم', 'good'], info: ['للعلم', 'brand'], warn: ['معالَج', 'warn'], fail: ['خلل', 'bad'],
}

/**
 * Whether the event log can be believed, and what each figure was before its
 * definition was standardised (ADR-143). Everything here is the backend's.
 */
function Validation() {
  const [days, setDays] = useState<'7' | '30' | '90'>('7')
  const [all, setAll] = useState(false)
  const state = useAsync(() => api.validation(Number(days)), [days])
  return (
    <Card flush title={<span className="row"><ClipboardCheck size={16} />التحقق من الأحداث</span>}
      subtitle="سلامة سجل الأحداث، والأرقام كما كانت تُحسب وكما تُحسب الآن"
      actions={<Tabs value={days} onChange={setDays} items={[{ value: '7', label: '7 أيام' }, { value: '30', label: '30 يومًا' }, { value: '90', label: '90 يومًا' }]} />}>
      <Loader state={state}>{(v: EventValidation) => {
        const shown = all ? v.checks : v.checks.filter((c) => c.count > 0)
        const clean = v.checks.filter((c) => c.count === 0).length
        return (
          <div className="stack">
            <div className="table-wrap"><table className="table">
              <thead><tr><th>المقياس</th><th className="n">قبل</th><th className="n">الآن</th><th className="n">الفترة السابقة: قبل</th><th className="n">الفترة السابقة: الآن</th><th>لماذا تغيّر</th></tr></thead>
              <tbody>{v.comparison.map((c) => (
                <tr key={c.key}><td style={{ fontWeight: 500 }}>{c.label}</td>
                  <td className="n muted">{formatValue(c.before, c.format)}</td><td className="n" style={{ fontWeight: 600 }}>{formatValue(c.after, c.format)}</td>
                  <td className="n muted">{formatValue(c.prevBefore, c.format)}</td><td className="n">{formatValue(c.prevAfter, c.format)}</td>
                  <td className="text-2" style={{ fontSize: 12.5 }}>{c.why}</td></tr>
              ))}</tbody>
            </table></div>
            <div className="table-wrap"><table className="table">
              <thead><tr><th>الفحص</th><th>الحالة</th><th className="n">العدد</th><th>المعنى</th></tr></thead>
              <tbody>
                {shown.map((c) => {
                  const [label, tone] = CHECK[c.status]
                  return (
                    <tr key={c.key}><td style={{ fontWeight: 500 }}>{c.label}</td><td><span className={`badge ${tone}`}>{label}</span></td><td className="n">{c.count}</td>
                      <td className="text-2" style={{ fontSize: 12.5 }}>{c.meaning}{c.examples.length > 0 && <div className="ltr muted" style={{ fontSize: 11.5, textAlign: 'right' }}>{c.examples.join(' · ')}</div>}</td></tr>
                  )
                })}
                <tr><td colSpan={4}><button className="btn sm ghost" onClick={() => setAll(!all)}>{all ? 'إخفاء الفحوص السليمة' : `${clean} فحصًا سليمًا من ${v.checks.length} — عرض الكل`}</button></td></tr>
              </tbody>
            </table></div>
            {v.echoesByVersion.length > 0 && (
              <div className="grid g-2">
                <table className="table"><thead><tr><th>الفتح المكرر حسب الإصدار</th><th>المنصة</th><th className="n">مرات</th><th className="n">مستخدمون</th></tr></thead>
                  <tbody>{v.echoesByVersion.map((e, i) => <tr key={i}><td className="ltr" style={{ textAlign: 'right' }}>{e.version ?? '—'}</td><td>{e.platform ?? '—'}</td><td className="n">{e.count}</td><td className="n">{e.users}</td></tr>)}</tbody></table>
                <table className="table"><thead><tr><th>الأكثر تكرارًا</th><th className="n">مرات</th></tr></thead>
                  <tbody>{v.echoesByUser.map((e) => <tr key={e.id}><td><Link to={`/users/${e.id}`}>{e.name ?? e.id.slice(0, 8)}</Link></td><td className="n">{e.count}</td></tr>)}</tbody></table>
              </div>
            )}
          </div>
        )
      }}</Loader>
    </Card>
  )
}

export function SettingsPage() {
  const { meta } = useAuth()
  const system = useAsync(() => api.system(), [])
  const owner = meta?.me.role === 'OWNER'
  const audit = useAsync(() => (owner ? api.audit() : Promise.resolve({ items: [] })), [owner])
  const dictionary = useAsync(() => api.definitions(), [])

  return (
    <>
      <div className="page-head">
        <div>
          <h1>إعدادات النظام</h1>
          <p>القيم التي تحكم التعلم والتحليل، صحة التتبع، الصلاحيات، وسجل التدقيق. القيم تُغيَّر في إعدادات الخادم لا من هنا (R3)، عدا المهمة اليومية فإعداداتها في صفحتها.</p>
        </div>
      </div>
      <Loader state={system}>{(s) => (
        <>
          <div className="grid g-2">
            <Card flush title="قواعد التعلم" subtitle="من WordOsConfiguration">
              <table className="table"><tbody>{Object.entries(s.configuration).map(([k, v]) => <tr key={k}><td>{CONFIG_LABEL[k] ?? k}</td><td className="n">{v}</td></tr>)}</tbody></table>
            </Card>
            <Card flush title="عتبات التحليل" subtitle="AdminIntel — ما يعنيه «متأخر» و«منسحب» و«ضعيف»">
              <table className="table"><tbody>{Object.entries(s.thresholds).map(([k, v]) => <tr key={k}><td>{CONFIG_LABEL[k] ?? k}</td><td className="n">{v}</td></tr>)}</tbody></table>
            </Card>
          </div>
          <div className="grid g-2">
            <Card flush title="صحة التتبع — آخر 24 ساعة" subtitle={meta?.tracking.clientSince ? `أحداث التطبيق منذ ${formatDateTime(meta.tracking.clientSince)}` : 'لم تصل أحداث من التطبيق بعد'}>
              {s.tracking.length === 0 ? <Empty title="لا أحداث في آخر 24 ساعة" /> : (
                <table className="table"><thead><tr><th>الحدث</th><th>المصدر</th><th className="n">العدد</th></tr></thead>
                  <tbody>{s.tracking.map((t) => <tr key={t.name + t.source}><td className="ltr" style={{ textAlign: 'right' }}>{t.name}</td><td><span className="badge">{t.source === 'CLIENT' ? 'التطبيق' : 'الخادم'}</span></td><td className="n">{t.count}</td></tr>)}</tbody></table>
              )}
            </Card>
            <Card flush title="إصدارات التطبيق — آخر 30 يومًا">
              {s.versions.length === 0 ? <Empty title="لا بيانات إصدار بعد" /> : (
                <table className="table"><thead><tr><th>الإصدار</th><th>المنصة</th><th className="n">مستخدمون</th></tr></thead>
                  <tbody>{s.versions.map((v, i) => <tr key={i}><td className="ltr" style={{ textAlign: 'right' }}>{v.version}</td><td>{v.platform}</td><td className="n">{v.users}</td></tr>)}</tbody></table>
              )}
            </Card>
          </div>
          <Card flush title={<span className="row"><ShieldCheck size={16} />الصلاحيات</span>} subtitle="المالك يرى كل شيء. المحلل يرى كل الأرقام دون بيانات التواصل، ولا يرى سجل التدقيق. الترقية تتم عبر SQL فقط (ADR-061).">
            <table className="table"><thead><tr><th>الاسم</th><th>البريد</th><th>الدور</th></tr></thead>
              <tbody>{s.admins.map((a) => <tr key={a.email}><td>{a.name}</td><td className="ltr" style={{ textAlign: 'right' }}>{a.email}</td><td><span className={`badge ${a.role === 'OWNER' ? 'brand' : ''}`}>{a.role === 'OWNER' ? 'مالك' : 'محلل'}</span></td></tr>)}</tbody></table>
          </Card>
        </>
      )}</Loader>
      <Validation />
      <Loader state={dictionary}>{(d) => <Dictionary d={d} />}</Loader>
      {owner && (
        <Card flush title="سجل التدقيق" subtitle="من فتح بيانات أي مستخدم، ومن غيّر ماذا — آخر 200 عملية">
          <Loader state={audit}>{(a) => a.items.length === 0 ? <Empty title="لا عمليات بعد" /> : (
            <table className="table"><thead><tr><th>الوقت</th><th>المسؤول</th><th>العملية</th><th>الهدف</th><th>العنوان</th></tr></thead>
              <tbody>{a.items.map((i) => (
                <tr key={i.id}><td className="muted">{formatDateTime(i.createdAt)}</td><td>{i.actor}</td><td>{ACTION_LABEL[i.action] ?? i.action}{i.detail && <span className="muted"> · {i.detail}</span>}</td>
                  <td className="ltr muted" style={{ fontSize: 11.5, textAlign: 'right' }}>{i.targetId?.slice(0, 13)}</td><td className="ltr muted" style={{ textAlign: 'right' }}>{i.address}</td></tr>
              ))}</tbody></table>
          )}</Loader>
        </Card>
      )}
    </>
  )
}
