import { useCallback, useEffect, useRef, useState, type FormEvent } from 'react'
import type { Workspace } from './CatalogWorkspace'
import type { Availability, Visit } from '../services/catalogSession'
import { Field, Icon, Notice } from './Interface'
import { LiveBadge, useFlow } from './LiveFlow'
import { CustomerTracker, VisitHistory } from './QueueFlow'
import { PendingIcon } from './Motion'

function clockTime(utc: string, zone: string) {
  return new Intl.DateTimeFormat(undefined, { hour: 'numeric', minute: '2-digit', timeZone: zone }).format(new Date(utc))
}

export function VisitIntake({ workspace, selectedService }: { workspace: Workspace; selectedService?: string }) {
  const { session, offerings, profile } = workspace
  const customer = profile.role === 'Customer'
  const [date, setDate] = useState(() => new Date().toISOString().slice(0, 10))
  const [availability, setAvailability] = useState<Availability>()
  const [window, setWindow] = useState('')
  const [service, setService] = useState(selectedService || offerings[0]?.offeringId || '')
  const [customerId, setCustomerId] = useState('')
  const [visit, setVisit] = useState<Visit | null>(null)
  const [loading, setLoading] = useState(customer)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [reload, setReload] = useState(0)
  const attempt = useRef<{ body: string; key: string } | undefined>(undefined)
  const sending = useRef(false)
  useEffect(() => {
    if (!customer) return
    let current = true
    async function load() {
      setLoading(true)
      setError('')
      setAvailability(undefined)
      setWindow('')
      try {
        const mine = await session.mine()
        if (!current) return
        setVisit(mine.visit)
        if (!mine.visit && date) {
          const available = await session.windows(date)
          if (current) setAvailability(available)
        }
      } catch (e) { if (current) setError(e instanceof Error ? e.message : 'Could not load your visit.') }
      finally { if (current) setLoading(false) }
    }
    void load()
    return () => { current = false }
  }, [customer, session, date, reload])
  const discoverVisit = useCallback(async () => {
    if (sending.current || visit) return
    try {
      const mine = await session.mine()
      if (mine.visit && !sending.current) setVisit(previous => previous ?? mine.visit)
    } catch (error) { setError(error instanceof Error ? error.message : 'Could not check for a visit.') }
  }, [session, visit])
  const connection = useFlow(session, discoverVisit, customer && !visit)
  // Staff can register a walk-in while the customer is reading the arrival form.
  useEffect(() => {
    if (!customer || visit) return
    function discover() {
      if (!document.hidden) void discoverVisit()
    }
    const timer = globalThis.setInterval(discover, 15000)
    document.addEventListener('visibilitychange', discover)
    return () => { globalThis.clearInterval(timer); document.removeEventListener('visibilitychange', discover) }
  }, [customer, discoverVisit, visit])

  async function submit(e: FormEvent) {
    e.preventDefault()
    if (sending.current || busy || loading || !service || (customer && !window)) return
    const data = customer ? { offeringId: service, startUtc: window } : { offeringId: service, customerId: customerId.trim() }
    const body = JSON.stringify(data)
    if (attempt.current?.body !== body) attempt.current = { body, key: crypto.randomUUID() }
    sending.current = true
    setBusy(true)
    setError('')
    try {
      setVisit(await session.intake(customer, data, attempt.current.key))
      attempt.current = undefined
    } catch (e) { setError(e instanceof Error ? e.message : 'Could not save the visit.') }
    finally { sending.current = false; setBusy(false) }
  }
  if (visit && customer) return <CustomerTracker key={visit.visitId} initial={visit} session={session} onNew={() => { setVisit(null); setReload(n => n + 1) }} />
  if (visit) return <section className="panel editor visit-panel">
    <p className="kicker">{visit.state === 'Booked' ? 'Arrival reserved' : 'Walk-in registered'}</p>
    <h2>{visit.offeringSnapshot.name}</h2>
    {visit.reservedStartUtc && visit.reservedEndUtc
      ? <p>Arrival window · {new Date(visit.reservedStartUtc).toISOString().slice(0, 10)} · {clockTime(visit.reservedStartUtc, 'UTC')} – {clockTime(visit.reservedEndUtc, 'UTC')} UTC</p>
      : <p>Checked in and waiting at the counter.</p>}
    <p>Expected service duration · {visit.offeringSnapshot.durationMinutes} min</p>
    <div className="checklist"><h3>Preparation checklist</h3>
      {visit.offeringSnapshot.checklist.length ? <ol>{visit.offeringSnapshot.checklist.map((item, i) =>
        <li key={i}><span>{i + 1}</span><span>{item}</span></li>)}</ol> : <p>No preparation required.</p>}
    </div>
    {!customer && <button className="btn outline" onClick={() => { setVisit(null); setCustomerId('') }}>Register another walk-in</button>}
  </section>
  const selected = offerings.find(item => item.offeringId === service)
  const slot = availability?.items.find(item => item.startUtc === window)
  return <form className="panel editor visit-panel" onSubmit={submit} aria-busy={busy || loading}>
    <div className="section-title"><Icon name="clock" /><h2>{customer ? 'Reserve an arrival window' : 'Register a walk-in'}</h2></div>
    <p>{customer ? 'Choose when to arrive. Service order begins at physical check-in.' : 'Confirm the customer is present before registering their arrival.'}</p>
    {customer && <><LiveBadge state={connection} /><VisitHistory session={session} /></>}
    {customer && <p className="customer-id">Your customer ID · <code>{profile.userId}</code></p>}
    <Field label="Service">{attrs => <select {...attrs} required value={service} onChange={e => setService(e.target.value)} disabled={busy}>
      {offerings.map(o => <option key={o.offeringId} value={o.offeringId}>{o.name}</option>)}</select>}</Field>
    {!offerings.length && <Notice>No services have been added yet.</Notice>}
    {customer && selected && <section className="prep-preview" aria-label="Before arrival" key={service}>
      <h3>Before you arrive <small>{selected.durationMinutes} min service</small></h3>
      {selected.checklist.length ? <ul>{selected.checklist.map((step,i) =>
        <li key={i}>{step}</li>)}</ul> : <p>No preparation required.</p>}
    </section>}
    {customer ? <>
      <Field label="Arrival date">{attrs => <input {...attrs} type="date" value={date} required disabled={busy} onChange={e => {
        setAvailability(undefined); setWindow(''); setDate(e.target.value)
      }} />}</Field>
      {loading && <div role="status" className="flow-skeleton intake-load">Loading your visit…</div>}
      {availability && !availability.items.length && <p role="status">No openings on this date. Try another day within the next seven dates.</p>}
      {availability && <Field label={'Available arrival windows · ' + availability.zone}>{attrs =>
        <select {...attrs} required value={window} disabled={busy || !availability.items.length} onChange={e => setWindow(e.target.value)}>
          <option value="">{availability.items.length ? 'Select an arrival window' : 'No windows available on this date'}</option>
          {availability.items.map(w => <option key={w.startUtc} value={w.startUtc}>{clockTime(w.startUtc, availability.zone)} – {clockTime(w.endUtc, availability.zone)}</option>)}
        </select>}</Field>}
    </> : <Field label="Customer ID" hint="Use the customer ID from their signed-in My visit screen.">{attrs =>
      <input {...attrs} required pattern="[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}" value={customerId} disabled={busy} onChange={e => setCustomerId(e.target.value)} />}</Field>}
    {customer && slot && availability && <div className="arrival-review" role="status">
      <strong>{date} · {clockTime(slot.startUtc, availability.zone)} – {clockTime(slot.endUtc, availability.zone)} {availability.zone}</strong>
      <span>This reserves arrival only. Check in with staff at the counter to join the queue.</span>
    </div>}
    {error && <Notice error>{error}</Notice>}
    {customer && error && <button type="button" className="btn outline" disabled={busy || loading} onClick={() => setReload(n => n + 1)}>Refresh availability</button>}
    <button className="btn primary" disabled={loading || busy || !service || (customer && !slot)}>
      {busy ? <PendingIcon /> : <Icon name="check" />}{customer ? 'Book arrival' : 'Confirm walk-in'}
    </button>
  </form>
}
