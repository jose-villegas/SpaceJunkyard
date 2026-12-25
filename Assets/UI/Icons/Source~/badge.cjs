// Draws a badge sign, white on clear, from a Lucide icon beside this file.
//
//   npm install @resvg/resvg-js@2.6.2      in any folder outside the project, named by NODE_PATH
//   node badge.cjs coins-off.svg ../badge-money.png 2.2
//
// The last number is the line width. Lucide's own is 2; a badge is so small that 2.2 to 2.6 reads better.
//
// The struck twin of any icon comes from Lucide itself: open https://studio.lucide.dev/edit, paste the icon's SVG from
// the version in Docs, press "Off", and save the source beside this file as <icon>-off.svg. It needs no account.
const { Resvg } = require('@resvg/resvg-js')
const fs = require('fs')
const path = require('path')

const [icon, sign, width] = process.argv.slice(2)
const svg = fs.readFileSync(path.join(__dirname, icon), 'utf8')
  .replace('stroke="currentColor"', 'stroke="#ffffff"')
  .replace('stroke-width="2"', `stroke-width="${width}"`)
fs.writeFileSync(path.join(__dirname, sign), new Resvg(svg, { fitTo: { mode: 'width', value: 40 } }).render().asPng())
