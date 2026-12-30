// Draws the signs of the yard's tools, of its filter and of the balance button, white on clear. One sign is 96 x 96. A strip has 16 of
// them side by side: a tool turning from its first state (left) to its second (right), eased at both ends.
//
//   Install the pinned tools and set NODE_PATH as described in Docs/Setup/Generated.md.
//   node signs.cjs .. --shipped
//
// The six arrows-*.svg beside this file are the approved drawings. Both ends of a strip must be exactly these.
const { Resvg } = require('@resvg/resvg-js')
const fs = require('fs')
const path = require('path')

const Frames = 16
const round = v => +v.toFixed(2)
const line = d => `<path d="${d}"/>`
const at = (x, y, turn, body) =>
  `<g transform="translate(${round(x)} ${round(y)})${turn ? ` rotate(${round(turn)})` : ''}">${body}</g>`
const lerp = (a, b, t) => a + (b - a) * t
const mix = (a, b, t) => a.map((v, i) => round(lerp(v, b[i], t)))
const bend = t => 4 * t * (1 - t)

// A small ship that becomes a box, seen from above. Its nose and fins soften into the six corners of the outline, the
// exhaust goes in, and three edges grow from the near corner.
const Ship = 'M0-6Q2.7-4 2.7-.5Q5 0 5 4L2 2.5H-2L-5 4Q-5 0-2.7-.5Q-2.7-4 0-6Z M0 5.8V6.6'
function subject (t, w = 9, h = 10, d = 2.35) {
  if (!t) return line(Ship)
  const W = w / 2, H = h / 2, y = H - d, b = W - 1, r = d / W
  const p = (from, to) => mix(from, to, t).join(' ')
  let shape
  if (t === 1) {
    shape = `M-1 ${round(r - H)}Q0 ${round(-H)} 1 ${round(r - H)}L${round(b)} ${round(-y - r)}Q${round(W)} ${round(-y)} ${round(W)} ${round(1 - y)}V${round(y - 1)}Q${round(W)} ${round(y)} ${round(b)} ${round(y + r)}L1 ${round(H - r)}Q0 ${round(H)}-1 ${round(H - r)}L${round(-b)} ${round(y + r)}Q${round(-W)} ${round(y)} ${round(-W)} ${round(y - 1)}V${round(1 - y)}Q${round(-W)} ${round(-y)} ${round(-b)} ${round(-y - r)}Z`
  } else {
    shape = 'M' + p([0, -6], [-1, r - H]) + 'Q' + p([0, -6, 0, -6], [0, -H, 1, r - H]) +
      'Q' + p([2.7, -4, 2.7, -0.5], [W / 2, -H + d / 2, b, -y - r]) +
      'Q' + p([5, 0, 5, 4], [W, -y, W, 1 - y]) + 'V' + round(lerp(4, y - 1, t)) +
      'Q' + p([5, 4, 5, 4], [W, y, b, y + r]) + 'L' + p([2, 2.5], [1, H - r]) +
      'Q' + p([0, 2.5, -2, 2.5], [0, H, -1, H - r]) + 'L' + p([-5, 4], [-b, y + r]) +
      'Q' + p([-5, 4, -5, 4], [-W, y, -W, y - 1]) + 'V' + round(lerp(4, 1 - y, t)) +
      'Q' + p([-5, 0, -2.7, -0.5], [-W, -y, -b, -y - r]) +
      'Q' + p([-2.7, -4, 0, -6], [-W / 2, -H + d / 2, -1, r - H]) + 'Z'
  }
  const u = Math.min(1, Math.max(0, (t - 0.35) / 0.65)), face = d - y
  if (u) shape += `M${round(-W * u)} ${round(face - u * d)} 0 ${round(face)} ${round(W * u)} ${round(face - u * d)}M0 ${round(face)}V${round(lerp(face, H - 0.2, u))}`
  if (t < 0.4) shape += ` M0 ${round(5.8 - 5 * t)}V${round(6.6 - 7 * t)}`
  return line(shape)
}

const Tools = {
  // The box turns about its spot on the hull.
  place: t => line('M2 16.6A12 12 0 0 1 13.1 22.4') + at(10.5, 18, 40 * (1 - t),
    at(0, -6.8, 0, subject(1, 9, 9.5, 2.35 - 0.6 * bend(t))) + line('M0-11.3V-16.5M-2.5-14 0-16.5 2.5-14')),
  // The arrows draw in a little on the way, so that none leaves the picture.
  move: t => {
    const b = bend(t)
    const arrow = (angle, r, length) => at(0, 0, angle, at(0, -r, 0, line(`M-2.15 2.15 0 0 2.15 2.15M0 0V${round(length)}`)))
    return at(12 + 0.55 * t, 13.8 - 2.6 * t, 40 * t, subject(t) +
      arrow(0, 12.45 - 0.1 * t - 0.83 * b, 3.2 + 0.75 * t - 0.48 * b) +
      arrow(127, 13.3 - 1.85 * t - 0.46 * b, 3.6 - 0.35 * t - 0.47 * b) +
      arrow(-127, 13.3 - 2 * t - 1.2 * b, 3.6 - 0.5 * t - 1.1 * b))
  },
  turn: t => {
    const b = bend(t), low = round(7.5 - 0.9 * b)
    return at(12, 12, 40 * t, at(0, -4, 0, subject(t)) + line(`M8-3C13 1 10 ${low} 0 ${low}S-13 1-8-3`) +
      at(5, 6.8 - 0.8 * b, 0, line('M-3.5-1.9 0 0-1.9 3.5')))
  }
}
const Ends = { place: ['surface', 'upright'], move: ['ship', 'piece'], turn: ['ship', 'piece'] }
// What the button shows while it has only one state. Today every part keeps its direction, and the axes are the ship's.
const Alone = { place: 'upright', move: 'ship', turn: 'ship' }
const Balance = { balance: 'balance-gizmo', 'balance-tools': 'visibility-building-wrench', 'balance-always': 'visibility-always', 'balance-off': 'visibility-off' }

const inside = name => fs.readFileSync(path.join(__dirname, name + '.svg'), 'utf8').replace(/<!--[^]*?-->/g, '')
  .replace(/^[^]*?<svg[^>]*>|<\/svg>\s*$/g, '').replace(/>\s+</g, '><').trim()
const shipped = process.argv.includes('--shipped')
const draw = (file, bodies) => {
  const svg = `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ${24 * bodies.length} 24" fill="none" stroke="#ffffff" color="#ffffff" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">` +
    bodies.map((body, i) => `<g transform="translate(${24 * i} 0)">${body}</g>`).join('') + '</svg>'
  fs.writeFileSync(path.join(process.argv[2], file + '.png'), new Resvg(svg, { fitTo: { mode: 'height', value: 96 } }).render().asPng())
}

if (process.argv[3] === 'balance') {
  for (const [file, source] of Object.entries(Balance)) draw(file, [inside(source)])
  process.exit(0)
}
if (process.argv[3] === 'marks') {
  for (const name of ['ball', 'shaft', 'tip', 'toward', 'away', 'load']) draw(name, [inside(`mark-${name}`)])
  draw('thrust-fault', [
    ...['shaft', 'tip', 'gap', 'towards', 'away'].map(name => inside(`mark-thrust-${name}`)),
    ...['shaft', 'tip', 'toward', 'away', 'idle'].map(name => inside(`mark-${name}`))
  ])
  process.exit(0)
}

for (const [tool, sign] of Object.entries(Tools)) {
  const frames = Array.from({ length: Frames }, (_, i) => i / (Frames - 1)).map(u => sign(u * u * (3 - 2 * u)))
  for (const [frame, end] of [[frames[0], 0], [frames.at(-1), 1]]) {
    if (frame !== inside(`arrows-${tool}-${Ends[tool][end]}`)) throw new Error(`${tool}: ${Ends[tool][end]} is not the approved drawing`)
  }
  draw('tool-' + tool, [inside(`arrows-${tool}-${Alone[tool]}`)])
  if (!shipped) draw(`tool-${tool}-turning`, frames)
}
for (const [file, source] of Object.entries(shipped ? { funnel: 'funnel' } : { ...Balance, funnel: 'funnel' })) {
  draw(file, [inside(source)])
}
