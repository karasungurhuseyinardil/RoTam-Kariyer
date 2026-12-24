export const educationNames: Record<string, string> = {
  Secondary: 'Ortaöğretim', Associate: 'Ön lisans', Bachelor: 'Lisans', Graduate: 'Lisansüstü',
}
export function dateText(value?: string | null) {
  if (!value || !Number.isFinite(Date.parse(value))) return 'Belirtilmedi'
  return new Intl.DateTimeFormat('tr-TR', { dateStyle: 'medium', timeZone: 'Europe/Istanbul' }).format(new Date(value))
}
