import { useEffect, type ReactNode } from 'react'
import { createRoot } from 'react-dom/client'
import { BrowserRouter, Navigate, Route, Routes, useLocation } from 'react-router-dom'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { ApiError } from './api'
import { AuthProvider, useAuth } from './auth'
import { Header, Footer } from './components'
import { Home, NotFound, Pricing, SalesOnly } from './public-pages'
import { AuthPage, VerifyEmail } from './auth-pages'
import { Dashboard, MemberLayout, ProfilePage, SubscriptionPage } from './member-pages'
import { LegalPage, SalesContractPage } from './legal-pages'
import { CheckoutPage } from './features/billing/CheckoutPage'
import { JobDiscover, JobDetailPage } from './job-pages'
import { SubmitJobPage } from './submit-job-page'
import { KpssPage } from './kpss-page'
import { CvPage, MatchesPage, ChatPage } from './intelligence-pages'
import { WhatsAppPage, NotificationsPage } from './communication-pages'
import { SavedJobsPage, ApplicationsPage, CareerToolsPage } from './features/tracking/TrackingPages'
import { FeaturesPage, BillingHistoryPage, AccountSettingsPage } from './features/billing/BillingAndAccountPages'
import { AdminGuard, AdminDashboardPage, AdminUsersPage, AdminPlansPage, AdminJobsPage, AdminConfigAndLogsPage } from './features/admin/AdminPages'
import { JobCategoriesPage, JobCompaniesPage, JobDuplicatesPage, JobErrorsPage, JobIntegrationsPage, JobListingsPage, JobSourcesPage, JobStatsPage, JobSyncHistoryPage } from './features/admin/AdminJobPages'
import { EmailPreferencePage, SavedSearchesPage } from './features/jobs/SavedSearches'
import './styles.css'

const query = new QueryClient({
  defaultOptions: {
    queries: {
      staleTime: 30_000,
      refetchOnWindowFocus: false,
      retry: (count, error) => count < 2 && error instanceof ApiError && [0, 502, 503, 504].includes(error.status),
      retryDelay: 2500,
    },
  },
})
function ScrollToLocation() {
  const { pathname, hash } = useLocation()
  useEffect(() => {
    if (hash) requestAnimationFrame(() => document.getElementById(hash.slice(1))?.scrollIntoView({ behavior: 'smooth' }))
    else window.scrollTo(0, 0)
  }, [pathname, hash])
  return null
}
function Protected({ children }: { children: ReactNode }) {
  const { state } = useAuth()
  if (state === 'loading') return <div className="container page-wrap"><div className="skeleton" /></div>
  return state === 'member' ? children : <Navigate to="/giris" replace />
}
function Site() {
  const location = useLocation()
  const member = location.pathname.startsWith('/panel') || location.pathname.startsWith('/admin')
  return <>
    <ScrollToLocation />
    {!member && <Header />}
    <Routes>
      <Route path="/" element={<Home />} />
      <Route path="/ozellikler" element={<FeaturesPage />} />
      <Route path="/paketler" element={<SalesOnly><Pricing /></SalesOnly>} />
      <Route path="/ilanlar" element={<JobDiscover />} />
      <Route path="/ilanlar/:kind/:id" element={<JobDetailPage />} />
      <Route path="/ilan-ver" element={<SubmitJobPage />} />
      <Route path="/giris" element={<AuthPage key="login" mode="login" />} />
      <Route path="/kayit" element={<AuthPage key="register" mode="register" />} />
      <Route path="/sifremi-unuttum" element={<AuthPage key="forgot" mode="forgot" />} />
      <Route path="/reset-password" element={<AuthPage key="reset" mode="reset" />} />
      <Route path="/e-posta-tercihi" element={<EmailPreferencePage />} />
      <Route path="/email-verify" element={<VerifyEmail />} />
      <Route path="/kullanim-kosullari" element={<LegalPage kind="terms" />} />
      <Route path="/gizlilik" element={<LegalPage kind="privacy" />} />
      <Route path="/kvkk" element={<LegalPage kind="kvkk" />} />
      <Route path="/iade" element={<SalesOnly><LegalPage kind="refund" /></SalesOnly>} />
      <Route path="/mesafeli-satis" element={<SalesOnly><SalesContractPage /></SalesOnly>} />
      <Route path="/satin-al/:priceId" element={<SalesOnly><Protected><CheckoutPage /></Protected></SalesOnly>} />
      <Route path="/panel" element={<Protected><MemberLayout /></Protected>}>
        <Route index element={<Dashboard />} />
        <Route path="profil" element={<ProfilePage />} />
        <Route path="abonelik" element={<SubscriptionPage />} />
        <Route path="faturalar" element={<BillingHistoryPage />} />
        <Route path="kpss" element={<KpssPage />} />
        <Route path="cv" element={<CvPage />} />
        <Route path="eslesmeler" element={<MatchesPage />} />
        <Route path="kayitli-ilanlar" element={<SavedJobsPage />} />
        <Route path="kayitli-aramalar" element={<SavedSearchesPage />} />
        <Route path="basvurular" element={<ApplicationsPage />} />
        <Route path="gelisim" element={<CareerToolsPage />} />
        <Route path="ai" element={<ChatPage />} />
        <Route path="whatsapp" element={<WhatsAppPage />} />
        <Route path="bildirimler" element={<NotificationsPage />} />
        <Route path="ayarlar" element={<AccountSettingsPage />} />
      </Route>
      <Route path="/admin" element={<Protected><AdminGuard /></Protected>}>
        <Route index element={<AdminDashboardPage />} />
        <Route path="kullanicilar" element={<AdminUsersPage />} />
        <Route path="paketler" element={<AdminPlansPage />} />
        <Route path="ilanlar" element={<AdminJobsPage />} />
        <Route path="is-ilanlari">
          <Route index element={<Navigate to="ilanlar" replace />} />
          <Route path="ilanlar" element={<JobListingsPage />} />
          <Route path="kaynaklar" element={<JobSourcesPage />} />
          <Route path="gecmis" element={<JobSyncHistoryPage />} />
          <Route path="entegrasyonlar" element={<JobIntegrationsPage />} />
          <Route path="duplicate" element={<JobDuplicatesPage />} />
          <Route path="sirketler" element={<JobCompaniesPage />} />
          <Route path="kategoriler" element={<JobCategoriesPage />} />
          <Route path="hatalar" element={<JobErrorsPage />} />
          <Route path="istatistikler" element={<JobStatsPage />} />
        </Route>
        <Route path="yapilandirma" element={<AdminConfigAndLogsPage />} />
      </Route>
      <Route path="*" element={<NotFound />} />
    </Routes>
    {!member && <Footer />}
  </>
}
createRoot(document.getElementById('root')!).render(
  <QueryClientProvider client={query}><BrowserRouter><AuthProvider><Site /></AuthProvider></BrowserRouter></QueryClientProvider>,
)
