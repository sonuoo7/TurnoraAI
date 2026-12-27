import { useRef, useState, type FormEvent } from 'react'
import { CatalogSession } from '../services/catalogSession'
import { CatalogWorkspace, type Workspace } from '../components/CatalogWorkspace'
import { Brand, Field, Icon, Notice, SkipLink } from '../components/Interface'
import { VisitPreview } from '../components/VisitPreview'

import { PendingIcon } from '../components/Motion'

export function CatalogPage() {
  const [workspace, setWorkspace] = useState<Workspace>()
  const [busy, setBusy] = useState(false)
  const [feedback, setFeedback] = useState('')
  const [invalid, setInvalid] = useState<Record<string, string>>({})
  const sending = useRef(false)
  async function signIn(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (sending.current) return
    const form = event.currentTarget
    const fields = new FormData(form)
    const business = String(fields.get('business')).trim()
    const email = String(fields.get('email')).trim()
    const password = String(fields.get('password'))
    const errors: Record<string, string> = {}
    if (!/^[\da-f]{8}(?:-[\da-f]{4}){3}-[\da-f]{12}$/i.test(business))
      errors.business = 'Enter the full business UUID supplied by your business.'
    if (!email || !(form.elements.namedItem('email') as HTMLInputElement).validity.valid)
      errors.email = 'Enter a valid email address.'
    if (!password) errors.password = 'Enter your password.'
    setInvalid(errors)
    setFeedback('')
    if (Object.keys(errors).length) {
      ;(form.elements.namedItem(Object.keys(errors)[0]) as HTMLElement)?.focus()
      return
    }
    sending.current = true
    setBusy(true)
    let session: CatalogSession | undefined
    try {
      session = await CatalogSession.login(email, password, business, () => {
        setWorkspace(undefined)
        setFeedback('Please sign in again.')
      })
      const [profile, tenant, catalog] = await Promise.all([
        session.profile(),
        session.business(),
        session.list(),
      ])
      setWorkspace({ session, profile, business: tenant, offerings: catalog.items })
      form.reset()
    } catch (e) {
      if (session) await session.logout().catch(() => {})
      setFeedback(e instanceof Error ? e.message : 'Could not reach Turnora.')
    } finally {
      sending.current = false
      setBusy(false)
    }
  }
  async function signOut() {
    setBusy(true)
    try {
      await workspace?.session.logout()
      setFeedback('Signed out.')
    } catch {
      setFeedback('Signed out on this device. Server logout could not be confirmed.')
    } finally {
      setWorkspace(undefined)
      setBusy(false)
    }
  }
  if (workspace)
    return (
      <CatalogWorkspace
        workspace={workspace}
        busy={busy}
        signOut={signOut}
        onCreated={(item) =>
          setWorkspace((w) =>
            w && w.session === workspace.session
              ? {
                  ...w,
                  offerings: [...w.offerings.filter((o) => o.offeringId !== item.offeringId), item].sort(
                    (a, b) => a.name.localeCompare(b.name),
                  ),
                }
              : w,
          )
        }
      />
    )
  return (
    <div className="access">
      <SkipLink />
      <header className="public-head">
        <Brand />
        <a className="back" href="/">
          <Icon name="back" /> Visit guide
        </a>
      </header>
      <main id="content" className="access-layout">
        <div className="signin">
          <p className="kicker">
            <span className="rule" /> Workspace access
          </p>
          <h1>Welcome back.</h1>
          <p className="muted">Sign in to your business’s service catalog.</p>
          <form onSubmit={signIn} noValidate aria-busy={busy}>
            <Field label="Business ID" error={invalid.business} hint="Use the ID provided by your business.">
              {(attrs) => (
                <input
                  {...attrs}
                  name="business"
                  placeholder="Business UUID"
                  required
                  autoCapitalize="none"
                  spellCheck={false}
                />
              )}
            </Field>
            <Field label="Email" error={invalid.email}>
              {(attrs) => (
                <input
                  {...attrs}
                  type="email"
                  name="email"
                  placeholder="you@business.com"
                  autoComplete="username"
                  required
                />
              )}
            </Field>
            <Field label="Password" error={invalid.password}>
              {(attrs) => (
                <input {...attrs} type="password" name="password" autoComplete="current-password" required />
              )}
            </Field>
            {feedback && <Notice error={feedback !== 'Signed out.'}>{feedback}</Notice>}
            <button className="btn primary wide" disabled={busy}>
              {busy ? 'Signing in…' : 'Sign in'} {busy ? <PendingIcon /> : <Icon name="arrow" />}
            </button>
          </form>
        </div>
        <aside className={busy ? "access-art loading-preview" : "access-art"}>
          <VisitPreview />
          <div>
            <Icon name="book" />
            <h2>Your service directory.</h2>
            <p>Services, durations and preparation notes in one place.</p>
          </div>
        </aside>
      </main>
    </div>
  )
}
