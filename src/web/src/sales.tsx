import type { ReactNode } from 'react'
import { useQuery } from '@tanstack/react-query'
import { Link } from 'react-router-dom'
import { api } from './api'

export type Seller = { name: string; email: string }

export function useSeller() {
  return useQuery({ queryKey: ['legal', 'seller'], queryFn: () => api<{ complete: boolean; seller: Seller | null }>('/legal/seller', {}, false) })
}
/** Satış sunucudan açılmadıkça paket, fiyat ve satın alma hiçbir yerde görünmez. */
export const useSalesOpen = () => useSeller().data?.complete === true

export function PlansLink({ className = 'button secondary', children = 'Paketleri incele' }: { className?: string; children?: ReactNode }) {
  return useSalesOpen() ? <Link className={className} to="/paketler">{children}</Link> : null
}
