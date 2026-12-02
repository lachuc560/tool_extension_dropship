import { readFileSync } from 'node:fs'
import { fileURLToPath } from 'node:url'

// Đọc file thật để việc đổi token về sau không thể làm báo cáo cũ xanh giả.
const file = process.argv[2] ?? fileURLToPath(new URL('../src/tokens.css', import.meta.url))
const css = readFileSync(file, 'utf8').replace(/\/\*[\s\S]*?\*\//g, '')
const blocks = [...css.matchAll(/:root(?:\[data-theme=['"]dark['"]\])?\s*\{([^}]*)\}/g)]
if (blocks.length !== 2) throw new Error('Cần đúng hai khối token sáng và tối.')
const declarations = body => Object.fromEntries([...body.matchAll(/--([\w-]+)\s*:\s*([^;]+);/g)].map(([, key, value]) => [key, value.trim()]))
const light = declarations(blocks[0][1])
const themes = { sang: light, toi: { ...light, ...declarations(blocks[1][1]) } }
function resolve(tokens, name, seen = []) {
  if (seen.includes(name)) throw new Error(`Token tham chiếu vòng: ${name}`)
  const value = tokens[name]
  if (!value) throw new Error(`Thiếu token: --${name}`)
  return value.replace(/var\(--([\w-]+)\)/g, (_, key) => resolve(tokens, key, [...seen, name]))
}
function rgb(value) {
  if (!/^#[0-9a-f]{6}$/i.test(value)) throw new Error(`Màu chưa hỗ trợ, không được bỏ qua: ${value}`)
  return [1, 3, 5].map(i => parseInt(value.slice(i, i + 2), 16) / 255)
}
function luminance(value) {
  return rgb(value).map(x => x <= .04045 ? x / 12.92 : ((x + .055) / 1.055) ** 2.4).reduce((sum, x, i) => sum + x * [.2126, .7152, .0722][i], 0)
}
function ratio(a, b) {
  const [lo, hi] = [luminance(a), luminance(b)].sort((x, y) => x - y)
  return (hi + .05) / (lo + .05)
}
const pairs = []
const add = (fg, bg, minimum = 4.5, kind = 'chữ') => pairs.push({ fg, bg, minimum, kind })
const surfaces = ['bg', 'surface', 'paper', 'surface-2', 'surface-hover', 'surface-selected', 'surface-subdued']
for (const fg of ['text', 'text-title', 'text-2', 'text-3', 'link', 'link-hover', 'link-active']) {
  for (const bg of surfaces) {
    // Hai bề mặt này có chữ phụ riêng: chữ kit mặc định thiếu tương phản trên nền đậm hơn.
    const actual = fg === 'text-3' && bg === 'surface-subdued' ? 'text-on-subdued' : fg === 'text-3' && bg === 'surface-selected' ? 'text-selected-muted' : fg
    add(actual, bg)
  }
}
for (const bg of ['fill-muted', 'fill-scope', 'icon-btn-bg', 'border']) {
  for (const fg of ['text', 'text-2']) add(fg, bg)
}
for (const role of ['success', 'warning', 'critical', 'info', 'neutral', 'note', 'stat-badge', 'caution']) add(`${role}-text`, `${role}-bg`)
for (const fg of ['success-text', 'critical-text']) for (const bg of ['surface', 'paper']) add(fg, bg)
for (const bg of ['fill-brand', 'fill-brand-hover', 'fill-brand-active']) add('fill-brand-fg', bg)
add('accent-ink', 'accent'); add('nav-active-ink', 'accent')
add('text-inverse', 'surface-inverse'); add('fill-dark-fg', 'fill-dark')
for (let i = 1; i <= 12; i++) add(`av-${i}-fg`, `av-${i}`)
for (const bg of ['bg', 'surface', 'paper']) add('focus-color', bg, 3, 'focus')
for (const bg of ['bg', 'surface', 'paper', 'icon-btn-bg']) add('text-2', bg, 3, 'icon')
add('nav-icon', 'bg', 3, 'icon')
add('chip-fg', 'chip-dark', 3, 'icon chip')
add('chip-green-fg', 'chip-green', 3, 'icon chip')
add('chip-sage-fg', 'chip-sage', 3, 'icon chip')
let failures = 0
let checked = 0
for (const [theme, tokens] of Object.entries(themes)) {
  console.log(`\nGiao diện ${theme} — ${file}`)
  console.log('Loại | Chữ / icon | Nền | Màu chữ | Màu nền | Tỷ số | Ngưỡng | Kết quả')
  for (const { fg, bg, minimum, kind } of pairs) {
    const foreground = resolve(tokens, fg), background = resolve(tokens, bg)
    const result = ratio(foreground, background)
    const passed = result >= minimum
    checked++
    if (!passed) failures++
    console.log(`${kind} | --${fg} | --${bg} | ${foreground} | ${background} | ${result.toFixed(4)}:1 | ${minimum}:1 | ${passed ? 'PASS' : 'FAIL'}`)
  }

}
console.log(`\n${checked - failures}/${checked} cặp có ngưỡng đạt; ${failures} cặp không đạt. So sánh dùng số chưa làm tròn.`)
process.exitCode = failures ? 1 : 0
