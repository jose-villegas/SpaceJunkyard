// Use the pinned Lucide and resvg packages from the asset tools installation.
const fs = require('node:fs')
const path = require('node:path')
const { Resvg } = require('@resvg/resvg-js')

const ui = path.resolve(__dirname, '../..')
const output = process.argv[2] ? path.resolve(process.argv[2]) : ui
const lucide = path.join(path.dirname(require.resolve('lucide-static/package.json')), 'icons')
const copies = ('arrow-right battery-full boxes chevron-left clipboard-list coins eclipse eraser folder-open fuel info layout-grid magnet ' +
  'minus octagon-x package pencil plus puzzle rocket save save-plus sun timer trash-2 triangle-alert undo-2 wallet wrench').split(' ')

function rasterize(folder, name, filename, size, stroke = '2') {
  const svg = fs.readFileSync(filename, 'utf8')
    .replaceAll('currentColor', '#ffffff')
    .replace('stroke-width="2"', `stroke-width="${stroke}"`)
  const image = new Resvg(svg, { font: { loadSystemFonts: false }, fitTo: { mode: 'width', value: size } })
  fs.mkdirSync(path.join(output, folder), { recursive: true })
  fs.writeFileSync(path.join(output, folder, `${name}.png`), image.render().asPng())
}

for (const name of copies) {
  rasterize('Lucide', name, path.join(lucide, `${name}.svg`), 96)
}
for (const name of ['joins-hard', 'joins-soft', 'sculpt', 'ship-commands', 'ship-details']) {
  rasterize('Icons', name, path.join(__dirname, `${name}.svg`), 96)
}
for (const name of ['load-hourglass', 'save-disk']) {
  rasterize('Icons', name, path.join(__dirname, `${name}.svg`), 88)
}
rasterize('Icons', 'badge-energy', path.join(__dirname, 'battery-low.svg'), 40, '3')
rasterize('Icons', 'badge-money', path.join(__dirname, 'coins-off.svg'), 40)
