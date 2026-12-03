/**
 * Per-runtime brand icons from `@botiverse/oar` assets (copied under src/assets/brands).
 * Inline as data URLs so vite lib mode does not rename them to style.svg.
 * Missing icon → brand-name glyph only (caller renders letter).
 */

import grokSvg from './assets/brands/grok.svg?raw'
import claudeSvg from './assets/brands/claude.svg?raw'
import codexSvg from './assets/brands/codex.svg?raw'
import opencodeSvg from './assets/brands/opencode.svg?raw'
import piSvg from './assets/brands/pi.svg?raw'
import kimiSvg from './assets/brands/kimi.svg?raw'
import qwenSvg from './assets/brands/qwen.svg?raw'
import qoderSvg from './assets/brands/qoder.svg?raw'
import codebuddySvg from './assets/brands/codebuddy.svg?raw'
import cursorSvg from './assets/brands/cursor.svg?raw'
import dshSvg from './assets/brands/dsh.svg?raw'
import factorySvg from './assets/brands/factory.svg?raw'
import devinSvg from './assets/brands/devin.svg?raw'
import morphSvg from './assets/brands/morph.svg?raw'

const RAW: Record<string, string> = {
  grok: grokSvg,
  claude: claudeSvg,
  codex: codexSvg,
  opencode: opencodeSvg,
  pi: piSvg,
  kimi: kimiSvg,
  qwen: qwenSvg,
  qoder: qoderSvg,
  codebuddy: codebuddySvg,
  cursor: cursorSvg,
  dsh: dshSvg,
  factory: factorySvg,
  devin: devinSvg,
  morph: morphSvg,
}

const dataUrlCache = new Map<string, string>()

function toDataUrl(key: string, svg: string, ink: string): string {
  // <img> 不继承文字颜色。浅色底上 fill="#fff" 的标志（如 Kimi）会看不见，改成当前文字色。
  const normalized = svg
    .trim()
    .replace(/currentColor/gi, ink)
  const recolored = key === 'kimi' ? normalized
    .replace(/fill="#fff(?:fff)?"/gi, `fill="${ink}"`)
    .replace(/fill="white"/gi, `fill="${ink}"`) : normalized
  const encoded = encodeURIComponent(recolored)
    .replace(/'/g, '%27')
    .replace(/"/g, '%22')
  return `data:image/svg+xml,${encoded}`
}

/** Normalize vendor / runtime id keys (case-insensitive, strip spaces). */
export function normalizeBrandKey(id?: string | null): string {
  return (id ?? '').trim().toLowerCase()
}

/**
 * Resolve brand icon data URL for a runtimeId or vendor.
 * Returns null when no asset — UI should fall back to a glyph.
 */
export function brandIconUrl(runtimeOrVendor?: string | null, ink = '#1f1a17'): string | null {
  const key = normalizeBrandKey(runtimeOrVendor)
  if (!key || key === 'scripted') return null
  const raw = RAW[key]
  if (!raw) return null
  const cacheKey = `${key}|${ink}`
  let url = dataUrlCache.get(cacheKey)
  if (!url) {
    url = toDataUrl(key, raw, ink)
    dataUrlCache.set(cacheKey, url)
  }
  return url
}

/** Single uppercase glyph from brand / runtime id (fallback when icon missing). */
export function brandGlyph(runtimeOrVendor?: string | null, displayName?: string | null): string {
  const src = (displayName || runtimeOrVendor || '?').trim()
  if (!src) return '?'
  const ch = Array.from(src)[0] ?? '?'
  return ch.toUpperCase()
}
