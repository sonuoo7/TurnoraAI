import { HubConnectionBuilder, HttpTransportType, LogLevel } from '@microsoft/signalr'
import { expect, test } from '@playwright/test'
import { spawn, type ChildProcess } from 'node:child_process'
import { generateKeyPairSync, randomBytes, randomUUID } from 'node:crypto'
import { mkdir, mkdtemp, readFile, readdir, rmdir, unlink, writeFile } from 'node:fs/promises'
import { createServer } from 'node:net'
import { tmpdir } from 'node:os'
import { join, resolve } from 'node:path'
import process from 'node:process'
import { setTimeout as pause } from 'node:timers/promises'

async function requireFree(port: number) {
  for (const host of ['127.0.0.1', '::1']) {
    const server = createServer()
    await new Promise<void>((ok, fail) => server.once('error', fail).listen(port, host, ok))
    await new Promise<void>((ok, fail) => server.close((error) => (error ? fail(error) : ok())))
  }
}

async function stop(child: ChildProcess) {
  if (child.exitCode !== null || child.signalCode !== null) return
  const exited = new Promise((resolve) => child.once('exit', resolve))
  child.kill()
  await exited
}

async function removeFixture(dir: string) {
  for (let attempt = 0; ; attempt++) {
    try {
      for (const name of await readdir(dir)) await unlink(join(dir, name))
      await rmdir(dir)
      return
    } catch (error) {
      if (attempt === 4) throw error
      await pause(100)
    }
  }
}

test('two tenants use the real gateway, Identity and durable catalog', async ({ page, request }) => {
  for (const port of [15000, 15001, 15002, 15003, 15004, 15173]) await requireFree(port)
  const web = process.cwd()
  const evidence = resolve(web, '../../../docs/codex-evidence/phase-08-screens')
  await mkdir(evidence, { recursive: true })
  const errors: string[] = []
  page.on('pageerror', (error) => errors.push(error.name))
  async function inspect(screen: string) {
    for (const [width, height] of [
      [1440, 900],
      [1280, 800],
      [768, 1024],
      [390, 844],
    ]) {
      await page.setViewportSize({ width, height })
      const animated = page.locator('.hero-copy h1, .signin, .work-body').first()
      await page.emulateMedia({ reducedMotion: 'reduce' })
      await expect(animated).toHaveCSS('animation-name', 'none')
      await page.emulateMedia({ reducedMotion: 'no-preference' })
      await expect(animated).toHaveCSS('animation-name', 'arrive')
      const geometry = () => animated.evaluate((el) => [el.clientWidth, el.clientHeight])
      const before = await geometry()
      await animated.evaluate(async (el) => {
        await Promise.all(el.getAnimations().map((animation) => animation.finished))
      })
      expect(await geometry()).toEqual(before)
      await page.evaluate(() => window.scrollTo(0, 0))
      const layout = await page.evaluate(() => {
        const controls = [...document.querySelectorAll<HTMLElement>('button,a,input,textarea,select')].filter(
          (el) => el.offsetWidth && !el.classList.contains('skip'),
        )
        const covered = controls
          .filter((el) => {
            el.scrollIntoView({ block: 'center', behavior: 'instant' })
            const box = el.getBoundingClientRect()
            const hit = document.elementFromPoint(box.x + box.width / 2, box.y + box.height / 2)
            return !el.contains(hit)
          })
          .map((el) => el.tagName)
        window.scrollTo(0, 0)
        return {
          overflow: document.documentElement.scrollWidth > window.innerWidth,
          covered,
          outside: controls.filter(
            (el) => el.getBoundingClientRect().left < -1 || el.getBoundingClientRect().right > innerWidth + 1,
          ).length,
        }
      })
      expect(layout, screen + ' ' + width).toEqual({ overflow: false, outside: 0, covered: [] })
      if (['booking', 'queue-board', 'queue-tracker', 'at-counter', 'closed-today'].includes(screen)) await page.screenshot({
        path: join(evidence, screen + '-' + width + '.png'),
        mask: [page.locator('.customer-id code'), page.locator('.flow-row small').filter({hasText: /^Customer /})],
        maskColor: '#d5dfd9',
        animations: 'disabled',
        fullPage: true,
      })
    }
    await page.setViewportSize({ width: 1440, height: 900 })
  }
  const src = resolve(web, '../..')
  const dir = await mkdtemp(join(tmpdir(), 'turnora-catalog-'))
  const hosts: ChildProcess[] = []
  const observers: ReturnType<HubConnectionBuilder['build']>[] = []
  async function listen(auth: Record<string,string>) {
    // Untrusted group selectors should be ignored even with valid credentials.
    const socket = new HubConnectionBuilder()
      .withUrl('http://localhost:15000/hubs/v1/flow?businessId=' + businessId + '&role=Owner', {
        headers: { Origin: 'http://localhost:15173' },
        transport: HttpTransportType.WebSockets,
        accessTokenFactory: () => auth.Authorization.slice(7),
      }).configureLogging(LogLevel.None).build()
    observers.push(socket)
    const events: string[] = []
    socket.on('queueChanged', payload => events.push(Object.keys(payload).length ? 'leak' : 'queue'))
    socket.on('flowChanged', payload => events.push(Object.keys(payload).length ? 'leak' : 'board'))
    socket.on('visitChanged', payload => events.push('private:' + payload.visitId))
    await socket.start()
    return events
  }
  const businessId = randomUUID()
  const other = randomUUID()
  const password = randomBytes(24).toString('base64url')
  const publicKey = join(dir, 'public.pem')
  const privateKey = join(dir, 'private.pem')
  const gateway = 'http://localhost:15000/api/v1'
  const environment = Object.fromEntries(
    Object.entries(process.env).filter(
      ([k]) => !/^(identity__|business__|queue__|services__|jwt__|connectionstrings__|rabbitmq__|web__|turnora_test_password)/i.test(k),
    ),
  )
  function start(exe: string, args: string[], cwd: string, env = {}) {
    const child = spawn(exe, args, {
      cwd,
      env: { ...environment, ...env },
      windowsHide: true,
      stdio: 'ignore',
    })
    hosts.push(child)
    return child
  }
  async function ready(child: ChildProcess, url: string) {
    await expect
      .poll(
        async () => {
          if (child.exitCode !== null || child.signalCode !== null)
            throw new Error('Test host exited during startup')
          try {
            return (await request.get(url, { timeout: 1500 })).status()
          } catch {
            return 0
          }
        },
        { timeout: 25000 },
      )
      .toBe(200)
  }
  const live = !!process.env.TURNORA_TEST_PORT
  const topology = 'edge.' + randomUUID()
  const broker = live ? {
    RabbitMQ__Enabled: 'true', RabbitMQ__Host: '127.0.0.1',
    RabbitMQ__User: process.env.TURNORA_TEST_USER, RabbitMQ__Password: process.env.TURNORA_TEST_PASSWORD,
    RabbitMQ__Port: process.env.TURNORA_TEST_PORT, RabbitMQ__Queue: topology,
    RabbitMQ__Exchange: topology + '.events', RabbitMQ__PollMilliseconds: '100',
  } : { RabbitMQ__Enabled: 'false' }
  const notification = () => backend('Services/Notification', 'Turnora.Notification.Api', 15004, {
    ConnectionStrings__Notification: 'Data Source=' + join(dir, 'notice.db'), ...broker,
  })
  function backend(path: string, name: string, port: number, extra = {}, contentRoot?: string) {
    const cwd = join(src, path, name)
    return start(
      'dotnet',
      [join(cwd, 'bin', process.env.TURNORA_TEST_CONFIGURATION ?? 'Debug', 'net9.0', name + '.dll'), '--urls', 'http://localhost:' + port],
      contentRoot ?? cwd,
      { Web__Origin: 'http://localhost:15173', Services__Identity: 'http://localhost:15001', Services__Business: 'http://localhost:15002', ASPNETCORE_ENVIRONMENT: 'Development', Jwt__PublicKeyPath: publicKey, ...extra },
    )
  }
  function business(provision = true) {
    return backend('Services/Business', 'Turnora.Business.Api', 15002, {
      ConnectionStrings__Business: 'Data Source=' + join(dir, 'business.db'),
      ...(provision
        ? {
            Business__Profiles__0__BusinessId: businessId,
            Business__Profiles__0__DisplayName: 'First counter',
            Business__Profiles__1__BusinessId: other,
            Business__Profiles__1__DisplayName: 'Second counter',
          }
        : {}),
    })
  }
  async function signIn(email: string, tenant: string) {
    await page.getByLabel('Business ID').fill(tenant)
    await page.getByLabel('Email', { exact: true }).fill(email)
    await page.getByLabel('Password').fill(password)
    await page.getByRole('button', { name: 'Sign in', exact: true }).click()
    await expect(page.getByRole('button', { name: 'Sign out' })).toBeVisible()
  }
  try {
    const keys = generateKeyPairSync('rsa', { modulusLength: 2048 })
    await writeFile(publicKey, keys.publicKey.export({ format: 'pem', type: 'spki' }))
    await writeFile(privateKey, keys.privateKey.export({ format: 'pem', type: 'pkcs8' }), { mode: 0o600 })
    const identity = backend('Services/Identity', 'Turnora.Identity.Api', 15001, {
      Jwt__PrivateKeyPath: privateKey,
      Jwt__AccessMinutes: '5',
      ConnectionStrings__Identity: 'Data Source=' + join(dir, 'identity.db'),
      Identity__Bootstrap__0__BusinessId: businessId,
      Identity__Bootstrap__0__Email: 'owner@example.test',
      Identity__Bootstrap__0__Password: password,
      Identity__Bootstrap__0__Role: 'Owner',
      Identity__Bootstrap__1__BusinessId: other,
      Identity__Bootstrap__1__Email: 'second@example.test',
      Identity__Bootstrap__1__Password: password,
      Identity__Bootstrap__1__Role: 'Owner',
      Identity__Bootstrap__2__BusinessId: businessId,
      Identity__Bootstrap__2__Email: 'staff@example.test',
      Identity__Bootstrap__2__Password: password,
      Identity__Bootstrap__2__Role: 'Operator',
    })
    const queue = () => backend('Services/Queue', 'Turnora.Queue.Api', 15003, {
      ...broker, ConnectionStrings__Queue: 'Data Source=' + join(dir, 'queue.db'),
      Queue__Counters__0__BusinessId: businessId,
      Queue__Counters__1__BusinessId: other,
    })
    let notifier = notification()
    await ready(notifier, 'http://localhost:15004/health/ready')
    if (live) await ready(notifier, 'http://localhost:15004/health/broker')
    const firstQueue = queue()
    const firstBusiness = business()
    const config = JSON.parse(await readFile(join(src, 'Gateway/Turnora.Gateway/ocelot.json'), 'utf8'))
    for (const route of config.Routes)
      for (const host of route.DownstreamHostAndPorts) host.Port += 10000
    await writeFile(join(dir, 'ocelot.json'), JSON.stringify(config))
    const proxy = backend('Gateway', 'Turnora.Gateway', 15000, { ASPNETCORE_ENVIRONMENT: 'Production' }, dir)
    const vite = start(process.execPath, [join(web, 'node_modules/vite/bin/vite.js'), '--config', 'e2e/vite.config.ts'], web)
    await Promise.all([
      ready(firstQueue, 'http://localhost:15003/health/ready'),
      ready(identity, 'http://localhost:15001/health/ready'),
      ready(firstBusiness, 'http://localhost:15002/health/ready'),
      ready(proxy, 'http://localhost:15000/health/ready'),
      ready(vite, 'http://localhost:15173/catalog'),
    ])
    expect((await request.get(gateway + '/offerings')).status()).toBe(401)
    expect((await request.get(gateway + '/notifications')).status()).toBe(401)
    expect((await request.get('http://localhost:15003/health/outbox')).status()).toBe(200)
    expect((await request.post('http://localhost:15000/hubs/v1/flow/negotiate')).status()).toBe(401)
    const spec = await (await request.get('http://localhost:15002/openapi/v1.json')).json()
    expect(spec.paths['/api/v1/offerings'].post.security).toEqual([{ Bearer: [] }])
    const login = await request.post(gateway + '/auth/token', {
      data: { businessId, login: 'owner@example.test', password },
    })
    expect(login.status()).toBe(200)
    const headers = { Authorization: 'Bearer ' + (await login.json()).accessToken }
    expect(await (await request.get(gateway + '/business', { headers })).json()).toEqual({
      businessId,
      displayName: 'First counter',
    })
    expect(
      (
        await request.post(gateway + '/auth/register', {
          headers,
          data: { email: 'customer@example.test', password },
        })
      ).status(),
    ).toBe(201)

    await page.goto('/')
    await inspect('landing')
    await page.keyboard.press('Tab')
    await expect(page.getByRole('link', { name: 'Skip to content' })).toBeFocused()
    await page.getByRole('link', { name: 'Explore the guide' }).click()
    await expect(page).toHaveURL(/#visit-guide$/)
    await expect(page.locator('.revealed article').first()).toHaveCSS('animation-name', 'arrive')
    await page.getByRole('link', { name: 'Turnora AI home' }).click()
    await expect(page).toHaveURL('http://localhost:15173/')
    await page.getByRole('link', { name: 'Open service catalog' }).click()
    await inspect('signin')
    await page.getByRole('button', { name: 'Sign in', exact: true }).click()
    await expect(page.getByLabel('Business ID')).toBeFocused()
    await expect(page.getByLabel('Business ID')).toHaveAttribute('aria-invalid', 'true')
    await page.getByLabel('Business ID').fill(businessId)
    await page.getByLabel('Email', { exact: true }).fill('owner@example.test')
    await page.getByLabel('Password').fill(randomUUID())
    await page.getByRole('button', { name: 'Sign in', exact: true }).click()
    await expect(page.getByRole('alert')).toContainText('Sign-in failed')
    await page.clock.install()
    let resume!: () => void
    const gate = new Promise<void>((resolve) => {
      resume = resolve
    })
    await page.route(
      '**/api/v1/auth/token',
      async (route) => {
        await gate
        await route.continue()
      },
      { times: 1 },
    )
    const signingIn = signIn('owner@example.test', businessId)
    await expect(page.getByRole('button', { name: 'Signing in…' })).toBeDisabled()
    resume()
    await signingIn
    await expect(page.getByText('No services have been added yet.')).toBeVisible()
    await page.getByRole('button', { name: 'Create offering' }).click()
    await inspect('create')
    await page.getByRole('button', { name: 'Add service' }).click()
    await expect(page.getByLabel('Service name')).toBeFocused()
    await page.clock.fastForward(298000)
    const rotation = page.waitForResponse((r) => r.url().endsWith('/auth/refresh') && r.status() === 200)
    await page.getByLabel('Service name').fill('Device consultation')
    await page.getByRole('button', { name: 'Cancel', exact: true }).click()
    await expect(page.getByRole('dialog')).toBeVisible()
    await expect(page.getByRole('button', { name: 'Keep editing' })).toBeFocused()
    await page.keyboard.press('Escape')
    await expect(page.getByRole('button', { name: 'Cancel', exact: true })).toBeFocused()
    await expect(page.getByLabel('Service name')).toHaveValue('Device consultation')
    await page.getByLabel('Duration in minutes').fill('25')
    await page.getByLabel('Preparation checklist').fill('Bring device\nBring charger')
    const creation = page.waitForResponse(
      (r) => r.url().endsWith('/api/v1/offerings') && r.request().method() === 'POST',
    )
    let save!: () => void
    const proceed = new Promise<void>((resolve) => {
      save = resolve
    })
    await page.route(
      '**/api/v1/offerings',
      async (route) => {
        await proceed
        await route.continue()
      },
      { times: 1 },
    )
    await page.getByRole('button', { name: 'Add service' }).click()
    await expect(page.getByRole('button', { name: 'Saving…' })).toBeDisabled()
    save()
    await rotation
    const created = await creation
    expect(created.status()).toBe(201)
    const offering = await created.json()
    const key = await created.request().headerValue('idempotency-key')
    expect(key).toBeTruthy()
    const commandHeaders = { ...headers, 'Idempotency-Key': key! }
    const data = created.request().postDataJSON()
    const replay = await request.post(gateway + '/offerings', { headers: commandHeaders, data })
    expect(replay.status()).toBe(201)
    expect(await replay.json()).toEqual(offering)
    expect(
      (
        await request.post(gateway + '/offerings', {
          headers: commandHeaders,
          data: { ...data, name: 'Changed' },
        })
      ).status(),
    ).toBe(409)
    expect(
      await (
        await request.get('http://localhost:15002/internal/v1/offerings/' + offering.offeringId, { headers })
      ).json(),
    ).toEqual(offering)
    await expect(page.getByText('Bring charger', { exact: true })).toBeVisible()
    await expect(page.getByRole('status')).toHaveText('Service added to the catalog.')
    await page.getByRole('button', { name: 'Back to catalog' }).click()
    for (const [name, minutes, prep] of [
      ['Battery assessment', '15', 'Charge your device before arrival'],
      ['Laptop diagnostics', '45', 'Bring your power adapter\nBack up your files'],
    ]) {
      await page.getByRole('button', { name: 'Create offering' }).click()
      await page.getByLabel('Service name').fill(name)
      await page.getByLabel('Duration in minutes').fill(minutes)
      await page.getByLabel('Preparation checklist').fill(prep)
      await page.getByRole('button', { name: 'Add service' }).click()
      await expect(page.getByRole('status')).toHaveText('Service added to the catalog.')
      await page.getByRole('button', { name: 'Back to catalog' }).click()
    }
    const newCustomer = await request.post(gateway + '/auth/register', {headers, data: {email: 'arrival@example.test', password}})
    expect(newCustomer.status()).toBe(201)
    const walkInCustomer = (await newCustomer.json()).userId
    await page.getByRole('button', { name: 'Walk-in intake' }).click()
    await inspect('walk-in')
    await page.getByLabel('Customer ID', {exact:true}).fill(walkInCustomer)
    await page.getByRole('button', {name:'Confirm walk-in'}).click()
    await expect(page.getByText('Walk-in registered', {exact:true})).toBeVisible()
    await inspect('waiting')
    await page.getByRole('button', {name:'Back to catalog'}).click()
    await inspect('owner')
    await page.getByRole('button', { name: 'Collapse sidebar' }).press('Enter')
    await expect(page.getByRole('button', { name: 'Expand sidebar' })).toHaveAttribute('aria-expanded', 'false')
    await page.getByRole('button', { name: 'Expand sidebar' }).press('Enter')
    await page.getByLabel('Sort services').selectOption('duration')
    await expect(page.locator('.service-card').first()).toContainText('Battery assessment')
    await expect(page.locator('.summary strong').first().locator('[aria-hidden]')).toHaveText('3')
    await page.getByRole('searchbox').fill('unavailable')
    await expect(page.getByText('No matching services')).toBeVisible()
    await page.getByRole('searchbox').fill('')
    await page.getByRole('button', { name: 'Sign out' }).click()
    await stop(firstBusiness)
    const interrupted = await request.get(gateway + '/offerings', {headers})
    expect(interrupted.status()).toBe(503)
    expect(interrupted.headers()['retry-after']).toBeTruthy()
    expect(interrupted.headers()['content-type']).toContain('application/problem+json')
    expect((await interrupted.json()).traceId).toBe(interrupted.headers()['x-correlation-id'])
    const restarted = business(false)
    await ready(restarted, 'http://localhost:15002/health/ready')
    await signIn('customer@example.test', businessId)
    await expect(page.getByText('Device consultation', { exact: true })).toBeVisible()
    await inspect('customer')
    await page.getByRole('button', { name: /Device consultation/ }).focus()
    await page.keyboard.press('Enter')
    await expect(page.getByRole('heading', { name: 'Preparation checklist' })).toBeVisible()
    await inspect('detail')
    await expect(page.getByRole('button', { name: 'Add service' })).toHaveCount(0)
    const customer = await request.post(gateway + '/auth/token', {
      data: { login: 'customer@example.test', password, businessId },
    })
    const customerHeaders = { Authorization: 'Bearer ' + (await customer.json()).accessToken }
    const list = await request.get(gateway + '/offerings', { headers: customerHeaders })
    const items = (await list.json()).items as { offeringId: string }[]
    expect(items).toHaveLength(3)
    expect(items.filter((item) => item.offeringId === offering.offeringId)).toHaveLength(1)
    expect(
      (await request.post(gateway + '/offerings', { headers: customerHeaders, data: {} })).status(),
    ).toBe(403)
    expect(
      (
        await request.get('http://localhost:15000/internal/v1/offerings/' + randomUUID(), { headers })
      ).status(),
    ).toBe(404)
    await page.getByRole('button', {name:'Choose arrival time'}).focus()
    await page.keyboard.press('Enter')
    await expect(page.getByLabel('Service', {exact:true})).toHaveValue(offering.offeringId)
    await expect(page.getByLabel('Before arrival')).toContainText('Before you arrive')
    const date = new Date(Date.now() + 86400000).toISOString().slice(0,10)
    // Fail one availability read without replaying the booking command.
    await expect(page.locator('.visit-panel')).toHaveAttribute('aria-busy', 'false')
    const requestedDay = (url: URL) => url.pathname === '/api/v1/windows' && url.searchParams.get('date') === date
    await page.route(requestedDay, route => route.fulfill({
      status: 503, contentType: 'application/problem+json', body: JSON.stringify({ code: 'dependency_unavailable' }),
    }), { times: 1 })
    await page.getByLabel('Arrival date').fill(date)
    await expect(page.getByRole('button', { name: 'Book arrival' })).toBeDisabled()
    const refresh = page.getByRole('button', { name: 'Refresh availability' })
    await expect(refresh).toBeVisible()
    await refresh.click()
    const slots = page.getByLabel(/Available arrival windows/)
    await expect(slots.locator('option')).toHaveCount(17)
    await page.getByLabel('Service', {exact:true}).selectOption(offering.offeringId)
    await slots.selectOption({index:1})
    await expect(page.getByText(/This reserves arrival only/)).toBeVisible()
    await inspect('booking')
    let saves = 0
    await page.route('**/api/v1/visits/bookings', async route => {
      saves++
      await pause(250)
      await route.continue()
    })
    const saved = page.waitForResponse(r => r.url().endsWith('/visits/bookings') && r.status() === 201)
    await page.getByRole('button', {name:'Book arrival'}).click()
    await expect(page.getByRole('button',{name:'Book arrival'})).toBeDisabled()
    const confirmation = await saved
    expect(saves).toBe(1)
    await page.unroute('**/api/v1/visits/bookings')
    const booked = await confirmation.json()
    expect(booked.state).toBe('Booked')
    await expect(page.getByText('Arrival reserved', {exact:true})).toBeVisible()
    await inspect('reserved')
    const intakeHeaders = {...customerHeaders, 'Idempotency-Key': (await confirmation.request().headerValue('idempotency-key'))!}
    const input = confirmation.request().postDataJSON()
    await stop(firstQueue)
    const recoveredQueue = queue()
    await ready(recoveredQueue, 'http://localhost:15003/health/ready')
    await stop(restarted)
    const retry = await request.post(gateway + '/visits/bookings', {headers:intakeHeaders, data:input})
    expect(retry.status()).toBe(201)
    expect(await retry.json()).toEqual(booked)
    expect(retry.headers().etag).toBe('"1"')
    expect((await request.post(gateway + '/visits/bookings', {headers:intakeHeaders, data:{...input, offeringId:randomUUID()}})).status()).toBe(409)
    await ready(business(false), 'http://localhost:15002/health/ready')
    // Readiness probes cover the local store. Wait for the authenticated directory path too.
    await expect.poll(async () => (await request.get('http://localhost:15002/internal/v1/offerings/' + offering.offeringId, {headers:customerHeaders})).status()).toBe(200)
    const visitUrl = gateway + '/visits/' + booked.visitId
    expect((await request.get(visitUrl)).status()).toBe(401)
    expect(await (await request.get(visitUrl, {headers:customerHeaders})).json()).toEqual(booked)
    expect((await (await request.get(gateway+'/visits/mine', {headers:customerHeaders})).json()).visit).toEqual(booked)
    expect((await request.post(gateway+'/visits/walk-ins', {headers:intakeHeaders,data:{offeringId:offering.offeringId,customerId:walkInCustomer}})).status()).toBe(403)
    expect((await request.post(gateway+'/visits/bookings', {headers, data:input})).status()).toBe(403)
    const freshHeaders = {...customerHeaders, 'Idempotency-Key':randomUUID()}
    expect((await request.post(gateway+'/visits/bookings', {headers:freshHeaders,data:{...input,startUtc:date+'T09:01:00Z'}})).status()).toBe(400)
    expect((await request.post(gateway+'/visits/bookings', {headers:freshHeaders,data:{...input,customerId:walkInCustomer}})).status()).toBe(400)
    const arrival = await request.post(gateway+'/auth/token',{data:{businessId,login:'arrival@example.test',password}})
    const arrivalHeaders = {Authorization:'Bearer '+(await arrival.json()).accessToken}
    expect((await request.get(visitUrl, {headers:arrivalHeaders})).status()).toBe(404)
    expect((await (await request.get(gateway+'/visits/mine', {headers:arrivalHeaders})).json()).visit.state).toBe('Waiting')
    const inbox = async (auth: Record<string,string>) => {
      const response = await request.get(gateway + '/notifications', {headers:auth})
      expect(response.status()).toBe(200)
      return (await response.json()).items as {visitId:string; visitVersion:number; state:string}[]
    }
    expect((await request.get(gateway + '/notifications',{headers})).status()).toBe(403)
    if (live) {
      await expect.poll(async () => (await inbox(customerHeaders)).map(i => i.visitId), {timeout:15000}).toEqual([booked.visitId])
      expect((await inbox(arrivalHeaders)).map(i => i.visitId)).toEqual([(await (await request.get(gateway+'/visits/mine', {headers:arrivalHeaders})).json()).visit.visitId])
    }
    const secondOwner = await request.post(gateway+'/auth/token',{data:{businessId:other,login:'second@example.test',password}})
    const foreignHeaders = {Authorization:'Bearer '+(await secondOwner.json()).accessToken, 'Idempotency-Key':randomUUID()}
    expect((await request.get(visitUrl, {headers:foreignHeaders})).status()).toBe(404)
    expect((await request.post(gateway+'/visits/walk-ins', {headers:foreignHeaders,data:{offeringId:offering.offeringId,customerId:walkInCustomer}})).status()).toBe(404)
    expect((await (await request.get(gateway+'/windows?date='+date,{headers:foreignHeaders})).json()).items).toHaveLength(16)
    await page.getByRole('button', { name: 'Sign out' }).click()
    await signIn('second@example.test', other)
    await expect(page.getByText('No services have been added yet.')).toBeVisible()
    await page.reload()
    await expect(page.getByRole('button', { name: 'Sign in', exact: true })).toBeVisible()
    await signIn('staff@example.test', businessId)
    await page.getByRole('button', {name:'Walk-in intake'}).click()
    await expect(page.getByRole('button', {name:'Confirm walk-in'})).toBeVisible()
    await expect(page.getByRole('button', {name:'New service'})).toHaveCount(0)
    const service = await request.post(gateway+'/offerings', {headers:foreignHeaders, data:{name:'Consultation',durationMinutes:20,checklist:[]}})
    expect(service.status()).toBe(201)
    const raceInput = { offeringId:(await service.json()).offeringId, startUtc:input.startUtc }
    async function competitor(login: string) {
      const account = await request.post(gateway+'/auth/register',{headers:foreignHeaders,data:{email:login,password}})
      expect(account.status()).toBe(201)
      const token = await request.post(gateway+'/auth/token',{data:{businessId:other,login,password}})
      expect(token.status()).toBe(200)
      return {Authorization:'Bearer '+(await token.json()).accessToken, 'Idempotency-Key':randomUUID()}
    }
    const competitors = await Promise.all(['first@race.test','second@race.test'].map(competitor))
    const race = await Promise.all(competitors.map(h => request.post(gateway+'/visits/bookings',{headers:h,data:raceInput})))
    expect(race.map(r=>r.status()).sort()).toEqual([201,409])
    expect((await race.find(r=>r.status()===409)!.json()).code).toBe('window_taken')
    // Advance only Queue's business clock to the actual booked window. JWT time stays real.
    async function queueAt(instant: string) {
      const host = backend('../tests', 'Turnora.Queue.BrowserHost', 15003, {
        TestInstant: instant, ...broker, ConnectionStrings__Queue: 'Data Source=' + join(dir, 'queue.db'),
      })
      await ready(host, 'http://localhost:15003/health/ready')
      return host
    }
    await stop(recoveredQueue)
    let releaseRead!: () => void
    const readGate = new Promise<void>(resolve => { releaseRead = resolve })
    await page.route('**/api/v1/queue', async route => { await readGate; await route.continue() }, {times:1})
    await page.getByRole('button', { name: 'Queue board' }).click()
    await expect(page.getByText('Loading counter status…')).toBeVisible()
    releaseRead()
    await expect(page.getByRole('alert')).toBeVisible()
    const inWindow = await queueAt(input.startUtc)
    const command = (path: string, auth: Record<string,string>, version?: number, key = randomUUID()) =>
      request.post(gateway + path, { headers: { ...auth, 'Idempotency-Key': key,
        ...(version ? { 'If-Match': '"' + version + '"' } : {}) }, data: {} })
    const target = '/visits/' + booked.visitId
    expect((await request.get(gateway+'/queue')).status()).toBe(401)
    expect((await request.get(gateway+'/queue',{headers:customerHeaders})).status()).toBe(403)
    for (const path of ['/check-in','/complete','/no-show']) {
      expect((await command(target+path, customerHeaders, 1)).status()).toBe(403)
      expect((await command(target+path, foreignHeaders, 1)).status()).toBe(404)
    }
    expect((await command(target+'/cancel', arrivalHeaders, 1)).status()).toBe(404)
    expect((await command(target+'/cancel', foreignHeaders, 1)).status()).toBe(404)
    expect((await command(target+'/check-in', headers)).status()).toBe(428)
    const stale = await command(target+'/check-in', headers, 2)
    expect(stale.status()).toBe(412)
    expect((await stale.json()).code).toBe('stale_version')
    expect((await command('/queue/dispatch',customerHeaders)).status()).toBe(403)
    expect((await command('/queue/dispatch',foreignHeaders)).status()).toBe(409)

    if (live) {
      const winner = race.findIndex(r => r.status() === 201)
      await expect.poll(async () => (await inbox(competitors[winner])).length, {timeout:15000}).toBe(1)
      expect(await inbox(competitors[1-winner])).toEqual([])
      const notices = await Promise.all([listen(headers), listen(arrivalHeaders), listen(customerHeaders), listen(foreignHeaders)])
      await page.getByRole('button', {name:'Refresh queue'}).click()
      await expect(page.locator('.link-Live')).toBeVisible()
      expect((await command(target+'/check-in', headers, 1)).status()).toBe(200)
      await expect.poll(() => notices[2].length, {timeout:10000}).toBe(2)
      await expect.poll(() => notices[0].length).toBe(1)
      await expect.poll(() => notices[1].length).toBe(1)
      expect(notices).toEqual([['board'],['queue'],['queue','private:'+booked.visitId],[]])
      await Promise.all(observers.map(socket => socket.stop()))
    } else {
    await page.getByRole('button', {name:'Refresh queue'}).click()
    await page.getByRole('button', { name: 'Confirm check-in' }).click()
    await page.getByRole('dialog').getByRole('button', { name: 'Confirm', exact: true }).click()
    }
    await expect(page.getByText('Token 2 · Device consultation')).toBeVisible({timeout:8000})
    await expect(page.locator('.link-Live')).toBeVisible({ timeout: 12000 })
    await inspect('queue-board')
    const activeCommand = page.waitForResponse(r => r.url().endsWith('/queue/dispatch') && r.status() === 200)
    await page.getByRole('button', { name: 'Call next and start service' }).click()
    await page.getByRole('dialog').getByRole('button', { name: 'Confirm', exact: true }).click()
    const dispatch = await activeCommand
    const trace = await dispatch.headerValue('x-correlation-id')
    expect(trace).toMatch(/^[0-9a-f]{32}$/)
    if (process.env.OTEL_EXPORTER_OTLP_ENDPOINT) console.info('Dispatch trace ' + trace)
    const firstActive = await dispatch.json()
    expect(firstActive.tokenNumber).toBe(1)
    const replayKey = (await dispatch.request().headerValue('idempotency-key'))!
    const staffAuthorization = (await dispatch.request().headerValue('authorization'))!
    const duplicate = await request.post(gateway+'/queue/dispatch', {headers:{Authorization:staffAuthorization,'Idempotency-Key':replayKey},data:{}})
    expect(duplicate.status()).toBe(200)
    expect(await duplicate.json()).toEqual(firstActive)
    expect((await command('/queue/dispatch', headers)).status()).toBe(409)
    await page.getByRole('button', { name: 'Sign out' }).click()
    await signIn('customer@example.test', businessId)
    await page.getByRole('button', { name: 'My visit' }).click()
    await expect(page.getByText('1 ahead', { exact: true })).toBeVisible()
    await expect(page.getByText('Token 2', {exact:true})).toBeVisible()
    await expect(page.getByText('Estimated wait · ' + firstActive.offeringSnapshot.durationMinutes + ' min', {exact:true})).toBeVisible()
    await expect(page.locator('.link-Live')).toBeVisible({timeout:12000})
    await inspect('queue-tracker')
    expect((await command('/visits/'+firstActive.visitId+'/complete', headers, firstActive.version)).status()).toBe(200)
    const next = await command('/queue/dispatch', headers)
    expect(next.status()).toBe(200)
    expect((await next.json()).visitId).toBe(booked.visitId)
    if (!live) await page.clock.fastForward(16000)
    await expect(page.locator('.flow-status')).toHaveText('In service', {timeout:9000})
    if (live) {
      await expect.poll(async () => (await inbox(customerHeaders)).map(i => i.visitVersion).sort()).toEqual([1,2,3])
      await page.getByText('Recent visit updates').click()
      await expect(page.locator('.visit-history li')).toHaveCount(3, {timeout:18000})
    }
    await inspect('at-counter')
    await page.getByRole('button', { name:'Sign out' }).click()
    await signIn('staff@example.test', businessId)
    await page.getByRole('button', { name:'Queue board' }).click()
    await expect(page.locator('.link-Live')).toBeVisible()
    if (live) {
      // With an external disposable broker controller, pause AMQP across the commit.
      // The browser test never issues administrative broker commands.
      const outage = process.env.TURNORA_TEST_OUTAGE
      const brokerStatus = async () => (await request.get('http://localhost:15003/health/broker')).status()
      if (outage) {
        await expect.poll(brokerStatus, {timeout:15000}).toBe(200)
        console.info('Pause the disposable AMQP fixture now.')
        await expect.poll(brokerStatus, {timeout:45000}).toBe(503)
        expect((await request.get('http://localhost:15003/health/ready')).status()).toBe(200)
        expect((await request.get('http://localhost:15004/health/ready')).status()).toBe(200)
      }
      await stop(notifier)
      await expect(page.locator('.link-Reconnecting, .link-Polling')).toBeVisible()
      const completed = await command(target+'/complete', headers, 3)
      expect(completed.status()).toBe(200)
      if (outage) {
        expect(await brokerStatus()).toBe(503)
        const subject = race.findIndex(r => r.status() === 409)
        const actor = competitors[subject]
        const customerId = (await (await request.get(gateway+'/auth/me',{headers:actor})).json()).userId
        const visitIds: string[] = []
        for (let i = 0; i < 10; i++) {
          const walk = await request.post(gateway+'/visits/walk-ins', {
            headers:{...foreignHeaders,'Idempotency-Key':randomUUID()},
            data:{customerId, offeringId:raceInput.offeringId},
          })
          expect(walk.status()).toBe(201)
          const visit = await walk.json()
          visitIds.push(visit.visitId)
          expect((await command('/visits/'+visit.visitId+'/cancel',actor,1)).status()).toBe(200)
        }
        expect(await brokerStatus()).toBe(503)
        console.info('Outbox backlog ready for broker recovery.')
        await expect.poll(brokerStatus, {timeout:90000}).toBe(200)
        notifier = notification()
        await ready(notifier, 'http://localhost:15004/health/ready')
        await expect.poll(async () => (await inbox(actor)).length, {timeout:55000}).toBe(20)
        const recovered = await inbox(actor)
        for (const id of visitIds)
          expect(recovered.filter(i => i.visitId === id).map(i => i.visitVersion).sort()).toEqual([1,2])
        console.info('Recovered 20 visit versions across ten visits.')
      }
      await page.clock.fastForward(16000)
      await expect(page.getByRole('heading', { name:'Closed today 2' })).toBeVisible()
      if (!outage) {
        notifier = notification()
        await ready(notifier, 'http://localhost:15004/health/ready')
      }
      await page.clock.fastForward(12000)
      await expect(page.locator('.link-Live')).toBeVisible({ timeout:15000 })
      await expect.poll(async () => (await inbox(customerHeaders)).map(i => i.visitVersion).sort(), {timeout:12000}).toEqual([1,2,3,4])
      await expect.poll(async () => (await (await request.get('http://localhost:15003/health/outbox')).json()).oldestPendingSeconds).toBe(0)
    } else {
      await page.getByRole('button', { name:'Complete service' }).click()
      await page.getByRole('dialog').getByRole('button', {name:'Confirm',exact:true}).click()
    }
    await expect(page.getByRole('heading', { name:'Closed today 2' })).toBeVisible()
    await inspect('closed-today')

    // A second tenant's unclaimed reservation closes only after the window ends.
    await stop(inWindow)
    await queueAt(booked.reservedEndUtc)
    const winner = await race.find(r => r.status() === 201)!.json()
    const missed = await command('/visits/'+winner.visitId+'/no-show', foreignHeaders, 1)
    expect(missed.status()).toBe(200)
    expect((await missed.json()).state).toBe('NoShow')
    const newWalkIn = await request.post(gateway+'/visits/walk-ins', {headers:{...headers,'Idempotency-Key':randomUUID()},
      data:{customerId:booked.customerId,offeringId:offering.offeringId}})
    expect(newWalkIn.status()).toBe(201)
    if (live) {
      await expect(page.getByRole('heading', {name:'Waiting 1'})).toBeVisible({timeout:9500})
      const winnerIndex = race.findIndex(r => r.status() === 201)
      await expect.poll(async () => (await inbox(competitors[winnerIndex])).map(n => n.state).sort(),{timeout:13000}).toEqual(['Booked','NoShow'])
    }
    await page.getByRole('button', {name:'Sign out'}).click()
    await signIn('customer@example.test', businessId)
    await page.getByRole('button', {name:'My visit'}).click()
    await page.getByRole('button', {name:'Cancel visit'}).click()
    await page.getByRole('dialog').getByRole('button', {name:'Go back'}).click()
    await expect(page.locator('.flow-status').filter({hasText:'Waiting'})).toBeVisible()
    await page.getByRole('button', {name:'Cancel visit'}).click()
    await page.getByRole('dialog').getByRole('button', {name:'Confirm', exact:true}).click()
    await expect(page.locator('.flow-status').filter({hasText:'Cancelled'})).toBeVisible()
    if (live) {
      await expect.poll(async () => (await inbox(customerHeaders)).length, {timeout:18000}).toBe(6)
      await page.getByText('Recent visit updates').click()
      await expect(page.locator('.visit-history li')).toHaveCount(6,{timeout:18000})
      await expect(page.locator('.visit-history li strong').filter({hasText:'Completed'})).toHaveCount(1)
      const firstPage = await (await request.get(gateway+'/notifications?limit=1', {headers:customerHeaders})).json()
      const cursor = encodeURIComponent(firstPage.nextCursor)
      expect((await request.get(gateway+'/notifications?cursor='+cursor,{headers:arrivalHeaders})).status()).toBe(400)
      expect((await request.get(gateway+'/notifications?cursor='+cursor,{headers:customerHeaders})).status()).toBe(200)
    }
    const negotiate = 'http://localhost:15000/hubs/v1/flow/negotiate?negotiateVersion=1'
    expect((await request.post(negotiate,{headers:{...customerHeaders,Origin:'https://invalid.example'}})).status()).toBe(403)
    expect((await request.post(gateway+'/auth/logout', {headers:customerHeaders})).status()).toBe(204)
    expect((await request.get(gateway+'/notifications',{headers:customerHeaders})).status()).toBe(401)
    expect((await request.post(negotiate,{headers:customerHeaders})).status()).toBe(401)
    await expect(listen(customerHeaders)).rejects.toThrow()
    expect((await request.get('http://localhost:15004/api/v1/notifications/',{headers:customerHeaders})).status()).toBe(401)
    expect(errors).toEqual([])
  } finally {
    await Promise.all(observers.map(socket => socket.stop()))
    for (const child of hosts.reverse()) await stop(child)
    await removeFixture(dir)
  }
})
