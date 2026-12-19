import { useState } from 'react'
import { Link } from 'react-router-dom'
import { api } from '../api'
import type { FunnelQuery } from '../api/client'
import type { Filters, FunnelRow, FunnelStage, StopReason, WorstStep } from '../api/types'
import { filterKey } from '../lib/filters'
import { duration, formatDate, formatValue, skillLabel } from '../lib/format'
import { useAsync } from '../lib/useAsync'
import { Drawer, Empty, Loader } from './ui'
import { UserTable } from './UserTable'

const detailed = (s: FunnelStage | FunnelRow): s is FunnelRow => 'reasons' in s

/**
 * A funnel, drawn the same wherever it appears. Pressing a stage opens those
 * who did not reach it.
 */
export function FunnelChart({ stages, kind, filters, query, worst }: {
  stages: (FunnelStage | FunnelRow)[]; kind: 'student' | 'word'; filters: Filters; query?: FunnelQuery; worst?: WorstStep | null
}) {
  const [open, setOpen] = useState<number | null>(null)
  const top = stages[0]?.count ?? 0
  return (
    <>
      <div className="funnel">
        {stages.map((s, i) => {
          const missing = i === 0 ? 0 : stages[i - 1].count - s.count
          const press = missing > 0 ? () => setOpen(i) : undefined
          return (
            <div key={s.key} className={`funnel-row ${open === i ? 'selected' : ''} ${worst?.to === s.key ? 'worst' : ''}`} style={press ? undefined : { cursor: 'default' }}
              onClick={press} role={press ? 'button' : undefined} tabIndex={press ? 0 : undefined}
              onKeyDown={(e) => { if (press && (e.key === 'Enter' || e.key === ' ')) { e.preventDefault(); press() } }}>
              <div><div style={{ fontWeight: 500, fontSize: 13 }}>{s.label}</div><div className="muted" style={{ fontSize: 11.5 }}>{s.hint}</div></div>
              <div style={{ minWidth: 0 }}>
                <div className="funnel-bar-wrap">
                  <div className="funnel-bar" style={{ width: `${top ? Math.max(s.count ? 2 : 0, (s.count / top) * 100) : 0}%` }} />
                  <b className="funnel-count num">{formatValue(s.count, 'int')} <span>· {formatValue(s.share, 'pct')}</span></b>
                </div>
                {detailed(s) && s.reasons.length > 0 && <Reasons reasons={s.reasons} />}
              </div>
              <div className="funnel-meta">
                {i > 0 && <span title="من المرحلة السابقة">تحويل <b className="num">{formatValue(1 - (s.dropOff ?? 1), 'pct')}</b></span>}
                {missing > 0 && <span className="funnel-drop num" dir="ltr">−{missing} ({formatValue(s.dropOff, 'pct')})</span>}
                {detailed(s) && i > 0 && s.avgFromStartMs !== null && <span className="muted" title={`متوسط الوقت من البداية، على ${s.timeSample}`}>متوسط {duration(s.avgFromStartMs)}</span>}
              </div>
            </div>
          )
        })}
      </div>
      <Stopped kind={kind} stage={open === null ? null : stages[open]} before={open === null ? null : stages[open - 1]} filters={filters} query={query} onClose={() => setOpen(null)} />
    </>
  )
}

/** Why some did not arrive: the lost in ink, the ones still on their way muted. */
export function Reasons({ reasons }: { reasons: StopReason[] }) {
  return (
    <div className="reasons">
      {reasons.map((r) => <span key={r.key} className={r.lost ? 'lost' : ''}>{r.label} <b className="num">{r.count}</b></span>)}
    </div>
  )
}

type Stage = FunnelStage | FunnelRow

function Stopped({ kind, stage, before, filters, query, onClose }: {
  kind: 'student' | 'word'; stage: Stage | null; before: Stage | null; filters: Filters; query?: FunnelQuery; onClose: () => void
}) {
  const deps = [stage?.key, kind, filterKey(filters), query?.window]
  const students = useAsync(() => (stage && kind === 'student' ? api.stoppedStudents(stage.key, filters, query) : Promise.resolve(null)), deps)
  const words = useAsync(() => (stage && kind === 'word' ? api.stoppedWords(stage.key, filters, query) : Promise.resolve(null)), deps)
  return (
    <Drawer open={!!stage} onClose={onClose} title={`لم يصلوا إلى: ${stage?.label ?? ''}`}>
      <p className="muted" style={{ margin: 0 }}>
        {kind === 'student' ? 'متعلمون وصلوا إلى' : 'كلمات وصلت إلى'} «{before?.label}» ولم تتجاوزها، بالفلاتر نفسها. السبب بجانب كل اسم.
      </p>
      {kind === 'student'
        ? <div className="card flush"><Loader state={students}>{(d) => <UserTable rows={d?.rows ?? []} evidenceLabel="السبب" compact />}</Loader></div>
        : (
          <div className="card flush"><Loader state={words}>{(d) => !d || d.words.length === 0 ? <Empty /> : (
            <div className="table-wrap"><table className="table">
              <thead><tr><th>الكلمة</th><th>المتعلم</th><th>أين تقف</th><th>السبب</th><th>أُضيفت</th></tr></thead>
              <tbody>{d.words.map((w) => (
                <tr key={w.id}><td><div style={{ fontWeight: 500 }}>{w.text}</div><div className="muted" style={{ fontSize: 12 }}>{w.meaning}</div></td>
                  <td><Link to={`/users/${w.userId}`}>{w.userName ?? '—'}</Link></td><td>{skillLabel(w.currentSkill)}</td>
                  <td><span className={`badge ${w.lost ? 'bad' : ''}`}>{w.reasonLabel}</span></td><td className="muted">{formatDate(w.addedAt)}</td></tr>
              ))}</tbody>
            </table></div>
          )}</Loader></div>
        )}
    </Drawer>
  )
}
