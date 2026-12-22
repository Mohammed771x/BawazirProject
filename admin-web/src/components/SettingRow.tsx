import type { ReactNode } from 'react'

/** One setting: what it is, what it does, and its control. */
export function SettingRow({ label, hint, children }: { label: string; hint?: string; children: ReactNode }) {
  return (
    <div className="row between" style={{ gap: 12, flexWrap: 'wrap' }}>
      <div style={{ minWidth: 0 }}><div style={{ fontSize: 13.5 }}>{label}</div>{hint && <div className="muted" style={{ fontSize: 12 }}>{hint}</div>}</div>
      {children}
    </div>
  )
}
