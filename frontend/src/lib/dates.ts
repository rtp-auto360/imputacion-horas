// Fechas de negocio como strings ISO "yyyy-mm-dd" (sin hora ni zona), igual que DateOnly en la API.
// Se trabaja con componentes locales para no desplazar días por la zona horaria.

export type IsoDate = string

export function toIso(d: Date): IsoDate {
  const m = String(d.getMonth() + 1).padStart(2, '0')
  const day = String(d.getDate()).padStart(2, '0')
  return `${d.getFullYear()}-${m}-${day}`
}

export function fromIso(iso: IsoDate): Date {
  const [y, m, d] = iso.split('-').map(Number)
  return new Date(y, m - 1, d)
}

export const today = (): IsoDate => toIso(new Date())

export function addDays(iso: IsoDate, days: number): IsoDate {
  const d = fromIso(iso)
  d.setDate(d.getDate() + days)
  return toIso(d)
}

export function addMonths(iso: IsoDate, months: number): IsoDate {
  const d = fromIso(iso)
  return toIso(new Date(d.getFullYear(), d.getMonth() + months, 1))
}

/** Lunes de la semana (semanas de lunes a domingo). */
export function startOfWeek(iso: IsoDate): IsoDate {
  const d = fromIso(iso)
  const offset = (d.getDay() + 6) % 7
  return addDays(iso, -offset)
}

export const endOfWeek = (iso: IsoDate): IsoDate => addDays(startOfWeek(iso), 6)

export function startOfMonth(iso: IsoDate): IsoDate {
  const d = fromIso(iso)
  return toIso(new Date(d.getFullYear(), d.getMonth(), 1))
}

export function endOfMonth(iso: IsoDate): IsoDate {
  const d = fromIso(iso)
  return toIso(new Date(d.getFullYear(), d.getMonth() + 1, 0))
}

export function daysBetween(from: IsoDate, to: IsoDate): IsoDate[] {
  const result: IsoDate[] = []
  for (let d = from; d <= to; d = addDays(d, 1)) result.push(d)
  return result
}

export function isWeekend(iso: IsoDate): boolean {
  const day = fromIso(iso).getDay()
  return day === 0 || day === 6
}

const es = 'es-ES'

/** 01/12/2026 */
export function formatDate(iso: IsoDate | null | undefined): string {
  if (!iso) return ''
  const [y, m, d] = iso.slice(0, 10).split('-')
  return `${d}/${m}/${y}`
}

/** 01/12/2026 18:43 (desde un DateTime UTC de la API) */
export function formatDateTime(value: string | null | undefined): string {
  if (!value) return ''
  const d = new Date(value.endsWith('Z') || value.includes('+') ? value : value + 'Z')
  return d.toLocaleString(es, { day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit' })
}

/** lun 30 */
export function formatWeekday(iso: IsoDate): string {
  const d = fromIso(iso)
  return `${d.toLocaleDateString(es, { weekday: 'short' }).replace('.', '')} ${d.getDate()}`
}

/** "30 nov – 6 dic 2026" */
export function formatWeekRange(from: IsoDate): string {
  const a = fromIso(from)
  const b = fromIso(addDays(from, 6))
  const fmt = (d: Date) => `${d.getDate()} ${d.toLocaleDateString(es, { month: 'short' }).replace('.', '')}`
  return `${fmt(a)} – ${fmt(b)} ${b.getFullYear()}`
}

/** "diciembre 2026" */
export function formatMonth(iso: IsoDate): string {
  return fromIso(iso).toLocaleDateString(es, { month: 'long', year: 'numeric' })
}
