/* Run against a private snapshot in a temporary working directory. No network or dev server. */
const { chromium } = require('playwright')
const fs = require('node:fs'),
  path = require('node:path'),
  assert = require('node:assert/strict')
const dir = path.resolve(__dirname, '../web/dist')
const packet =
  process.argv[2] === '--sample'
    ? require('./sample.cjs')
    : JSON.parse(fs.readFileSync(process.argv[2], 'utf8'))
const origin = 'https://team-progress.invalid'
const csp =
  "default-src 'none'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; connect-src 'none'; base-uri 'none'; object-src 'none'; form-action 'none'; frame-ancestors 'none'"
const failures = []
async function run(browser) {
  const page = await browser.newPage({
    viewport: { width: 1440, height: 900 },
    reducedMotion: 'reduce',
  })
  page.setDefaultTimeout(4000)
  page.on('pageerror', (err) => {
    console.error('Page error', err)
    failures.push(err.message)
  })
  page.on('console', (msg) => {
    if (['warning', 'error'].includes(msg.type()))
      console.error(msg.type(), msg.text().slice(0, 200))
  })
  await page.route('**/*', (route) => {
    const url = new URL(route.request().url())
    const filename = path.join(dir, url.pathname)
    if (url.origin !== origin || !filename.startsWith(dir + path.sep)) {
      failures.push('Nonlocal request')
      return route.abort()
    }
    if (!fs.existsSync(filename)) return route.fulfill({ status: 404 })
    return route.fulfill({ path: filename, headers: { 'content-security-policy': csp } })
  })
  await page.addInitScript((seed) => {
    const handlers = new Set()
    window.deliver = (data) => {
      window.packet = data
      for (const callback of handlers) callback({ data: structuredClone(data) })
    }
    window.commands = []
    window.chrome = window.chrome || {}
    window.chrome.webview = {
      postMessage(msg) {
        window.commands.push(msg)
        if (msg.type === 'ready') window.deliver(seed)
        if (msg.type === 'refresh') window.deliver(window.packet)
        if (msg.type === 'assets' && window.mockLibrary)
          queueMicrotask(() => {
            const data = {
              kind: 'library',
              id: msg.id,
              scope: msg.scope,
              library: window.mockLibrary,
            }
            for (const callback of handlers) callback({ data: structuredClone(data) })
          })
      },
      addEventListener: (event, callback) => handlers.add(callback),
      removeEventListener: (event, callback) => handlers.delete(callback),
    }
  }, packet)
  const button = (name) => page.getByRole('button', { name, exact: true }).first()
  const nav = async (name) =>
    page
      .locator('[data-slot=sidebar]')
      .first()
      .getByRole('button', { name, exact: true })
      .first()
      .click()
  const tab = (name) => page.getByRole('tab', { name, exact: true })
  const snap = async (name) => page.screenshot({ path: name + '.png', animations: 'disabled' })
  const desk = page.locator('[data-page]')
  const sheet = page.locator('[data-slot=sheet-content]')
  const open = async (locator) => {
    await locator.first().click()
    await sheet.waitFor()
  }
  const close = async () => {
    await page.keyboard.press('Escape')
    await sheet.waitFor({ state: 'hidden' })
  }
  const size = async (width, height) => {
    await page.setViewportSize({ width, height })
    await page.evaluate(
      () => new Promise((r) => requestAnimationFrame(() => requestAnimationFrame(r)))
    )
  }
  const readout = async () =>
    console.log(
      await page.evaluate(() => ({
        w: innerWidth,
        h: innerHeight,
        body: [document.body.scrollWidth, document.body.scrollHeight],
        boxes: [...document.querySelectorAll('[data-slot=card]')].map((x) => [
          x.offsetWidth,
          x.offsetHeight,
        ]),
        startup: performance.getEntriesByType('paint').map((p) => [p.name, p.startTime]),
        nodes: document.querySelectorAll('*').length,
      }))
    )
  await page.goto(origin + '/index.html')
  await desk.waitFor()
  await snap('home')
  await readout()
  if (process.argv.includes('--graph'))
    await require('./browser-graph.cjs')({ page, packet, nav, button, close, snap, size, desk })
  if (process.argv.includes('--screens')) {
    await size(1280, 720)
    await snap('home-1280')
    await size(820, 540)
    await snap('home-mini')
    await readout()
    await size(1440, 900)
    await page.locator('[data-member]').first().click()
    await snap('team')
    await page.locator('[data-person]').first().click()
    await tab('按岗位').click()
    await snap('roles')
    await nav('任务列表')
    await snap('tasks')
    await open(page.locator('[data-task]'))
    await snap('task')
    if (await page.getByRole('tab', { name: /^工序/ }).count()) {
      await page.getByRole('tab', { name: /^工序/ }).click()
      await snap('steps')
    }
    await close()
    await nav('进度记录')
    await snap('activity')
    await nav('项目概览')
    await page.keyboard.press('Control+k')
    await snap('search')
    await page.keyboard.press('Escape')
    await button('切换主题').click()
    await snap('dark')
    await button('切换主题').click()
    await page.locator('html:not(.dark)').waitFor()
  }
  if (process.argv.includes('--status'))
    await require('./browser-status.cjs')({ page, packet, nav, button, tab, snap, size })
  if (process.argv.includes('--updates'))
    await require('./browser-updates.cjs')({
      page,
      packet,
      nav,
      button,
      tab,
      sheet,
      close,
      snap,
      size,
    })
  if (process.argv.includes('--check')) {
    await checkTaskOrder({ page, packet, nav, button })
    await check({ page, packet, nav, button, tab, sheet, open, close, snap, size, desk })
  }
  assert.deepEqual(failures, [])
}

async function checkTaskOrder({ page, packet, nav, button }) {
  const now = Date.now()
  const fixture = structuredClone(packet)
  const make = (id, created, updated) => ({
    ...fixture.data.tasks[0],
    id,
    title: '样例任务 ' + id,
    state: 'active',
    updated: now + updated,
    history: [{ action: 'new', at: now + created, note: '' }],
    changes: '',
    submission: undefined,
    stages: [],
    events: [],
    reports: [],
    assigned: [],
  })
  const old = make('T-001', -9000, -2000)
  Object.assign(old, { state: 'done', changes: '旧版交付' })
  const fresh = make('T-1000', -1000, -1000)
  const tied = make('T-999', -1000, -1000)
  const revised = make('T-010', -8000, 0)
  fixture.data.tasks = [old, tied, revised, fresh]
  const items = fixture.data.tasks.map((t, i) => ({
    id: 'f' + i,
    path: 'art/' + t.id + '.png',
    title: t.title,
    kind: '原画',
    medium: '立绘',
    label: i === 0 ? '正式选稿' : '新版',
    edition: '',
    format: 'PNG',
    preview: 'source',
    tasks: [t.id],
    at: t.updated,
    bytes: 42,
    note: '',
    poster: '',
    rig: '',
    textures: [],
    historical: false,
    origins: [
      {
        task: t.id,
        source: i === 0 ? 'submission' : 'stage',
        step: '',
        stage: '',
        at: t.updated,
      },
    ],
  }))
  // Category selection is only shown when multiple types are available.
  items.push({ ...items[0], id: 'guide', kind: '文档', path: 'art/guide.txt', format: 'TXT' })
  await page.evaluate(
    ({ fixture, items }) => {
      window.mockLibrary = { items, warnings: [] }
      window.deliver(fixture)
    },
    { fixture, items }
  )
  await nav('任务列表')
  const sort = page.getByLabel('任务排序')
  const checkRows = async (expected, outputs = false) => {
    const key = outputs ? 'data-task-output' : 'data-task'
    const rows = page.locator(outputs ? '[data-task-output]' : 'tbody [data-task]')
    await rows.first().waitFor()
    assert.deepEqual(
      await rows.evaluateAll((els, k) => els.map((e) => e.getAttribute(k)), key),
      expected.map((t) => t.id)
    )
  }
  const updated = [revised, fresh, tied, old]
  const created = [fresh, tied, revised, old]
  await checkRows(updated)
  assert.equal(await sort.inputValue(), '更新')
  assert.equal(await page.locator('th[aria-sort=descending]').innerText(), '更新')
  assert.equal(
    await page.locator('tbody tr:first-child time:visible').getAttribute('datetime'),
    new Date(now).toISOString()
  )
  await sort.selectOption('创建')
  await checkRows(created)
  await button('任务成果').click()
  await checkRows(created, true)
  await sort.selectOption('更新')
  await page.locator('[data-kind-row] [data-kind=原画]').click()
  await checkRows(updated, true)
  await button('任务进度').click()
  await page.locator('thead').getByRole('button', { name: '更新' }).click()
  await page.getByRole('menuitem', { name: '升序' }).click()
  await checkRows([...updated].reverse())
  await page.locator('thead').getByRole('button', { name: '更新' }).click()
  await page.getByRole('menuitem', { name: '恢复默认顺序' }).click()
  await checkRows(updated)
  old.updated = now + 1000
  await page.evaluate((p) => window.deliver(p), fixture)
  await page.waitForFunction(
    () => document.querySelector('tbody [data-task]')?.dataset.task === 'T-001'
  )
  await checkRows([old, revised, fresh, tied])
  await nav('项目概览')
  await page.evaluate((p) => {
    delete window.mockLibrary
    window.deliver(p)
  }, packet)
  console.log(
    'PASS default chronology, ties, time field, result category, sort reset and live updates'
  )
}

async function check({ page, packet, nav, button, tab, sheet, open, close, snap, size, desk }) {
  const tasks = packet.data.tasks
  const valid = tasks.filter((t) => t.state !== 'cancelled')
  const stepped = valid.filter((t) => t.stages.some((s) => s.state !== 'skipped'))
  const steps = stepped.flatMap((t) => t.stages).filter((s) => s.state !== 'skipped')
  const done = valid.filter((t) => t.state === 'done')
  const review = valid.filter((t) => t.state === 'review')
  const active = valid.filter((t) => t.state === 'active')
  const stuck = valid.filter(
    (t) =>
      t.state === 'blocked' ||
      (['active', 'review'].includes(t.state) &&
        t.stages.some(
          (s) =>
            s.state === 'blocked' &&
            !t.history.some((h) => ['resume', 'rework'].includes(h.action) && h.at > s.at)
        ))
  )
  const attention = Array.from(new Set([...stuck, ...review]))
  const send = (data) => page.evaluate((v) => window.deliver(v), data)
  const waitPage = (id) => page.locator('[data-page="' + id + '"] h1').waitFor()
  const visibleCount = async (expected) => {
    await page.locator('[data-count]').waitFor()
    await page.waitForFunction(
      (n) => document.querySelector('[data-count]')?.textContent === n + ' 项任务',
      expected
    )
    assert.equal(await page.locator('tbody [data-task]').count(), Math.min(expected, 10))
  }
  const attr = (selector, key) => page.locator(selector).first().getAttribute(key)
  const meter = async (key, done, total) => {
    const m = page
      .locator('[data-slot=card]')
      .filter({ has: page.locator('[data-metric=' + key + ']') })
      .getByRole('progressbar')
    assert.equal(Number(await m.getAttribute('aria-valuemax')), total)
    assert.equal(Number(await m.getAttribute('aria-valuenow')), done)
  }
  await waitPage('home')
  await meter('valid', done.length, valid.length)
  await meter('steps', steps.filter((s) => s.state === 'done').length, steps.length)
  for (const [key, list] of Object.entries({ valid, steps: stepped, active, attention })) {
    await page.locator('[data-metric=' + key + ']').click()
    await waitPage('tasks')
    await visibleCount(list.length)
    await nav('项目概览')
  }
  for (const [label, items] of [
    ['已完成', done],
    ['受阻与暂停', stuck],
    ['待复核', review],
  ]) {
    await nav(label)
    await waitPage('tasks')
    await visibleCount(items.length)
    await desk.getByRole('button', { name: '全部任务' }).click()
    await visibleCount(tasks.length)
  }
  console.log('PASS dashboard metrics, quick filters and cancelled/step denominators')
  const job = stepped.find((t) => t.reports.length > 0 && t.state === 'active')
  assert.ok(job)
  const find = page.getByRole('textbox', { name: '搜索任务', exact: true })
  await find.fill(job.id)
  await page.locator('tbody [data-task="' + job.id + '"]').waitFor()
  const before = await page.locator('tbody [data-task]').count()
  await open(page.locator('tbody [data-task="' + job.id + '"]'))
  assert.ok((await sheet.innerText()).includes(job.title))
  await sheet.getByRole('tab', { name: /^工序/ }).click()
  assert.equal(await sheet.locator('[data-state=active] h3').count(), job.stages.length)
  await sheet.getByRole('tab', { name: /^团队回报/ }).click()
  assert.ok((await sheet.innerText()).includes(job.reports[0].text))
  const changed = structuredClone(packet)
  changed.data.tasks.find((t) => t.id === job.id).reports[0].text = '即时更新样本'
  await send(changed)
  await sheet.getByText('即时更新样本', { exact: true }).waitFor()
  await close()
  assert.equal(await find.inputValue(), job.id)
  assert.equal(await page.locator('tbody [data-task]').count(), before)
  await send(packet)
  await find.fill('missing-xyz-123')
  await visibleCount(0)
  await button('重置').click()
  await visibleCount(tasks.length)
  if (tasks.length > 10) {
    await button('下一页').click()
    const second = await attr('tbody [data-task]', 'data-task')
    await send(changed)
    await page.waitForTimeout(100)
    assert.equal(await attr('tbody [data-task]', 'data-task'), second)
    await button('第一页').click()
  }
  await page.locator('button.border-dashed').first().click()
  await page.getByRole('option', { name: /进行中/ }).click()
  await page.keyboard.press('Escape')
  await visibleCount(active.length)
  await button('重置').click()
  await visibleCount(tasks.length)
  await page.locator('thead').getByRole('button', { name: '编号' }).click()
  await page.getByRole('menuitem', { name: '升序' }).click()
  assert.equal(await attr('tbody [data-task]', 'data-task'), tasks.map((t) => t.id).sort()[0])
  await button('显示列').click()
  await page.getByRole('menuitemcheckbox', { name: '更新' }).click()
  assert.equal(await page.locator('thead').getByRole('button', { name: '更新' }).count(), 0)
  await page.keyboard.press('Escape')
  console.log(
    'PASS task list, search, detail, stages, reports, sorting, column visibility, pagination and selection across refresh'
  )
  await send(packet)
  await nav('项目概览')
  await waitPage('home')
  const target = await attr('[data-member]', 'data-member')
  await page.locator('[data-member]').first().click()
  await waitPage('team')
  assert.equal(await attr('[aria-pressed=true]', 'data-person'), target)
  await tab('按成员').click()
  const members = new Map()
  for (const t of valid) {
    for (const { agent } of [...t.assigned, ...t.reports]) {
      if (!agent) continue
      if (!members.has(agent)) members.set(agent, new Set())
      members.get(agent).add(t.id)
    }
  }
  assert.equal(await page.locator('[data-person]').count(), members.size)
  const [agent, ids] = Array.from(members.entries()).sort((a, b) => b[1].size - a[1].size)[0]
  assert.ok(ids.size >= 3)
  const person = page
    .locator('[data-person]')
    .filter({ has: page.getByText(agent, { exact: true }) })
    .first()
  await person.click()
  const jobs = page.locator('[data-jobs] [data-task]')
  const visibleIds = await jobs.evaluateAll((rows) => rows.map((n) => n.dataset.task))
  assert.deepEqual(new Set(visibleIds), ids)
  const selectedName = await page.locator('[data-person-name]').textContent()
  await page.locator('[data-jobs]').evaluate((n) => (n.scrollTop = 110))
  const pos = await page.locator('[data-jobs]').evaluate((n) => n.scrollTop)
  await send(changed)
  await page.waitForTimeout(100)
  assert.equal(await page.locator('[data-person-name]').textContent(), selectedName)
  assert.equal(await page.locator('[data-jobs]').evaluate((n) => n.scrollTop), pos)
  await snap('team-many')
  await open(jobs)
  await close()
  await tab('按岗位').click()
  assert.ok((await page.locator('[data-person^="r:"]').count()) > 0)
  await nav('进度记录')
  await tab('回报').click()
  const logSearch = page.getByRole('searchbox', { name: '搜索进度记录' })
  await logSearch.fill(agent)
  assert.ok((await desk.locator('button').count()) > 4)
  await logSearch.fill('')
  await tab('工序').click()
  await button('加载更多').click()
  await tab('任务').click()
  await open(page.locator('[data-page=activity] .divide-y button'))
  await close()
  console.log(
    'PASS team directory, ' +
      ids.size +
      ' distinct jobs on one member, role view, retained scroll position and progress history'
  )
  await page.keyboard.press('Control+k')
  await page.locator('[cmdk-input]').fill(job.id)
  await page.locator('[cmdk-item]').filter({ hasText: job.id }).first().click()
  await sheet.waitFor()
  await close()
  await button('切换主题').click()
  await page.locator('html.dark').waitFor()
  assert.equal(await page.locator('html.dark').count(), 1)
  await button('切换主题').click()
  await page.keyboard.press('F5')
  await page.waitForFunction(() => window.commands.at(-1).type === 'refresh')
  await nav('项目概览')
  for (const [width, height] of [
    [1920, 1080],
    [1440, 900],
    [1366, 768],
    [1280, 720],
    [1100, 660],
    [1030, 620],
    [820, 540],
  ]) {
    await size(width, height)
    await page.waitForTimeout(210)
    await waitPage('home')
    const measure = await page.evaluate(() => {
      const cards = Array.from(document.querySelectorAll('[data-slot=card]'))
      const firstTask = document.querySelector('[data-task]')
      const firstMember = document.querySelector('[data-member]')
      return {
        outside: cards.some(
          (c) =>
            c.getBoundingClientRect().right > innerWidth + 1 ||
            c.scrollWidth > c.clientWidth + 1
        ),
        first: Math.max(
          firstTask.getBoundingClientRect().bottom,
          firstMember.getBoundingClientRect().bottom
        ),
        mainWidth: document.body.scrollWidth,
        top: cards.map((c) => c.offsetTop),
      }
    })
    assert.ok(
      !measure.outside && measure.mainWidth <= width && measure.first <= height,
      JSON.stringify([width, measure])
    )
    assert.equal(measure.top[4], measure.top[5])
    if (width < 1080) {
      const names = await page.locator('.nav-brief').evaluateAll((nodes) =>
        nodes.map((n) => {
          const r = n.getBoundingClientRect(),
            p = n.parentElement.getBoundingClientRect()
          return r.width > 20 && r.left >= p.left && r.right <= p.right && r.height < 26
            ? n.textContent
            : ''
        })
      )
      assert.deepEqual(names.slice(0, 5), ['概览', '团队', '任务', '节点', '记录'])
      assert.ok(!names.includes('原画') && !names.includes('版本'))
    }
    await nav('团队角色')
    await waitPage('team')
    assert.ok(await page.locator('[data-role]').first().isVisible())
    await nav('任务列表')
    await waitPage('tasks')
    assert.ok(await page.locator('table').isVisible())
    assert.ok(
      await page.evaluate(
        () => document.querySelector('table').getBoundingClientRect().right <= innerWidth + 1
      )
    )
    await nav('项目概览')
  }
  await size(1440, 900)
  console.log('PASS seven window sizes, theme, Ctrl+K, Escape, refresh')
  const activeId = packet.data.id
  const project = { id: 'isolation-test', key: 'DEMO', name: '空项目' }
  const custom = { projects: [...packet.projects, project], data: packet.data }
  await send(custom)
  await button('切换项目').click()
  await page.getByRole('menuitem', { name: /空项目/ }).click()
  await page.waitForFunction(() => window.commands.at(-1).id === 'isolation-test')
  await send(packet)
  await page.waitForTimeout(100)
  assert.equal(await desk.count(), 0)
  const empty = {
    projects: custom.projects,
    data: { ...packet.data, id: project.id, tasks: [] },
  }
  await send(empty)
  await waitPage('home')
  await page.getByText('暂无有效任务').waitFor()
  await send({ projects: custom.projects, id: project.id, error: '等待修复' })
  await page.getByRole('alert').waitFor()
  await send(empty)
  await waitPage('home')
  const clone = structuredClone(tasks[0])
  Object.assign(clone, {
    id: 'DEMO-1',
    title: '<b>特殊标题</b>',
    state: 'active',
    stages: [],
    events: [],
    reports: [],
    assigned: [{ role: '设计', agent: '', part: '主责', report: '测试分工' }],
  })
  const simple = structuredClone(empty)
  simple.data.tasks = [clone]
  await send(simple)
  await desk.getByText(clone.title).first().waitFor()
  assert.equal(await desk.locator('b').count(), 0)
  assert.equal(await desk.locator('[data-metric=steps]').count(), 0)
  await nav('团队角色')
  await page.locator('[data-role="r:设计"]').click()
  assert.equal(await attr('[aria-pressed=true]', 'data-person'), 'r:设计')
  await page.getByText('测试分工', { exact: true }).waitFor()
  await button('切换项目').click()
  const original = packet.projects.find((p) => p.id === activeId)
  await page.getByRole('menuitem').filter({ hasText: original.name }).first().click()
  await send(packet)
  await waitPage('home')
  console.log(
    'PASS switching, late message isolation, no-stage fallback, empty/error recovery, plain text rendering'
  )
}

;(async () => {
  const exe = process.env.CHROME_PATH || 'C:/Program Files/Google/Chrome/Application/chrome.exe'
  const browser = await chromium.launch({
    headless: true,
    ...(fs.existsSync(exe) ? { executablePath: exe } : {}),
  })
  try {
    await run(browser)
  } finally {
    await browser.close()
  }
})().catch((err) => {
  console.error(err)
  process.exitCode = 1
})
