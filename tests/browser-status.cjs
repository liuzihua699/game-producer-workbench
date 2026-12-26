// Synthetic product screenshots, independent of any local games or user files.
const assert = require('node:assert/strict')
const jobs = [
  [
    'active',
    '灯塔邮差 · 雨天外套',
    '角色原画',
    '青柠',
    '背面与侧面设定',
    '补齐衣摆和背包连接处的细节。',
  ],
  [
    'active',
    '港口栈桥与渡船',
    '场景美术',
    '西柚',
    '码头灯光调整',
    '调整雾天的灯光，让栈桥入口更容易找到。',
  ],
  [
    'review',
    '邮局柜台 · 夜班制服',
    '角色原画',
    '青柠',
    '服饰定稿',
    '两套配色已提交，等待美术复核。',
  ],
  [
    'active',
    '投递动作与音效同步',
    '动作设计',
    '海盐',
    '交接动作',
    '已对齐信封入箱的音效，正在检查慢放。',
  ],
  [
    'active',
    '环岛航线与末班船',
    '关卡策划',
    '木棉',
    '返程路线',
    '重新安排错过末班船后的返程路线。',
  ],
  [
    'blocked',
    '旧港支线 · 海边来信',
    '剧情策划',
    '松子',
    '支线对白',
    '本轮先交付主线，支线留到下轮。',
  ],
  [
    'done',
    '任务追踪与地图图标',
    '界面设计',
    '白露',
    '实机验收',
    '追踪图标已适配两种窗口尺寸。',
  ],
  ['queued', '首岛完整流程回归', '测试验收', '初夏', '准备存档', '等待第一轮整合完成。'],
  [
    'active',
    '渡船船长 · 角色转面',
    '角色原画',
    '青柠',
    '核对制服肩章的定稿',
    '肩章轮廓待定，无法继续转面。',
  ],
  ['done', '潮汐与渡船时刻表', '关卡策划', '木棉', '核对班次', '三个时段都已核对。'],
  ['done', '街市与灯塔的环境音', '音频设计', '秋叶', '实机试听', '港口风声与街市人声已混合。'],
  ['cancelled', '旧版航线入口', '界面设计', '白露', '原型评估', '本轮已合并到地图。'],
]
function sample() {
  const data = structuredClone(require('./sample.cjs'))
  const now = Date.now()
  data.projects[0].name = '环岛邮差'
  data.projects[0].key = 'POST'
  Object.assign(data.data, { round: '首岛试玩', version: '0.6.0' })
  data.data.tasks = jobs.map(([state, title, role, agent, stage, note], i) => {
    const t = data.data.tasks[i]
    const id = 'POST-' + String(i + 1).padStart(3, '0')
    const stalled = i === 8
    const updated = now - i * 120000
    const phase = stalled
      ? 'waiting'
      : state === 'active'
        ? 'working'
        : state === 'review'
          ? 'review'
          : state === 'done'
            ? 'done'
            : 'paused'
    Object.assign(t, {
      id,
      title,
      state,
      owner: role,
      goal: note,
      updated,
      assigned: [{ agent, role, part: '主责', report: '' }],
      reports: state === 'queued' ? [] : [{ agent, role, text: note, phase, at: updated }],
      history: [{ action: 'new', at: updated - 86400000, note: '' }],
      events: [],
      reason: state === 'blocked' ? note : '',
      changes: ['review', 'done'].includes(state) ? note : '',
      accept: ['复核交付内容并完成实机检查'],
    })
    t.stages = ['准备资料', stage, '复核交付'].map((name, j) => ({
      id: 'step-' + j,
      title: name,
      role,
      note: j === 1 ? note : '',
      at: updated,
      state:
        state === 'queued'
          ? 'queued'
          : j === 0 || state === 'done' || (state === 'review' && j === 1)
            ? 'done'
            : j === 1
              ? stalled || state === 'blocked'
                ? 'blocked'
                : 'active'
              : 'queued',
    }))
    return t
  })
  return data
}

module.exports = async ({ page, packet, nav, button, snap, size }) => {
  const fixture = sample()
  const send = (value) => page.evaluate((v) => window.deliver(v), value)
  await size(1440, 900)
  await page.evaluate(() => (window.mockLibrary = { items: [], warnings: [] }))
  await nav('项目概览')
  await send(fixture)
  await page.locator('[data-metric=attention]').waitFor()
  await page.locator('[data-task="POST-009"]').waitFor()
  const attention = page.locator('[data-slot=card]:has([data-metric=attention])')
  assert.equal(await attention.getAttribute('data-tone'), 'blocked')
  assert.equal(await page.locator('[data-task]').first().getAttribute('data-task'), 'POST-009')
  assert.equal(await page.locator('[data-task]').count(), 5)
  await snap('board')
  await nav('任务列表')
  await page.locator('tbody [data-task="POST-009"]').waitFor()
  const expected = {
    active: '进行中',
    review: '待复核',
    blocked: '工序受阻',
    suspended: '已暂停',
    done: '已完成',
    queued: '未开始',
  }
  for (const dark of [false, true]) {
    if (dark) {
      await button('切换主题').click()
      await page.locator('html.dark').waitFor()
    }
    await page.locator('tbody .status-pill[data-tone=blocked]').waitFor()
    const style = await page.evaluate(() => {
      const ctx = document
        .createElement('canvas')
        .getContext('2d', { willReadFrequently: true })
      function luminance(rgb) {
        ctx.fillStyle = rgb
        ctx.fillRect(0, 0, 1, 1)
        const [r, g, b] = [...ctx.getImageData(0, 0, 1, 1).data].map((v) => {
          const n = v / 255
          return n <= 0.04045 ? n / 12.92 : ((n + 0.055) / 1.055) ** 2.4
        })
        return r * 0.2126 + g * 0.7152 + b * 0.0722
      }
      function ratio(a, b) {
        const x = luminance(a),
          y = luminance(b)
        return (Math.max(x, y) + 0.05) / (Math.min(x, y) + 0.05)
      }
      return Object.fromEntries(
        [...document.querySelectorAll('tbody .status-pill')].map((el) => {
          const css = getComputedStyle(el)
          const meter = el.closest('tr').querySelector('[role=progressbar]')
          const fill = meter && getComputedStyle(meter.firstElementChild).backgroundColor
          return [
            el.dataset.tone,
            {
              text: el.textContent.trim(),
              color: css.color,
              textRatio: ratio(css.color, css.backgroundColor),
              fill,
              barRatio: meter && ratio(fill, getComputedStyle(meter).backgroundColor),
              barTone: meter?.closest('[data-tone]')?.dataset.tone,
              fits:
                el.getBoundingClientRect().right <=
                el.closest('td').getBoundingClientRect().right + 1,
            },
          ]
        })
      )
    })
    for (const [tone, text] of Object.entries(expected)) {
      const s = style[tone]
      assert.equal(s.text, text)
      assert.equal(s.barTone, tone)
      assert.ok(s.fits && s.textRatio >= 4.5 && s.barRatio >= 3, tone + ' ' + JSON.stringify(s))
    }
    for (const key of ['color', 'fill'])
      assert.equal(new Set(Object.keys(expected).map((t) => style[t][key])).size, 6)
    await snap(dark ? 'tasks-dark' : 'tasks')
  }
  await button('切换主题').click()
  await page.locator('html:not(.dark)').waitFor()
  await page.locator('button.border-dashed').first().click()
  await page.getByRole('option', { name: /工序受阻/ }).click()
  await page.keyboard.press('Escape')
  await page.waitForFunction(() => document.querySelectorAll('tbody [data-task]').length === 1)
  assert.equal(await page.locator('tbody [data-task]').getAttribute('data-task'), 'POST-009')
  await button('重置').click()
  await nav('团队角色')
  await page.locator('[data-person]').first().waitFor()
  await page.locator('[data-person]').filter({ hasText: '青柠' }).first().click()
  await snap('team')
  await nav('节点视图')
  await page.locator('.graph-board[data-ready=true] .graph-card').first().waitFor()
  if (await button('展开角色原画').count()) await button('展开角色原画').click()
  for (const tone of ['active', 'review', 'blocked'])
    await page
      .locator('.graph-tile[data-tone=' + tone + '] .graph-state')
      .first()
      .waitFor()
  await snap('flow')
  await nav('项目概览')
  await page.evaluate(() => delete window.mockLibrary)
  await send(packet)
  console.log(
    'PASS six distinct status colors and labels, light/dark contrast, blocker sorting, filter and graph'
  )
}
