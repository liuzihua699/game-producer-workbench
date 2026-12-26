const assert = require('node:assert/strict')

module.exports = async function updates({
  page,
  packet,
  nav,
  button,
  tab,
  sheet,
  close,
  snap,
  size,
}) {
  const send = (data) => page.evaluate((p) => window.deliver(p), data)
  const fixture = structuredClone(packet)
  const data = fixture.data
  const [old, current] = data.tasks.filter((t) => t.stages.length)
  const now = Date.now()
  Object.assign(old, { title: '港口标志初稿', state: 'blocked', reason: '夜间字迹不清' })
  Object.assign(current, { title: '港口标志新版', state: 'active', updated: now })
  const decision = {
    id: 'DEC-088',
    kind: 'decision',
    state: 'approved',
    area: '关卡美术',
    title: '改进港口标志的可读性',
    body: '请给码头的路标返工，夜里也要能看到船名。',
    text: '选用亮色字样',
    source: '关卡试玩反馈',
    reason: '玩家看不清方向',
    tasks: [old.id, old.id, 'missing'],
    iteration: 'IT-7',
    links: ['DIS-100'],
    archived: false,
    at: now,
  }
  data.notes = [
    {
      ...decision,
      id: 'MEM-090',
      kind: 'memory',
      state: '有效',
      title: '码头在夜间的配色规则',
      links: [decision.id],
    },
    {
      ...decision,
      id: 'DIS-100',
      kind: 'discussion',
      state: '待讨论',
      title: '如何区分客轮和货船？',
      body: '船型是否应该调整？',
      reason: '',
      source: '',
      text: '扩大轮廓差异',
      tasks: [],
      links: [],
      iteration: '',
      at: now - 60000,
    },
    decision,
    {
      ...decision,
      id: 'CHG-018',
      kind: 'change',
      title: '以前的港口配色',
      archived: true,
      body: '旧配色',
      text: '旧配色',
      tasks: [],
      links: [],
      iteration: '',
      at: now - 120000,
    },
  ]
  data.iterations = [
    {
      id: 'IT-7',
      title: '港口',
      version: '2.0',
      state: '进行中',
      tasks: [old.id, current.id],
      at: now,
    },
  ]
  await nav('团队角色')
  const assetRequests = () =>
    page.evaluate(() => window.commands.filter((c) => c.type === 'assets').length)
  const before = await assetRequests()
  await send(fixture)
  await tab('团队动态').click()
  const search = page.getByRole('searchbox', { name: '搜索团队动态' })
  const list = page.locator('[data-update]')
  const article = page.locator('[data-update-detail]')
  const linked = article.getByRole('region', { name: '关联任务', exact: true })
  const peers = article.getByRole('region', { name: /同版本其他任务/ })
  await article.waitFor()
  assert.equal(await list.count(), 3)
  assert.match(await list.last().innerText(), /已归档/)
  assert.match(await linked.innerText(), /夜间字迹不清/)
  assert.equal(await linked.locator('[data-update-task]').count(), 1)
  assert.equal(await peers.locator('[data-update-task]').count(), 1)
  assert.match(await peers.innerText(), /港口标志新版/)
  assert.equal(
    await page.locator('[data-slot=sidebar]').getByRole('button', { name: /动态/ }).count(),
    0
  )
  assert.equal(await assetRequests(), before)
  await snap('team-updates')
  for (const text of ['返工', '夜间的配色规则', '亮色字样', '港口标志初稿', '码头 船名']) {
    await search.fill(text)
    assert.equal(await list.count(), 1, text)
    assert.match(await article.innerText(), /可读性/)
  }
  await article.locator('summary').click()
  assert.match(await article.innerText(), /亮色字样/)
  assert.match(await article.innerText(), /返工/)
  await article.locator('summary').click()
  for (const [container, label] of [
    [linked, '工序'],
    [peers, '成果'],
  ]) {
    await container.getByRole('button', { name: label, exact: true }).click()
    await sheet.waitFor()
    assert.ok(
      (await sheet.locator('[role=tab][aria-selected=true]').innerText()).startsWith(label)
    )
    await close()
    assert.equal(await search.inputValue(), '码头 船名')
  }
  await article.getByRole('button', { name: /如何区分/ }).click()
  assert.match(await article.innerText(), /还没有直接关联/)
  assert.match(await article.innerText(), /船型是否应该调整/)
  assert.equal(await search.inputValue(), '')
  data.notes[1].body = '内容更新 <img src=x>'
  data.notes[1].at = now + 100
  await send(fixture)
  await article.getByText('内容更新 <img src=x>', { exact: true }).waitFor()
  assert.equal(await article.locator('img').count(), 0)
  await search.fill('找不到这条记录')
  await page.getByText('没有匹配的团队动态').waitFor()
  assert.equal(await article.count(), 0)
  await search.fill('')
  await size(804, 540)
  await list.first().click()
  await article.waitFor()
  assert.ok(await page.evaluate(() => document.body.scrollWidth <= innerWidth))
  await button('返回动态').click()
  await search.waitFor()
  await size(1440, 900)
  await nav('进度记录')
  await tab('回报').click()
  assert.equal(await tab('团队动态').count(), 0)
  await page.keyboard.press('Control+k')
  await page.locator('[cmdk-input]').fill('返工')
  await page.locator('[cmdk-item]').filter({ hasText: '可读性' }).click()
  await article.waitFor()
  assert.match(await article.innerText(), /可读性/)
  await send({ ...fixture, data: { ...data, notes: [] } })
  await page.getByText(/还没有登记讨论/).waitFor()
  await nav('项目概览')
  await send(packet)
  console.log(
    'PASS team updates, original feedback, deduplication, scoped task links, refresh, keyboard search, narrow window'
  )
}
