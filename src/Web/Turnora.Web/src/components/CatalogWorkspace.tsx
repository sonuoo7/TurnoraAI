import { useEffect, useRef, useState, type FormEvent } from 'react'
import { Brand, Icon, Field, Notice, SkipLink } from './Interface'
import { CatalogSession, type Business, type Offering, type Profile } from '../services/catalogSession'

import { AnimatedNumber, PendingIcon } from './Motion'

import { OperatorBoard } from './QueueFlow'
import { VisitIntake } from './VisitIntake'

export type Workspace = {
  session: CatalogSession
  profile: Profile
  business: Business
  offerings: Offering[]
}
type View = 'catalog' | 'create' | 'intake' | 'queue' | Offering
const message = (e: unknown) => (e instanceof Error ? e.message : 'Could not reach Turnora.')

function OfferingForm({
  session,
  onCreated,
  onCancel,
}: {
  session: CatalogSession
  onCreated: (item: Offering) => void
  onCancel: () => void
}) {
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [invalid, setInvalid] = useState<Record<string, string>>({})
  const sending = useRef(false)
  const discard = useRef<HTMLDialogElement>(null)
  const dirty = useRef(false)
  const attempt = useRef<{ body: string; key: string } | null>(null)
  async function create(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (sending.current) return
    const form = event.currentTarget
    const fields = new FormData(form)
    const input = {
      name: String(fields.get('name')).trim(),
      durationMinutes: Number(fields.get('minutes')),
      checklist: String(fields.get('checklist'))
        .split(/\r?\n/)
        .map((s) => s.trim())
        .filter(Boolean),
    }
    const errors: Record<string, string> = {}
    if (!input.name || input.name.length > 80) errors.name = 'Enter a service name of 1–80 characters.'
    if (!Number.isInteger(input.durationMinutes) || input.durationMinutes < 1 || input.durationMinutes > 240)
      errors.minutes = 'Enter a whole number between 1 and 240.'
    if (input.checklist.length > 12 || input.checklist.some((text) => text.length > 160))
      errors.checklist = 'Use up to 12 items of 160 characters each.'
    setInvalid(errors)
    if (Object.keys(errors).length) {
      ;(form.elements.namedItem(Object.keys(errors)[0]) as HTMLElement)?.focus()
      return
    }
    const body = JSON.stringify(input)
    const key = attempt.current?.body === body ? attempt.current.key : crypto.randomUUID()
    attempt.current = { body, key }
    sending.current = true
    setBusy(true)
    setError('')
    try {
      onCreated(await session.create(input, key))
    } catch (e) {
      setError(message(e))
    } finally {
      sending.current = false
      setBusy(false)
    }
  }
  return (
    <form onChange={() => { dirty.current = true }} onSubmit={create} noValidate className="panel editor" aria-busy={busy}>
      <div className="section-title">
        <Icon name="edit" />
        <h2>Service information</h2>
      </div>
      <Field label="Service name" error={invalid.name}>
        {(attrs) => <input {...attrs} name="name" required maxLength={80} />}
      </Field>
      <Field
        label="Duration in minutes"
        error={invalid.minutes}
        hint="Expected time at the counter, from 1 to 240 minutes."
      >
        {(attrs) => <input {...attrs} name="minutes" required type="number" min="1" max="240" />}
      </Field>
      <div className="divider" />
      <Field
        label="Preparation checklist"
        error={invalid.checklist}
        hint="Optional. Enter one item per line, up to 12 items of 160 characters each."
      >
        {(attrs) => <textarea {...attrs} name="checklist" rows={4} />}
      </Field>
      {error && <Notice error>{error}</Notice>}
      <div className="form-footer">
        <button type="button" className="btn outline" onClick={() => dirty.current ? discard.current?.showModal() : onCancel()} disabled={busy}>
          Cancel
        </button>
        <button className="btn primary" disabled={busy}>
          {busy ? 'Saving…' : 'Add service'} {busy ? <PendingIcon /> : <Icon name="check" />}
        </button>
      </div>
      <dialog className="discard-dialog" ref={discard} aria-labelledby="discard-title">
        <h2 id="discard-title">Discard this service?</h2>
        <p>Your changes have not been saved.</p>
        <div className="form-footer">
          <button type="button" className="btn outline" autoFocus onClick={() => discard.current?.close()}>Keep editing</button>
          <button type="button" className="btn primary" onClick={onCancel}>Discard changes</button>
        </div>
      </dialog>
    </form>
  )
}

export function CatalogWorkspace({
  workspace,
  onCreated,
  signOut,
  busy,
}: {
  workspace: Workspace
  onCreated: (o: Offering) => void
  signOut: () => void
  busy: boolean
}) {
  const [selectedService, setSelectedService] = useState('')
  const [view, setView] = useState<View>('catalog')
  const [collapsed, setCollapsed] = useState(false)
  const [sort, setSort] = useState('name')
  const [query, setQuery] = useState('')
  const [success, setSuccess] = useState('')
  const heading = useRef<HTMLHeadingElement>(null)
  const { profile, business, offerings } = workspace
  const owner = profile.role === 'Owner'
  const filtered = offerings.filter((o) =>
    o.name.toLocaleLowerCase().includes(query.trim().toLocaleLowerCase()),
  )
  if (sort === 'duration') filtered.sort((a, b) => a.durationMinutes - b.durationMinutes)
  const intakeTitle = profile.role === 'Customer' ? 'My visit' : 'Walk-in intake'
  const title = view === 'queue' ? 'Queue board' : view === 'intake' ? intakeTitle : view === 'catalog' ? 'Service catalog' : view === 'create' ? 'New service' : view.name
  const nav = (next: View, startWith = '') => {
    setSelectedService(startWith)
    setView(next)
    setSuccess('')
    setQuery('')
  }
  useEffect(() => {
    heading.current?.focus({ preventScroll: true })
    window.scrollTo(0, 0)
  }, [view])
  return (
    <div className={collapsed ? "workspace compact" : "workspace"}>
      <SkipLink />
      <aside className="sidebar">
        <Brand />
        <div className="side-label">Workspace</div>
        <nav id="workspace-nav" aria-label="Workspace navigation">
          <button aria-label="Catalog" title="Catalog" aria-current={(view === 'catalog' || typeof view === 'object') ? 'page' : undefined} onClick={() => nav('catalog')}>
            <Icon name="grid" /> <span>Catalog</span>
          </button>
          {owner && (
            <button aria-label="New service" title="New service" aria-current={view === 'create' ? 'page' : undefined} onClick={() => nav('create')}>
              <Icon name="plus" /> <span>New service</span>
            </button>
          )}
          <button aria-label={intakeTitle} title={intakeTitle} aria-current={view === 'intake' ? 'page' : undefined} onClick={() => nav('intake')}>
            <Icon name="clock" /> <span>{intakeTitle}</span>
          </button>
          {profile.role !== 'Customer' && <button aria-label="Queue board" title="Queue board" aria-current={view === 'queue' ? 'page' : undefined} onClick={() => nav('queue')}>
            <Icon name="layers" /> <span>Queue board</span>
          </button>}
        </nav>
        <div className="side-foot">
          <Icon name="building" />
          <div>
            <small>Business profile</small>
            <strong>{business.displayName}</strong>
          </div>
        </div>
      </aside>
      <div className="work-main">
        <header className="work-head">
          <span>
            <button className="toggle-nav" aria-controls="workspace-nav" aria-expanded={!collapsed} aria-label={collapsed ? "Expand sidebar" : "Collapse sidebar"} onClick={() => setCollapsed(!collapsed)}><Icon name="back" /></button>
            <Icon name="building" />
            {business.displayName}
          </span>
          <div>
            <span className="role">{profile.role}</span>
            <button onClick={signOut} disabled={busy} className="signout">
              <Icon name="exit" /> Sign out
            </button>
          </div>
        </header>
        <main key={typeof view === "object" ? view.offeringId : view} id="content" className="work-body">
          {view !== 'catalog' && (
            <button className="back" onClick={() => nav('catalog')}>
              <Icon name="back" /> Back to catalog
            </button>
          )}
          <div className={'page-title ' + (view === 'catalog' ? 'catalog-title' : '')}>
            <div>
              <p className="kicker">
                {view === 'catalog'
                  ? owner
                    ? 'Owner workspace'
                    : 'Service directory'
                  : view === 'create'
                    ? 'Catalog editor'
                    : view === 'queue' ? 'Counter operations' : view === 'intake' ? 'Counter arrivals' : 'Service details'}
              </p>
              <h1 ref={heading} tabIndex={-1}>
                {title}
              </h1>
              {view === 'catalog' && (
                <p>
                  {owner
                    ? 'Manage the services and preparation notes your customers see.'
                    : 'Explore services and get ready for your visit.'}
                </p>
              )}
              {view === 'create' && <p>Add a service and let customers know how to prepare.</p>}
            </div>
            {view === 'catalog' && owner && (
              <button className="btn primary" onClick={() => nav('create')}>
                <Icon name="plus" /> Create offering
              </button>
            )}
          </div>
          {success && <Notice>{success}</Notice>}
          {view === 'queue' && profile.role !== 'Customer' ? <OperatorBoard session={workspace.session} /> : view === 'intake' ? <VisitIntake workspace={workspace} selectedService={selectedService} /> : view === 'create' && owner ? (
            <OfferingForm
              session={workspace.session}
              onCancel={() => nav('catalog')}
              onCreated={(item) => {
                onCreated(item)
                setView(item)
                setSuccess('Service added to the catalog.')
              }}
            />
          ) : typeof view === 'object' ? (
            <div className="detail-layout">
              <section className="panel checklist">
                <div className="section-title">
                  <Icon name="list" />
                  <h2>Preparation checklist</h2>
                </div>
                {view.checklist.length ? (
                  <ol>
                    {view.checklist.map((t, i) => (
                      <li key={i}>
                        <span aria-hidden="true">{String(i + 1).padStart(2, '0')}</span>
                        <span>{t}</span>
                      </li>
                    ))}
                  </ol>
                ) : (
                  <p>No preparation required.</p>
                )}
              </section>
              <aside className="detail-meta">
                <Icon name="clock" />
                <strong>{view.durationMinutes} min</strong>
                <p>Expected service duration</p>
                <div className="divider" />
                <small>Provided by</small>
                <h3>{business.displayName}</h3>
                <button className="btn primary service-cta" onClick={() => nav('intake', view.offeringId)}>
                  {profile.role === 'Customer' ? 'Choose arrival time' : 'Start walk-in intake'} <Icon name="arrow" />
                </button>
              </aside>
            </div>
          ) : (
            <>
              {profile.role !== 'Customer' && <div className="counter-shortcuts">
                <div><small>Counter operations</small><strong>Manage today's visits</strong></div>
                <div className="flow-actions">
                  <button className="btn outline" onClick={() => nav('intake')}>Walk-in desk</button>
                  <button className="btn primary" onClick={() => nav('queue')}>Open board <Icon name="arrow" /></button>
                </div>
              </div>}
              {owner && (
                <div className="summary">
                  {(
                    [
                      { icon: 'book', value: offerings.length, label: 'Services in catalog' },
                      {
                        icon: 'clock',
                        value: offerings.length
                          ? Math.round(
                              offerings.reduce((v, o) => v + o.durationMinutes, 0) / offerings.length,
                            )
                          : '—',
                        label: 'Average duration',
                      },
                      {
                        icon: 'list',
                        value: offerings.filter((o) => o.checklist.length).length,
                        label: 'With preparation notes',
                      },
                    ] as const
                  ).map((s) => (
                    <div key={s.label}>
                      <i>
                        <Icon name={s.icon} />
                      </i>
                      <div>
                        <strong>{typeof s.value === 'number' ? <AnimatedNumber value={s.value} /> : s.value}{s.icon === 'clock' && typeof s.value === 'number' && ' min'}</strong>
                        <span>{s.label}</span>
                      </div>
                    </div>
                  ))}
                </div>
              )}
              <div className="collection-head">
                <h2>
                  Available services <small>{offerings.length}</small>
                </h2>
                {offerings.length > 0 && (
                  <div className="catalog-tools"><label className="search">
                    <Icon name="search" />
                    <input
                      aria-label="Search services"
                      type="search"
                      placeholder="Search services"
                      value={query}
                      onChange={(e) => setQuery(e.target.value)}
                    />
                  </label>
                    <select aria-label="Sort services" value={sort} onChange={(event) => setSort(event.target.value)}>
                      <option value="name">Name A–Z</option>
                      <option value="duration">Shortest first</option>
                    </select>
                  </div>
                )}
              </div>
              {filtered.length ? (
                <div className="service-grid" key={sort}>
                  {filtered.map((o, i) => (
                    <button
                      key={o.offeringId}
                      className={'service-card hue-' + (i % 3)}
                      onClick={() => nav(o)}
                    >
                      <span className="card-art" aria-hidden="true">
                        <i />
                        <i />
                        <i />
                      </span>
                      <span className="card-body">
                        <strong>{o.name}</strong>
                        <span className="facts">
                          <span>
                            <Icon name="clock" />
                            {o.durationMinutes} min
                          </span>
                          <span>
                            <Icon name="list" />
                            {o.checklist.length} prep {o.checklist.length === 1 ? 'item' : 'items'}
                          </span>
                        </span>
                        <span className="card-link">
                          Service details <Icon name="arrow" />
                        </span>
                      </span>
                    </button>
                  ))}
                </div>
              ) : (
                <div className="empty">
                  <Icon name="book" />
                  <h3>{offerings.length ? 'No matching services' : 'No services have been added yet.'}</h3>
                  <p>
                    {offerings.length
                      ? 'Try a different service name.'
                      : owner
                        ? 'Create your first offering to start the catalog.'
                        : 'Check back after the business adds its services.'}
                  </p>
                </div>
              )}
            </>
          )}
        </main>
      </div>
    </div>
  )
}
