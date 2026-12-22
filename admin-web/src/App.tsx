import { Navigate, Route, Routes } from 'react-router-dom'
import { useAuth } from './auth/AuthContext'
import { LoginPage } from './auth/LoginPage'
import { Layout } from './components/Layout'
import { PageSkeleton } from './components/ui'
import { AiPage } from './pages/AiPage'
import { BehaviorPage, FrictionPage } from './pages/BehaviorPage'
import { ChangesPage } from './pages/ChangesPage'
import { DecisionsPage } from './pages/DecisionsPage'
import { FeedbackPage } from './pages/FeedbackPage'
import { FunnelPage } from './pages/FunnelPage'
import { InquiryPage } from './pages/InquiryPage'
import { DifficultyPage } from './pages/DifficultyPage'
import { LearningPage } from './pages/LearningPage'
import { MissionsPage } from './pages/MissionsPage'
import { NotificationsPage } from './pages/NotificationsPage'
import { OverviewPage } from './pages/OverviewPage'
import { ProblemsPage } from './pages/ProblemsPage'
import { RetentionPage } from './pages/RetentionPage'
import { RewardsPage } from './pages/RewardsPage'
import { SettingsPage } from './pages/SettingsPage'
import { SkillDetailPage } from './pages/SkillDetailPage'
import { User360Page } from './pages/User360Page'
import { UsersPage } from './pages/UsersPage'

/**
 * Fifteen sections, each with its drill-downs beneath it:
 * Overview → Analysis → Investigation → User → Event, and then
 * Decide → Implement → Measure (ADR-132).
 */
export default function App() {
  const { meta, ready } = useAuth()
  if (!ready) return <div className="content"><PageSkeleton /></div>
  if (!meta) return <LoginPage />

  return (
    <Routes>
      <Route element={<Layout />}>
        <Route index element={<OverviewPage />} />
        <Route path="funnel" element={<FunnelPage />} />
        <Route path="users" element={<UsersPage />} />
        <Route path="users/:id" element={<User360Page />} />
        <Route path="difficulty" element={<DifficultyPage />} />
        <Route path="learning" element={<LearningPage />} />
        <Route path="learning/:skill" element={<SkillDetailPage />} />
        <Route path="missions" element={<MissionsPage />} />
        <Route path="rewards" element={<RewardsPage />} />
        <Route path="behavior" element={<BehaviorPage />} />
        <Route path="behavior/friction/:key" element={<FrictionPage />} />
        <Route path="retention" element={<RetentionPage />} />
        <Route path="notifications" element={<NotificationsPage />} />
        <Route path="problems" element={<ProblemsPage />} />
        <Route path="feedback" element={<FeedbackPage />} />
        <Route path="ai" element={<AiPage />} />
        <Route path="ai/:id" element={<AiPage />} />
        {/* The section-first investigator is replaced by WordOS AI (ADR-133);
            saved investigations still open by their link. */}
        <Route path="inquiry" element={<Navigate to="/ai" replace />} />
        <Route path="inquiry/:id" element={<InquiryPage />} />
        <Route path="decisions" element={<DecisionsPage />} />
        <Route path="decisions/:id" element={<DecisionsPage />} />
        <Route path="changes" element={<ChangesPage />} />
        <Route path="changes/:id" element={<ChangesPage />} />
        <Route path="settings" element={<SettingsPage />} />
        <Route path="*" element={<Navigate to="/" replace />} />
      </Route>
    </Routes>
  )
}
