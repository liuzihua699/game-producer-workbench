const assert = require('node:assert/strict')

module.exports = async ({ page, packet, nav, button, close, size, snap, desk }) => {
  const base = structuredClone(require('./sample.cjs'))
  const data = base.data
  const [one, two, three, four, five, six] = data.tasks
  // Same registered role owns three live jobs. Several people may report on each.
  for (const t of [one, two, three]) {
    t.owner = '原画组'
    t.assigned[0].role = t.owner
    t.reports[0].role = t.owner
    t.stages[0].role = t.owner
    t.stages[1].role = '复核组'
    t.reviewer = '复核组'
    t.assigned.push({ role: '复核组', part: '复核', agent: 'reviewer', report: '' })
  }
  one.goal = '参考 T-006'
  data.roles = ['原画组', '复核组', '空闲组'].map((name) => ({
    name,
    id: name,
    aliases: [],
    mission: '岗位介绍',
    group: '美术',
    deliverables: '立绘',
    review: '',
  }))
  data.links = [
    { from: one.id, to: two.id, kind: 'parent' },
    { from: two.id, to: three.id, kind: 'requires' },
    { from: four.id, to: five.id, kind: 'requires' },
  ]
  data.notes = [
    {
      id: 'DEC-12',
      kind: 'decision',
      state: 'approved',
      title: '最终选稿',
      tasks: [one.id],
      links: [],
      text: '采用本次方案',
      at: one.updated,
    },
  ]
  data.iterations = [
    { id: 'V1', title: '早期', version: '1', tasks: [one.id, two.id] },
    { id: 'V2', title: '近期', version: '2', tasks: [three.id, four.id, five.id] },
  ]
  const file = {
    id: 'test-art',
    title: '测试的原画源文件',
    kind: '原画',
    medium: '原画',
    label: '正式选稿',
    format: 'PSD',
    preview: 'source',
    edition: 'B',
    poster: '',
    path: 'test.psd',
    tasks: [one.id, three.id],
    origins: [
      { task: one.id, source: 'submission' },
      { task: one.id, step: 's0', source: 'stage' },
      { task: three.id, step: 's0', source: 'stage' },
    ],
  }
  const send = (value) => page.evaluate((v) => window.deliver(v), value)
  const choose = page.getByRole('combobox', { name: '搜索节点', exact: true })
  const jump = async (q) => {
    await choose.fill(q)
    await page.locator('#hit-0').waitFor()
    await choose.press('Enter')
    await ready()
  }
  const graph = page.locator('.graph-workspace')
  const card = (id) => page.locator('[data-node="' + id + '"] .graph-card')
  const inspect = page.locator('.graph-detail-scroll')
  const area = async (name) =>
    page
      .locator('[data-area=' + name + '] .graph-board[data-ready=true] .graph-card')
      .first()
      .waitFor()
  const ready = async () =>
    page.locator('.graph-board[data-ready=true] .graph-card').first().waitFor()
  const viewport = () =>
    page.locator('.react-flow__viewport').evaluate((v) => v.style.transform)
  const settle = () =>
    page.evaluate(
      () => new Promise((f) => requestAnimationFrame(() => requestAnimationFrame(f)))
    )
  const bodyOk = async () => {
    const problems = await page.evaluate(() =>
      [
        ...document.querySelectorAll(
          'html,.graph-toolbar,.graph-path,.graph-detail-scroll,.graph-card'
        ),
      ]
        .filter(
          (e) =>
            e.scrollWidth > e.clientWidth + 2 ||
            (e.matches('.graph-card,html') && e.scrollHeight > e.clientHeight + 2)
        )
        .map((e) => [e.className, e.scrollWidth, e.clientWidth, e.scrollHeight, e.clientHeight])
    )
    assert.deepEqual(problems, [])
  }
  const drag = async (x, y, dx, dy) => {
    await page.mouse.move(x, y)
    await page.mouse.down()
    await page.mouse.move(x + 4, y - 4)
    await page.mouse.move(x + dx, y + dy, { steps: 8 })
    await page.mouse.up()
    await settle()
  }
  assert.ok(
    !(await page.evaluate(() =>
      performance.getEntriesByType('resource').some((r) => r.name.includes('/graph-'))
    ))
  )
  await send(base)
  await page.evaluate((a) => (window.mockLibrary = { items: [a], warnings: [] }), file)
  await nav('节点视图')
  await area('tree')
  await page.waitForFunction(() =>
    window.commands.some((c) => c.type === 'assets' && c.scope === 'all')
  )
  const role = card('role/r:原画组')
  assert.equal(await page.locator('[data-role-open="原画组"] .graph-row').count(), 3)
  assert.equal(await page.locator('[data-node-kind=task]').count(), 3)
  assert.ok((await page.locator('.react-flow__edge-path').count()) >= 3)
  await bodyOk()
  await snap('graph-roles')
  await button('收起原画组').click()
  assert.equal(await page.locator('[data-node-kind=task]').count(), 0)
  await button('展开原画组').click()
  await card('role/r:原画组/' + one.id).waitFor()
  await settle()
  const start = await role.boundingBox()
  await drag(start.x + 24, start.y + 20, 35, -47)
  const end = await role.boundingBox()
  assert.ok(
    Math.abs(end.x - start.x - 35) <= 5 && Math.abs(end.y - start.y + 47) <= 5,
    'node is draggable ' + JSON.stringify({ start, end })
  )
  await button('重置布局').click()
  await settle()
  assert.ok(Math.abs((await role.boundingBox()).x - start.x) < 4)
  const home = await viewport()
  const box = await page.locator('.graph-board').boundingBox()
  await drag(box.x + 55, box.y + 52, 60, 67)
  assert.notEqual(await viewport(), home)
  await button('定位所选节点').click()
  await settle()
  assert.equal(await viewport(), home)
  await page.mouse.move(box.x + 35, box.y + 85)
  await page.mouse.wheel(0, 85)
  await page.waitForFunction(
    (v) => document.querySelector('.react-flow__viewport').style.transform !== v,
    home
  )
  await page.waitForTimeout(210)
  const panned = await viewport()
  await page.keyboard.down('Control')
  await page.mouse.wheel(0, -90)
  await page.keyboard.up('Control')
  await page.waitForFunction(
    (v) =>
      document.querySelector('.react-flow__viewport').style.transform.split('scale')[1] !==
      v.split('scale')[1],
    panned
  )
  await page.waitForTimeout(220)
  await button('定位所选节点').click()
  await button('放大').click()
  await settle()
  assert.notEqual(await viewport(), home)
  await button('缩小').click()
  await button('查看全图').click()
  await settle()
  assert.ok((await page.locator('[data-node-kind=role]').count()) >= 5)
  await button('定位所选节点').click()
  await button('操作和连线说明').click()
  await page.locator('.graph-tips').waitFor()
  await page.keyboard.press('Escape')
  await page.locator('.graph-tips').waitFor({ state: 'hidden' })
  await settle()
  const saved = await viewport()
  await card('role/r:原画组/' + one.id).click()
  await area('task')
  await inspect.locator('[data-file=test-art]').waitFor()
  assert.match(await inspect.innerText(), /原画组/)
  assert.match(await inspect.innerText(), /子任务/)
  assert.match(await inspect.innerText(), /被引用/)
  assert.match(await inspect.innerText(), /目标提及/)
  await page.locator('[data-node-kind=files] .graph-card').first().click()
  await page.locator('[data-details=files] [data-file=test-art]').waitFor()
  await card('task/' + one.id).click()
  await inspect.locator('.graph-actions').getByText('任务详情', { exact: true }).click()
  await page.locator('[data-slot=sheet-content]').waitFor()
  await close()
  await area('task')
  await button('工序流程').click()
  await area('flow')
  await page.waitForFunction(
    () =>
      document.querySelector('.graph-wire-order .react-flow__edge-path')?.getTotalLength() > 0
  )
  assert.equal(await page.locator('[data-node-kind=step]').count(), 3)
  assert.ok((await graph.innerText()).includes('交接'))
  await card('step/' + one.id + '/s0').click()
  await inspect.locator('[data-file=test-art]').waitFor()
  await card('files/' + one.id + '//s0/').click()
  await page.locator('[data-details=files]').waitFor()
  await page.keyboard.press('Alt+ArrowLeft')
  await area('task')
  await button('返回岗位树').click()
  await area('tree')
  assert.equal(await viewport(), saved)
  await button('展开所有分组').click()
  await button('收起所有分组').click()
  await jump('DEC-12')
  await area('note')
  assert.match(await inspect.innerText(), /采用本次方案/)
  await jump('测试的原画源文件')
  await page.locator('[data-details=files] [data-file=test-art]').waitFor()
  await button('按任务').click()
  await area('tree')
  await button('任务全图').click()
  await area('map')
  await jump(two.id)
  await page.waitForFunction(
    () =>
      document.querySelector('.graph-wire-requires .react-flow__edge-path')?.getTotalLength() >
      0
  )
  await page.waitForFunction(
    () =>
      document.querySelector('.graph-wire-parent .react-flow__edge-path')?.getTotalLength() > 0
  )
  assert.match(await inspect.innerText(), /父任务/)
  assert.match(await inspect.innerText(), /后续任务/)
  await button('查看全图').click()
  await settle()
  assert.equal(await page.locator('[data-node-kind=task]').count(), data.tasks.length)
  await page.locator('.graph-weak input').check()
  await area('map')
  await jump(one.id)
  await page.waitForFunction(
    () =>
      document.querySelector('.graph-wire-mention .react-flow__edge-path')?.getTotalLength() > 0
  )
  await button('展开任务').click()
  await area('task')
  await button('返回任务全图').click()
  await area('map')
  await jump(four.id)
  assert.match(await inspect.innerText(), /后续任务/)
  const old = await viewport()
  const live = structuredClone(base)
  live.data.tasks[3].title = '正在写入的新进度'
  await send(live)
  await inspect.getByText('正在写入的新进度', { exact: true }).waitFor()
  assert.equal(await viewport(), old)
  const beforeChange = await card('task/' + four.id).boundingBox()
  live.data.links.push({ from: one.id, to: four.id, kind: 'requires' })
  await send(live)
  await inspect.getByText('前置任务', { exact: true }).waitFor()
  await settle()
  const afterChange = await card('task/' + four.id).boundingBox()
  assert.ok(
    Math.abs(beforeChange.x - afterChange.x) < 2 &&
      Math.abs(beforeChange.y - afterChange.y) < 2,
    'selection stays in place during a layout change'
  )
  await page.getByLabel('节点版本').selectOption('V1')
  await area('tree')
  await button('任务全图').click()
  await area('map')
  assert.equal(await page.locator('[data-node-kind=task]').count(), 2)
  await choose.fill(three.id)
  await page.getByText('当前范围内没有匹配的节点').waitFor()
  await choose.press('Escape')
  await page.getByLabel('节点版本').selectOption('')
  await area('tree')
  await button('按岗位').click()
  for (const [w, h] of [
    [1920, 1080],
    [1350, 750],
    [1280, 720],
    [1100, 620],
    [1000, 680],
    [820, 540],
    [780, 520],
  ]) {
    await size(w, h)
    await settle()
    await bodyOk()
  }
  await role.click()
  await inspect.waitFor()
  await settle()
  const split = await role.boundingBox()
  const panel = await inspect.boundingBox()
  assert.ok(split.x + split.width < panel.x, 'detail must not obscure selected node')
  await bodyOk()
  await page.keyboard.press('Escape')
  await inspect.waitFor({ state: 'hidden' })
  await button('按任务').click()
  await button('任务全图').click()
  await area('map')
  await bodyOk()
  await button('切换主题').click()
  await snap('graph-small')
  await button('切换主题').click()
  await size(1440, 900)
  await nav('项目概览')
  assert.equal(await desk.getAttribute('data-page'), 'home')
  await page.waitForFunction(() => window.commands.some((c) => c.type === 'releaseAssets'))
  await page.evaluate(() => delete window.mockLibrary)
  await send(packet)
  console.log(
    'PASS graph gestures, concurrent jobs, back, details, handoffs, evidence, decision, search, topology, live refresh, iteration isolation and 7 window sizes'
  )
}
