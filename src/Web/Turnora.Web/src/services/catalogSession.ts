export type Offering = { offeringId: string; name: string; durationMinutes: number; checklist: string[] }
export type Availability = { zone: string; items: { startUtc: string; endUtc: string }[] }
export type FlowAction = 'check-in' | 'dispatch' | 'complete' | 'cancel' | 'no-show'
export type QueueBoard = { active: Visit | null; waiting: Visit[]; booked: Visit[]; closedToday: Visit[]; asOfUtc: string }
export type Visit = { visitId: string; customerId: string; version: number; tokenNumber: number | null;
  state: 'Booked' | 'Waiting' | 'InService' | 'Completed' | 'Cancelled' | 'NoShow';
  aheadCount: number | null; estimatedWaitMinutes: number | null; asOfUtc: string | null;
  startedAt: string | null; endedAt: string | null; reservedStartUtc: string | null; reservedEndUtc: string | null; offeringSnapshot: Omit<Offering, 'offeringId'> }
type Pair = { accessToken: string; refreshToken: string; expiresIn: number }
export type Profile = { email: string; userId: string; businessId: string; role: 'Owner' | 'Operator' | 'Customer' }
export type Business = { businessId: string; displayName: string }

async function send(path: string, init: RequestInit = {}) {
  try {
    return await fetch('/api/v1/' + path, { ...init, cache: 'no-store', credentials: 'omit', redirect: 'error' })
  } catch {
    throw new Error('Unable to connect. Check your connection, then try again.')
  }
}

async function checked(response: Response) {
  if (response.ok) return response
  const body = await response.json().catch(() => ({}))
  const messages: Record<string, string> = {
    authentication_failed: 'Sign-in failed or your session has expired.',
    window_taken: 'Another customer booked this window. Refresh availability to choose another.',
    visit_open: 'This customer already has an open visit.',
    invalid_window: 'Select a future window within the next seven calendar dates.',
    counter_busy: 'A service is already in progress.',
    queue_empty: 'There are no checked-in customers to call.',
    illegal_transition: 'This action is unavailable for the current visit status.',
    outside_window: 'Check the arrival window before trying this action.',
    stale_version: 'Another person updated this visit. Review the refreshed status.',
    calendar_missing: 'The business calendar has not been configured.',
    directory_unavailable: 'A required service is temporarily unavailable. Try again.',
    forbidden: 'Your account cannot perform this action.',
    rate_limited: 'Too many attempts. Try again in a minute.',
    invalid_offering: 'Check the service name, duration and preparation items.',
    not_found: 'The requested record is unavailable in this business.',
    key_reused: 'This request has already been used for different service details.',
  }
  const fallback: Record<number, string> = {
    400: 'Check the form values and try again.',
    401: 'Please sign in again to continue.',
    403: 'Your account cannot perform this action.',
    404: 'This item is unavailable. Refresh and try again.',
    409: 'The queue changed. Review the latest status before trying again.',
    412: 'This visit changed. Refresh before confirming again.',
    428: 'Refresh the visit to get the latest version.',
    429: 'Too many requests. Wait a moment before trying again.',
    500: 'We could not finish that request. Please try again.',
    502: 'A required service is temporarily unavailable. Try again.',
    503: 'A required service is temporarily unavailable. Try again.',
    504: 'The service took too long. Refresh before trying again.',
  }
  const message = messages[body?.code] ?? fallback[response.status] ?? 'Request failed. Please try again.'
  const trace = response.headers.get('X-Correlation-ID')
  throw new Error(response.status >= 500 && trace && /^[a-f0-9]{32}$/.test(trace)
    ? message + ' Reference ' + trace.slice(0, 12) : message)
}

function post(body: unknown): RequestInit {
  return { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) }
}

export class CatalogSession {
  private expiresAt: number
  private rotation?: Promise<void>
  private closed = false

  private constructor(private pair: Pair, private readonly expired: () => void) {
    this.expiresAt = Date.now() + pair.expiresIn * 1000
  }

  static async login(login: string, password: string, businessId: string, expired: () => void) {
    const response = await checked(await send('auth/token', post({ login, password, businessId })))
    return new CatalogSession(await response.json(), expired)
  }

  private invalidate() {
    if (this.closed) return
    this.closed = true
    this.pair = { accessToken: '', refreshToken: '', expiresIn: 0 }
    this.expired()
  }

  private renew() {
    if (!this.rotation) {
      this.rotation = (async () => {
        try {
          const response = await checked(await send('auth/refresh', post({ refreshToken: this.pair.refreshToken })))
          const next: Pair = await response.json()
          if (!this.closed) {
            this.pair = next
            this.expiresAt = Date.now() + next.expiresIn * 1000
          }
        } catch (error) {
          // The server may have committed rotation before a connection failure.
          this.invalidate()
          throw error
        } finally { this.rotation = undefined }
      })()
    }
    return this.rotation
  }

  readonly visitUpdates = new EventTarget()

  async flowToken() {
    if (this.closed) throw new Error('Please sign in again.')
    if (Date.now() + 5000 >= this.expiresAt) await this.renew()
    return this.pair.accessToken
  }

  async notifications(): Promise<{ items: { noticeId: string; visitId: string; visitVersion: number; state: Visit['state']; occurredAt: string }[] }> {
    return (await this.request('notifications')).json()
  }

  private async request(path: string, init: RequestInit = {}) {
    if (this.closed) throw new Error('Please sign in again.')
    if (Date.now() + 5000 >= this.expiresAt) await this.renew()
    const issue = (token: string) => send(path, { ...init, headers: { ...init.headers, Authorization: 'Bearer ' + token } })
    const used = this.pair.accessToken
    let response = await issue(used)
    if (response.status === 401 && !this.closed) {
      if (used === this.pair.accessToken) await this.renew()
      response = await issue(this.pair.accessToken)
      if (response.status === 401) this.invalidate()
    }
    return checked(response)
  }

  async profile(): Promise<Profile> { return (await this.request('auth/me')).json() }
  async business(): Promise<Business> { return (await this.request('business')).json() }
  async list(): Promise<{ items: Offering[] }> { return (await this.request('offerings')).json() }
  async create(input: Omit<Offering, 'offeringId'>, key: string): Promise<Offering> {
    const request = post(input)
    return (await this.request('offerings', { ...request, headers: { ...request.headers, 'Idempotency-Key': key } })).json()
  }
  async board(): Promise<QueueBoard> { return (await this.request('queue')).json() }
  async visit(id: string): Promise<Visit> { return (await this.request('visits/' + id)).json() }
  async transition(action: FlowAction, visit: Visit | undefined, key: string): Promise<Visit> {
    const path = action === 'dispatch' ? 'queue/dispatch' : 'visits/' + visit!.visitId + '/' + action
    const headers: Record<string, string> = { 'Content-Type': 'application/json', 'Idempotency-Key': key }
    if (visit) headers['If-Match'] = '"' + visit.version + '"'
    return (await this.request(path, { method: 'POST', headers, body: '{}' })).json()
  }
  async mine(): Promise<{ visit: Visit | null }> { return (await this.request('visits/mine')).json() }
  async windows(date: string): Promise<Availability> { return (await this.request('windows?date=' + encodeURIComponent(date))).json() }
  async intake(customer: boolean, data: { offeringId: string }, key: string): Promise<Visit> {
    const init = post(data)
    return (await this.request('visits/' + (customer ? 'bookings' : 'walk-ins'), { ...init, headers: { ...init.headers, 'Idempotency-Key': key } })).json()
  }
  async logout() {
    try { await this.request('auth/logout', { method: 'POST' }) }
    finally { this.invalidate() }
  }
}
