const es = 'es-ES'

/** 7,5 · 8 · 0 */
export function formatHours(value: number | null | undefined): string {
  if (value === null || value === undefined) return ''
  return value.toLocaleString(es, { maximumFractionDigits: 2 })
}

/** Acepta "7,5" o "7.5". Devuelve null si no es un número. */
export function parseHours(text: string): number | null {
  const clean = text.trim().replace(',', '.')
  if (clean === '') return null
  const n = Number(clean)
  return Number.isFinite(n) ? n : null
}

export const isHalfStep = (n: number) => Math.abs(n * 2 - Math.round(n * 2)) < 1e-9
