import {
  Activity, AlertOctagon, Bell, FlaskConical, Gavel, LayoutDashboard, LogOut, Menu, MessageSquareText, Moon, Repeat,
  Bot, ChartNoAxesCombined, Filter, Settings, Sun, Target, Trophy, Users, GraduationCap,
} from 'lucide-react'
import { useEffect, useState } from 'react'
import { NavLink, Outlet, useLocation } from 'react-router-dom'
import { api, isMock } from '../api'
import { today } from '../lib/product'
import { useAuth } from '../auth/AuthContext'
import { FilterBar } from './FilterBar'
import { initials } from './UserTable'

const NAV = [
  { to: '/', label: 'نظرة عامة', icon: LayoutDashboard, end: true },
  { to: '/funnel', label: 'قمع التعلم', icon: Filter },
  { to: '/users', label: 'المستخدمون', icon: Users },
  { to: '/learning', label: 'التعلم والمهارات', icon: GraduationCap },
  { to: '/difficulty', label: 'صعوبة المهارات', icon: ChartNoAxesCombined },
  { to: '/missions', label: 'المهمة اليومية', icon: Target },
  { to: '/rewards', label: 'المكافآت والإنجازات', icon: Trophy },
  { to: '/behavior', label: 'سلوك المستخدم وUX', icon: Activity },
  { to: '/retention', label: 'Retention', icon: Repeat },
  { to: '/notifications', label: 'الإشعارات', icon: Bell },
  { to: '/problems', label: 'المشكلات والتحليل', icon: AlertOctagon },
  { to: '/feedback', label: 'Feedback', icon: MessageSquareText },
  { to: '/ai', label: 'WordOS AI', icon: Bot },
  { to: '/decisions', label: 'سجل القرارات', icon: Gavel },
  { to: '/changes', label: 'التجارب والتغييرات', icon: FlaskConical },
  { to: '/settings', label: 'إعدادات النظام', icon: Settings },
]

// Pages that are about one thing, not a population: global filters would
// change nothing there, so they are not shown. Decisions and changes carry
// their own population and windows.
const NO_FILTERS = [/^\/feedback/, /^\/inquiry/, /^\/ai/, /^\/settings/, /^\/users\/[^/]+/, /^\/decisions/, /^\/changes/]
const NO_SEARCH = ['/feedback', '/inquiry', '/ai', '/settings', '/decisions', '/changes']

function useTheme() {
  const [theme, setTheme] = useState<string | null>(() => {
    try { return localStorage.getItem('wordos.admin.theme') } catch { return null }
  })
  useEffect(() => {
    if (theme) document.documentElement.dataset.theme = theme
    else delete document.documentElement.dataset.theme
    try { if (theme) localStorage.setItem('wordos.admin.theme', theme); else localStorage.removeItem('wordos.admin.theme') } catch { /* ignore */ }
  }, [theme])
  const dark = theme ? theme === 'dark' : window.matchMedia('(prefers-color-scheme: dark)').matches
  return { dark, toggle: () => setTheme(dark ? 'light' : 'dark') }
}

export function Layout() {
  const { meta, signOut } = useAuth()
  const location = useLocation()
  const [open, setOpen] = useState(false)
  const { dark, toggle } = useTheme()
  const showFilters = !NO_FILTERS.some((r) => r.test(location.pathname))

  useEffect(() => setOpen(false), [location.pathname])

  // What is waiting on a person: decisions past their review date (the log
  // measures them on the way), and investigations whose follow-up date has
  // come. Nothing here runs by itself — this is where the dates surface.
  const [waiting, setWaiting] = useState<Record<string, number>>({})
  useEffect(() => {
    let live = true
    Promise.all([api.decisions({}), api.inquiries()])
      .then(([d, i]) => {
        if (!live) return
        const now = today()
        setWaiting({
          '/decisions': d.counts.due,
          '/ai': i.items.filter((x) => x.followUpOn && x.followUpOn <= now).length,
        })
      })
      .catch(() => { /* a badge is a convenience; the pages say the same */ })
    return () => { live = false }
  }, [location.pathname])

  return (
    <div className="shell">
      <aside id="admin-navigation" className={`sidebar ${open ? 'open' : ''}`} aria-label="التنقل">
        <div className="brand">
          <div className="brand-mark">W</div>
          <div>
            <div className="brand-title">WordOS Admin</div>
            <div className="brand-sub">Product Intelligence &amp; Learning Analytics</div>
          </div>
        </div>
        {NAV.map(({ to, label, icon: Icon, end }) => (
          <NavLink key={to} to={to + (showFilters && location.search && !NO_SEARCH.includes(to) ? location.search : '')}
            end={end} className={({ isActive }) => `nav-item ${isActive ? 'active' : ''}`}>
            <Icon />{label}
            {waiting[to] ? <span className="badge warn" style={{ marginInlineStart: 'auto' }} title="بانتظار المراجعة">{waiting[to]}</span> : null}
          </NavLink>
        ))}
        <div className="sidebar-foot">
          <button className="nav-item" style={{ border: 0, background: 'none', cursor: 'pointer' }} onClick={toggle}>
            {dark ? <Sun /> : <Moon />}{dark ? 'الوضع الفاتح' : 'الوضع الداكن'}
          </button>
          <div className="me">
            <span className="avatar">{initials(meta?.me.name ?? '?')}</span>
            <div style={{ minWidth: 0, flex: 1 }}>
              <div style={{ fontWeight: 500, fontSize: 13 }}>{meta?.me.name}</div>
              <div className="muted" style={{ fontSize: 11.5 }}>{meta?.me.role === 'OWNER' ? 'المالك' : 'محلل'}</div>
            </div>
            <button className="btn ghost sm" onClick={signOut} title="تسجيل الخروج" aria-label="تسجيل الخروج"><LogOut /></button>
          </div>
        </div>
      </aside>
      {open && <div className="overlay" style={{ zIndex: 55 }} onClick={() => setOpen(false)} />}
      <div className="main">
        {isMock && <div className="mock-banner">بيانات تجريبية — هذا الوضع لا يتصل بقاعدة البيانات (VITE_ADMIN_MOCK=true).</div>}
        <header className="topbar">
          <button className="btn ghost sm menu-btn" onClick={() => setOpen(!open)} aria-label="القائمة"
            aria-expanded={open} aria-controls="admin-navigation"><Menu /></button>
          {showFilters ? <FilterBar /> : <div style={{ flex: 1 }} />}
        </header>
        <main className="content">
          <Outlet />
        </main>
      </div>
    </div>
  )
}
