import { useCallback, useEffect, useRef, useState } from 'react'
import type { CatalogSession, FlowAction, Visit } from '../services/catalogSession'
import { Icon, Notice } from './Interface'
import { LiveBadge, useFlow } from './LiveFlow'
import { PendingIcon } from './Motion'

const states = { Booked: 'Arrival reserved', Waiting: 'Waiting', InService: 'In service', Completed: 'Completed', Cancelled: 'Cancelled', NoShow: 'No-show' }
const actions: Record<FlowAction, string> = { 'check-in': 'Confirm check-in', dispatch: 'Call next and start service', complete: 'Complete service', cancel: 'Cancel visit', 'no-show': 'Mark no-show' }
const stamp = (s: string) => new Intl.DateTimeFormat(undefined, { dateStyle: 'short', timeStyle: 'short', timeZone: 'UTC' }).format(new Date(s)) + ' UTC'
const errorText = (e: unknown) => e instanceof Error ? e.message : 'Could not reach the queue.'

function useQueueRead<T>(read: () => Promise<T>, initial?: T) {
  const [data, setData] = useState(initial)
  const [error, setError] = useState('')
  const [loading, setLoading] = useState(false)
  const generation = useRef(0)
  const refresh = useCallback(async () => {
    const ticket = ++generation.current
    setLoading(true)
    try {
      const next = await read()
      if (ticket === generation.current) { setData(next); setError('') }
    } catch (e) { if (ticket === generation.current) setError(errorText(e)) }
    finally { if (ticket === generation.current) setLoading(false) }
  }, [read])
  useEffect(() => {
    void refresh()
    const timer = window.setInterval(() => { if (!document.hidden) void refresh() }, 15000)
    const resume = () => { if (!document.hidden) void refresh() }
    document.addEventListener('visibilitychange', resume)
    return () => { generation.current++; window.clearInterval(timer); document.removeEventListener('visibilitychange', resume) }
  }, [refresh])
  return { data, error, refresh, loading }
}

type Choice = { action: FlowAction; visit?: Visit }
function useQueueAction(session: CatalogSession, refresh: () => Promise<void>) {
  const [choice, setChoice] = useState<Choice>()
  const [notice, setNotice] = useState('')
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)
  const sending = useRef(false)
  const attempt = useRef<{ input: string; key: string } | undefined>(undefined)
  async function confirm() {
    if (!choice || sending.current) return
    const { action, visit } = choice
    const input = [action, visit?.visitId, visit?.version].join('/')
    if (attempt.current?.input !== input) attempt.current = { input, key: crypto.randomUUID() }
    sending.current = true
    setBusy(true)
    setNotice('')
    setError('')
    try {
      const result = await session.transition(action, visit, attempt.current.key)
      setNotice(result.offeringSnapshot.name + ' · ' + states[result.state])
      attempt.current = undefined
    } catch (e) { setError(errorText(e)) }
    finally { setChoice(undefined) }
    await refresh()
    sending.current = false
    setBusy(false)
  }
  return { choice, setChoice, confirm, busy, notice, error }
}

function Confirmation({ command }: { command: ReturnType<typeof useQueueAction> }) {
  const dialog = useRef<HTMLDialogElement>(null)
  useEffect(() => {
    if (command.choice) dialog.current?.showModal()
    else dialog.current?.close()
  }, [command.choice])
  return <dialog className="discard-dialog" ref={dialog} aria-labelledby="queue-action-title"
    onCancel={event => { if (command.busy) event.preventDefault(); else command.setChoice(undefined) }}>
    {command.choice && <>
      <h2 id="queue-action-title">{actions[command.choice.action]}?</h2>
      <p>{command.choice.visit?.offeringSnapshot.name ?? 'The earliest checked-in customer will start service.'}</p>
      <div className="form-footer">
        <button autoFocus className="btn outline" disabled={command.busy} onClick={() => command.setChoice(undefined)}>Go back</button>
        <button className="btn primary" disabled={command.busy} onClick={command.confirm}>{command.busy ? <PendingIcon /> : 'Confirm'}</button>
      </div>
    </>}
  </dialog>
}

export function VisitHistory({ session }: { session: CatalogSession }) {
  const read = useCallback(() => session.notifications(), [session])
  const { data, error, refresh, loading } = useQueueRead(read)
  useEffect(() => {
    function sync() { void refresh() }
    session.visitUpdates.addEventListener('change', sync)
    return () => session.visitUpdates.removeEventListener('change', sync)
  }, [refresh, session])
  return <details className="visit-history">
    <summary>Recent visit updates</summary>
    {error ? <div><p role="status">History unavailable. Queue tracking continues.</p><button type="button" className="btn outline" disabled={loading} onClick={refresh}>Retry history</button></div> :
      !data && loading ? <p>Loading updates…</p> :
      data?.items.length ? <ol>{data.items.map(item => <li key={item.noticeId}>
        <strong>{states[item.state]}</strong> · {stamp(item.occurredAt)}
      </li>)}</ol> : <p>No updates yet.</p>}
  </details>
}

function VisitUpdate({ state }: { state: Visit['state'] }) {
  const [visible, setVisible] = useState(true)
  useEffect(() => {
    const timer = window.setTimeout(() => setVisible(false), 5500)
    return () => window.clearTimeout(timer)
  }, [])
  return visible ? <div className="flow-update" role="status">Visit updated · {states[state]}</div> : null
}

const guidance: Record<Visit['state'], string> = {
  Booked: 'Show your reservation at the counter during the arrival window. Staff will check you in.',
  Waiting: 'Stay near the counter. Your place follows the order of physical check-in.',
  InService: 'Your turn has started. Please stay with the service team.',
  Completed: 'Your visit is complete. Review the updates below or plan your next visit.',
  Cancelled: 'You can now choose a new arrival window.',
  NoShow: 'Your arrival window has closed. Ask staff about a walk-in or plan another visit.',
}

function VisitStatus({ visit }: { visit: Visit }) {
  return <span className={'flow-status status-' + visit.state} key={visit.state}>{states[visit.state]}</span>
}

export function OperatorBoard({ session }: { session: CatalogSession }) {
  const read = useCallback(() => session.board(), [session])
  const { data, error, refresh, loading } = useQueueRead(read)
  const link = useFlow(session, refresh)
  const command = useQueueAction(session, refresh)
  const ready = data && !data.active && data.waiting.length > 0
  function action(kind: FlowAction, visit?: Visit) {
    return <button className={kind === 'dispatch' ? 'btn primary' : 'btn outline'} disabled={command.busy || !!error || (kind === 'dispatch' && (!!data?.active || !data?.waiting.length))}
      onClick={() => command.setChoice({ action: kind, visit })}>{actions[kind]}</button>
  }
  function row(v: Visit) {
    const asOf = Date.parse(data!.asOfUtc)
    const booked = v.state === 'Booked'
    const end = v.reservedEndUtc ? Date.parse(v.reservedEndUtc) : 0
    return <article key={v.visitId} className="flow-row">
      <div><VisitStatus visit={v} /> <strong>{v.tokenNumber ? 'Token ' + v.tokenNumber + ' · ' : ''}{v.offeringSnapshot.name}</strong>
        <small>Customer {v.customerId}</small>
        {booked && <small>Arrival {stamp(v.reservedStartUtc!)}</small>}
        {v.state === 'Waiting' && <small>{v.aheadCount} ahead · approx. {v.estimatedWaitMinutes} min</small>}
        {v.startedAt && <small>Started {stamp(v.startedAt)}</small>}
        {v.endedAt && <small>Closed {stamp(v.endedAt)}</small>}
      </div>
      <div className="flow-actions">
        {booked && asOf >= Date.parse(v.reservedStartUtc!) && asOf < end && action('check-in', v)}
        {booked && asOf >= end && action('no-show', v)}
        {(booked || v.state === 'Waiting') && action('cancel', v)}
        {v.state === 'InService' && action('complete', v)}
      </div>
    </article>
  }
  return <div className="flow-layout">
    <div className="flow-toolbar"><LiveBadge state={link} /><small>{data ? 'Updated ' + stamp(data.asOfUtc) : 'Loading queue…'}</small>
      <button className="btn outline" onClick={refresh} disabled={loading}>Refresh queue</button></div>
    {(error || command.error) && <Notice error>{error || command.error}</Notice>}
    {command.notice && <Notice>{command.notice}</Notice>}
    {!data && loading && <div className="panel flow-skeleton" role="status">Loading counter status…</div>}
    {data && <>
      <div className="shift-summary" aria-label="Counter overview">
        <div className={ready ? 'counter-ready' : ''}>
          <small>Counter</small><strong>{data.active ? 'Serving' : ready ? 'Ready to call' : 'Available'}</strong>
        </div>
        <div><small>In line</small><strong key={data.waiting.length}>{data.waiting.length}</strong></div>
        <div><small>Arrivals</small><strong key={data.booked.length}>{data.booked.length}</strong></div>
        <div><small>Closed</small><strong key={data.closedToday.length}>{data.closedToday.length}</strong></div>
      </div>
      <section className="panel flow-section counter-section"><div className="flow-heading"><h2>At the counter</h2>{action('dispatch')}</div>
        {data.active ? row(data.active) : <p>The counter is available.</p>}</section>
      <section className="panel flow-section"><h2>Waiting <small>{data.waiting.length}</small></h2>
        {data.waiting.length ? data.waiting.map(row) : <p>No customers are waiting. Check in a booked customer or register a walk-in.</p>}</section>
      <section className="panel flow-section"><h2>Booked arrivals <small>{data.booked.length}</small></h2>
        {data.booked.length ? data.booked.map(row) : <p>No open reservations.</p>}</section>
      <section className="panel flow-section"><h2>Closed today <small>{data.closedToday.length}</small></h2>
        {data.closedToday.length ? data.closedToday.map(row) : <p>No visits closed today.</p>}</section>
    </>}
    <Confirmation command={command} />
  </div>
}

export function CustomerTracker({ session, initial, onNew }: { session: CatalogSession; initial: Visit; onNew: () => void }) {
  const read = useCallback(() => session.visit(initial.visitId), [session, initial.visitId])
  const { data, error, refresh, loading } = useQueueRead(read, initial)
  const link = useFlow(session, refresh)
  const command = useQueueAction(session, refresh)
  const visit = data ?? initial
  const changed = visit.version > initial.version
  const closed = ['Completed','Cancelled','NoShow'].includes(visit.state)
  return <section className="panel editor visit-panel">
    <div className="flow-toolbar" aria-live="polite"><VisitStatus visit={visit} /><LiveBadge state={link} /></div>
    {changed && <VisitUpdate key={visit.version} state={visit.state} />}
    <h2>{visit.offeringSnapshot.name}</h2>
    <p className="flow-guidance">{guidance[visit.state]}</p>
    {visit.tokenNumber != null && <p className="queue-token">Token {visit.tokenNumber}</p>}
    {visit.state === 'Waiting' && <div className="flow-position" key={visit.aheadCount} aria-live="polite">
      <strong>{visit.aheadCount} ahead</strong><span>Estimated wait · {visit.estimatedWaitMinutes} min</span>
      {visit.asOfUtc && <small>As of {stamp(visit.asOfUtc)}</small>}
    </div>}
    {visit.state === 'Booked' && <p>Arrival window · {stamp(visit.reservedStartUtc!)} – {stamp(visit.reservedEndUtc!)}</p>}
    {visit.state === 'InService' && <p>Service started {stamp(visit.startedAt!)}.</p>}
    {closed && visit.endedAt && <p>Visit closed {stamp(visit.endedAt)}.</p>}
    <p>Expected service duration · {visit.offeringSnapshot.durationMinutes} min</p>
    <div className="checklist"><h3>Preparation checklist</h3>
      {visit.offeringSnapshot.checklist.length ? <ol>{visit.offeringSnapshot.checklist.map((item,i) =>
        <li key={i}><span>{i+1}</span><span>{item}</span></li>)}</ol> : <p>No preparation required.</p>}</div>
    {(error || command.error) && <Notice error>{error || command.error}</Notice>}
    {command.notice && <Notice>{command.notice}</Notice>}
    <VisitHistory session={session} />
    <div className="flow-actions"><button className="btn outline" disabled={loading} onClick={refresh}><Icon name="clock" /> Refresh status</button>
      {(visit.state === 'Booked' || visit.state === 'Waiting') && <button className="btn outline" disabled={command.busy} onClick={() => command.setChoice({action:'cancel',visit})}>Cancel visit</button>}
      {closed && <button className="btn primary" onClick={onNew}>Plan another visit</button>}
    </div><Confirmation command={command} />
  </section>
}
