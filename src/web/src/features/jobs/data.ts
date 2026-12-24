import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api } from '../../api'
import { useJobAccess, useMembership } from '../../auth'
import type { Criteria } from './filters'

export type JobSummary = {
  id: string; title: string; source: string; originalUrl: string; lastVerifiedAt: string
  company?: string; companyLogoUrl?: string | null; isVerified?: boolean; institution?: string; location?: string; city?: string; workModel?: string
  employmentType?: string; seniority?: string | null; salaryRange?: string | null; requiredSkills?: string[]; sourceCount?: number
  publishedAt?: string; applicationDeadline?: string | null; educationLevel?: string | null; quota?: number | null; startDate?: string
}
export type JobPage = { items: JobSummary[]; total: number; page: number; size: number }
export type Overview = {
  activeJobs: number; turkeyJobs: number; newToday: number; publicJobs: number
  categories: { code: string; name: string; count: number }[]
  companies: { name: string; logoUrl: string | null; count: number }[]
  sources: { code: string; name: string; count: number }[]
  popularSearches: string[]
}
export type EmailFrequency = 'None' | 'Weekly' | 'Daily' | 'Instant'
export const frequencyNames: Record<EmailFrequency, string> = { None: 'E-posta gönderme', Weekly: 'Haftalık özet', Daily: 'Günlük özet', Instant: 'Anlık' }
export type SavedSearch = { id: string; name: string; criteria: Criteria; emailFrequency: EmailFrequency; createdAt: string; lastCheckedAt: string }
export type SavedSearchList = { items: SavedSearch[]; limit: number | null; frequencies: EmailFrequency[] }

export const useOverview = () => useQuery({ queryKey: ['job-overview'], queryFn: () => api<Overview>('/jobs/overview'), staleTime: 300_000 })

export function useFeature(code: string) {
  const { account } = useMembership()
  return !!account && (account.roles.includes('Admin') || account.features.includes(code))
}
export function useSavedSearches(enabled: boolean) {
  return useQuery({ queryKey: ['saved-searches'], queryFn: () => api<SavedSearchList>('/me/saved-searches'), enabled, retry: false })
}

type SavedJob = { id: string; kind: 'Private' | 'Public'; jobId: string }
/** Favori durumu tek listeden okunur; kartlar ayrı istek atmaz. */
export function useFavourites() {
  const { canView } = useJobAccess()
  const client = useQueryClient()
  const list = useQuery({ queryKey: ['saved-jobs'], queryFn: () => api<SavedJob[]>('/me/saved-jobs'), enabled: canView, retry: false })
  const find = (jobId: string) => list.data?.find(s => s.jobId === jobId)
  const toggle = useMutation({
    mutationFn: ({ jobId, kind }: { jobId: string; kind: 'Private' | 'Public' }) => {
      const saved = find(jobId)
      return saved ? api('/me/saved-jobs/' + saved.id, { method: 'DELETE' }) : api('/me/saved-jobs', { method: 'POST', body: JSON.stringify({ kind, jobId }) })
    },
    onSettled: () => client.invalidateQueries({ queryKey: ['saved-jobs'] }),
  })
  return { ready: list.isSuccess, isSaved: (jobId: string) => !!find(jobId), toggle }
}
