import { useEffect, useState } from 'react'
import { useAuth } from '../hooks/useAuth'
import type { AppUser } from '../api'
import { getUsers, createUser, changePassword, changeRole } from '../api'
import { useT } from '../i18n'

export default function AdminUsers() {
  const { user: me } = useAuth()
  const t = useT()
  const [users, setUsers] = useState<AppUser[]>([])
  const [showForm, setShowForm] = useState(false)
  const [form, setForm] = useState({ username: '', password: '', isAdmin: false })
  const [pwdEdit, setPwdEdit] = useState<{ id: number; value: string } | null>(null)
  const [error, setError] = useState('')

  useEffect(() => {
    getUsers().then(r => setUsers(r.data)).catch(() => {})
  }, [])

  const handleCreate = async (e: React.FormEvent) => {
    e.preventDefault()
    setError('')
    try {
      const { data } = await createUser(form.username, form.password, form.isAdmin)
      setUsers(prev => [...prev, data])
      setShowForm(false)
      setForm({ username: '', password: '', isAdmin: false })
    } catch (err: unknown) {
      setError((err as { response?: { data?: { message?: string } } })?.response?.data?.message ?? t('common.unknownError'))
    }
  }

  const handlePasswordChange = async (id: number) => {
    if (!pwdEdit || pwdEdit.id !== id) return
    await changePassword(id, pwdEdit.value)
    setPwdEdit(null)
  }

  const handleRoleToggle = async (u: AppUser) => {
    if (u.id === me?.id) return // don't demote yourself
    await changeRole(u.id, !u.isAdmin)
    setUsers(prev => prev.map(x => x.id === u.id ? { ...x, isAdmin: !x.isAdmin } : x))
  }

  return (
    <>
      <div className="page-header">
        <h2>{t('users.title')}</h2>
        <button onClick={() => setShowForm(v => !v)}>+ {t('users.newUser')}</button>
      </div>

      {showForm && (
        <form className="card" onSubmit={handleCreate}>
          <h2>{t('users.newUser')}</h2>
          <label>{t('login.username')}<input value={form.username} onChange={e => setForm(f => ({ ...f, username: e.target.value }))} required /></label>
          <label>{t('login.password')}<input type="password" value={form.password} onChange={e => setForm(f => ({ ...f, password: e.target.value }))} required /></label>
          <label className="checkbox-label">
            <input type="checkbox" checked={form.isAdmin} onChange={e => setForm(f => ({ ...f, isAdmin: e.target.checked }))} />
            {t('users.admin')}
          </label>
          {error && <p className="error-msg">{error}</p>}
          <div className="actions">
            <button type="submit">{t('dashboard.create')}</button>
            <button type="button" onClick={() => setShowForm(false)}>{t('common.cancel')}</button>
          </div>
        </form>
      )}

      <div className="users-table">
        <table>
          <thead>
            <tr><th>{t('login.username')}</th><th>{t('users.role')}</th><th>{t('login.password')}</th><th>{t('users.actions')}</th></tr>
          </thead>
          <tbody>
            {users.map(u => (
              <tr key={u.id}>
                <td>{u.username} {u.id === me?.id && <span className="badge">({t('users.you')})</span>}</td>
                <td>
                  <button
                    className={`role-badge ${u.isAdmin ? 'admin' : 'user'}`}
                    onClick={() => handleRoleToggle(u)}
                    disabled={u.id === me?.id}
                    title={u.id === me?.id ? t('users.ownRole') : t('users.toggleRole')}
                  >
                    {u.isAdmin ? t('users.admin') : t('users.user')}
                  </button>
                </td>
                <td>
                  {pwdEdit?.id === u.id ? (
                    <span className="pwd-edit">
                      <input
                        type="password"
                        placeholder={t('users.newPassword')}
                        value={pwdEdit.value}
                        onChange={e => setPwdEdit({ id: u.id, value: e.target.value })}
                        autoFocus
                      />
                      <button onClick={() => handlePasswordChange(u.id)}>{t('common.save')}</button>
                      <button onClick={() => setPwdEdit(null)}>{t('common.cancel')}</button>
                    </span>
                  ) : (
                    <button onClick={() => setPwdEdit({ id: u.id, value: '' })}>{t('users.changePassword')}</button>
                  )}
                </td>
                <td>—</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </>
  )
}
