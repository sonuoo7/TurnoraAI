import { expect, test } from '@playwright/test'
import { spawn, type ChildProcess } from 'node:child_process'
import { generateKeyPairSync, randomBytes, randomUUID } from 'node:crypto'
import { mkdir, mkdtemp, readdir, rmdir, unlink, writeFile } from 'node:fs/promises'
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
  for (const port of [5000, 5001, 5002, 5003, 5173]) await requireFree(port)
  const web = process.cwd()
  const evidence = resolve(web, '../../../docs/codex-evidence/phase-05-screens')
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
      if (['booking', 'walk-in', 'reserved', 'waiting'].includes(screen)) await page.screenshot({
        path: join(evidence, screen + '-' + width + '.png'),
        mask: [page.locator('.customer-id code')],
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
  const businessId = randomUUID()
  const other = randomUUID()
  const password = randomBytes(24).toString('base64url')
  const publicKey = join(dir, 'public.pem')
  const privateKey = join(dir, 'private.pem')
  const gateway = 'http://localhost:5000/api/v1'
  const environment = Object.fromEntries(
    Object.entries(process.env).filter(
      ([k]) => !/^(identity__|business__|queue__|services__|jwt__|connectionstrings__)/i.test(k),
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
  function backend(path: string, name: string, port: number, extra = {}) {
    const cwd = join(src, path, name)
    return start(
      'dotnet',
      [join(cwd, 'bin/Debug/net9.0', name + '.dll'), '--urls', 'http://localhost:' + port],
      cwd,
      { ASPNETCORE_ENVIRONMENT: 'Development', Jwt__PublicKeyPath: publicKey, ...extra },
    )
  }
  function business(provision = true) {
    return backend('Services/Business', 'Turnora.Business.Api', 5002, {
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
    const identity = backend('Services/Identity', 'Turnora.Identity.Api', 5001, {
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
    const queue = () => backend('Services/Queue', 'Turnora.Queue.Api', 5003, {
      ConnectionStrings__Queue: 'Data Source=' + join(dir, 'queue.db'),
      Queue__Counters__0__BusinessId: businessId,
      Queue__Counters__1__BusinessId: other,
    })
    const firstQueue = queue()
    const firstBusiness = business()
    const proxy = backend('Gateway', 'Turnora.Gateway', 5000)
    const vite = start(process.execPath, [join(web, 'node_modules/vite/bin/vite.js')], web)
    await Promise.all([
      ready(firstQueue, 'http://localhost:5003/health/ready'),
      ready(identity, 'http://localhost:5001/health/ready'),
      ready(firstBusiness, 'http://localhost:5002/health/ready'),
      ready(proxy, 'http://localhost:5000/health/ready'),
      ready(vite, 'http://localhost:5173/catalog'),
    ])
    expect((await request.get(gateway + '/offerings')).status()).toBe(401)
    const spec = await (await request.get('http://localhost:5002/openapi/v1.json')).json()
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
    await expect(page).toHaveURL('http://localhost:5173/')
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
        await request.get('http://localhost:5002/internal/v1/offerings/' + offering.offeringId, { headers })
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
    const restarted = business(false)
    await ready(restarted, 'http://localhost:5002/health/ready')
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
        await request.get('http://localhost:5000/internal/v1/offerings/' + randomUUID(), { headers })
      ).status(),
    ).toBe(404)
    await page.getByRole('button', {name:'My visit'}).click()
    const date = new Date(Date.now() + 86400000).toISOString().slice(0,10)
    await page.getByLabel('Arrival date').fill(date)
    const slots = page.getByLabel(/Available arrival windows/)
    await expect(slots.locator('option')).toHaveCount(17)
    await page.getByLabel('Service', {exact:true}).selectOption(offering.offeringId)
    await slots.selectOption({index:1})
    await inspect('booking')
    const saved = page.waitForResponse(r => r.url().endsWith('/visits/bookings') && r.status() === 201)
    await page.getByRole('button', {name:'Book arrival'}).click()
    const confirmation = await saved
    const booked = await confirmation.json()
    expect(booked.state).toBe('Booked')
    await expect(page.getByText('Arrival reserved', {exact:true})).toBeVisible()
    await inspect('reserved')
    const intakeHeaders = {...customerHeaders, 'Idempotency-Key': (await confirmation.request().headerValue('idempotency-key'))!}
    const input = confirmation.request().postDataJSON()
    await stop(firstQueue)
    await ready(queue(), 'http://localhost:5003/health/ready')
    await stop(restarted)
    const retry = await request.post(gateway + '/visits/bookings', {headers:intakeHeaders, data:input})
    expect(retry.status()).toBe(201)
    expect(await retry.json()).toEqual(booked)
    expect(retry.headers().etag).toBe('"1"')
    expect((await request.post(gateway + '/visits/bookings', {headers:intakeHeaders, data:{...input, offeringId:randomUUID()}})).status()).toBe(409)
    await ready(business(false), 'http://localhost:5002/health/ready')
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
    expect(errors).toEqual([])
  } finally {
    for (const child of hosts.reverse()) await stop(child)
    await removeFixture(dir)
  }
})
