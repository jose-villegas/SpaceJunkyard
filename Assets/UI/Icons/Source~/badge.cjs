// Draws a sign, white on clear, from a Lucide icon beside this file.
//
//   npm install @resvg/resvg-js@2.6.2      in any folder outside the project, named by NODE_PATH
//   node badge.cjs coins-off.svg ../badge-money.png 2
//   node badge.cjs place-apart.svg ../place-apart.png 2 96
//
// The numbers are the width of the lines and the size of the picture, 40 for a badge. Lucide's own lines are 2. Simpler
// signs read better with more, but it closes the coins.
//
// The struck twin of any icon comes from Lucide itself: open https://studio.lucide.dev/edit, paste the icon's SVG from
// the version in Docs, press "Off", and save the source beside this file as <icon>-off.svg. It needs no account.
// Leave out a path that only follows the new line, as the coins had one: it shows as a bump on it.
const { Resvg } = require('@resvg/resvg-js')
const fs = require('fs')
const path = require('path')

const [icon, sign, width, size = 40] = process.argv.slice(2)
const svg = fs.readFileSync(path.join(__dirname, icon), 'utf8')
  .replace('stroke="currentColor"', 'stroke="#ffffff"')
  .replace('stroke-width="2"', `stroke-width="${width}"`)
fs.writeFileSync(path.join(__dirname, sign), new Resvg(svg, { fitTo: { mode: 'width', value: Number(size) } }).render().asPng())
