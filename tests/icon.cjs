/* Optional rebuild of the multi-resolution Windows icon using the same Lucide component as the switcher. */
const { chromium } = require('playwright')
const React = require('../web/node_modules/react')
const { renderToStaticMarkup } = require('../web/node_modules/react-dom/server')
const { Layers3 } = require('../web/node_modules/lucide-react')
const fs = require('node:fs'),
  path = require('node:path')
const sizes = [16, 20, 24, 32, 40, 48, 64, 96, 128, 256]
;(async () => {
  const exe = process.env.CHROME_PATH || 'C:/Program Files/Google/Chrome/Application/chrome.exe'
  const browser = await chromium.launch({
    headless: true,
    ...(fs.existsSync(exe) ? { executablePath: exe } : {}),
  })
  try {
    const page = await browser.newPage()
    const prefix = Buffer.alloc(6 + 16 * sizes.length)
    prefix.writeUInt16LE(1, 2)
    prefix.writeUInt16LE(sizes.length, 4)
    const buffers = [prefix]
    let offset = prefix.length
    for (const [index, n] of sizes.entries()) {
      const pos = 6 + 16 * index
      await page.setViewportSize({ width: n, height: n })
      const icon = renderToStaticMarkup(
        React.createElement(Layers3, {
          size: Math.round(n * 0.67),
          color: '#fff',
          strokeWidth: n <= 24 ? 2.5 : 2,
        })
      )
      await page.setContent(
        '<style>body{margin:0;display:grid;place-items:center;width:100vw;height:100vh}div{display:grid;place-items:center;width:96%;height:96%;border-radius:24%;background:#101828}</style><div>' +
          icon +
          '</div>'
      )
      const png = await page.screenshot({ omitBackground: true })
      prefix[pos] = prefix[pos + 1] = n % 256
      prefix.writeUInt16LE(1, pos + 4)
      prefix.writeUInt16LE(32, pos + 6)
      prefix.writeUInt32LE(png.length, pos + 8)
      prefix.writeUInt32LE(offset, pos + 12)
      offset += png.length
      buffers.push(png)
    }
    fs.writeFileSync(path.resolve(__dirname, '../src/Desktop/app.ico'), Buffer.concat(buffers))
  } finally {
    await browser.close()
  }
})()
