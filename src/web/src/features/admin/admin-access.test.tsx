import { expect, it } from 'vitest'
import { screen, waitFor } from '@testing-library/react'
import { Route, Routes } from 'react-router-dom'
import { address, mockApi, show } from '../../test-utils'
import { AdminGuard } from './AdminPages'

const pages = <Routes>
  <Route path="/admin" element={<AdminGuard />}><Route path="kullanicilar" element={<p>gizli liste</p>} /></Route>
  <Route path="/panel" element={<p>üye paneli</p>} />
</Routes>

it('normal üyeyi yönetici sayfasından üye paneline gönderir', async () => {
  const calls = mockApi({}, { free: true, plan: false })
  show(pages, '/admin/kullanicilar')
  await screen.findByText('üye paneli')
  expect(address().pathname).toBe('/panel')
  expect(screen.queryByText('gizli liste')).toBeNull()
  expect(calls.some(c => c.path.startsWith('/admin'))).toBe(false)
})
it('yöneticiyi içeri alır', async () => {
  mockApi({}, { roles: ['Admin'] })
  show(pages, '/admin/kullanicilar')
  await waitFor(() => expect(screen.getByText('gizli liste')).toBeTruthy())
})
