import { addMonths, endOfMonth, startOfMonth, today, type IsoDate } from '../lib/dates'

export type DateRange = { desde: IsoDate | null; hasta: IsoDate | null }

const presets: { label: string; range: () => DateRange }[] = [
  { label: 'Este mes', range: () => ({ desde: startOfMonth(today()), hasta: endOfMonth(today()) }) },
  { label: 'Mes anterior', range: () => { const m = addMonths(today(), -1); return { desde: startOfMonth(m), hasta: endOfMonth(m) } } },
  { label: 'Este año', range: () => { const y = today().slice(0, 4); return { desde: `${y}-01-01`, hasta: `${y}-12-31` } } },
  { label: 'Todo', range: () => ({ desde: null, hasta: null }) },
]

export const thisMonth = (): DateRange => presets[0].range()

/** Rango de fechas con atajos (este mes, mes anterior, este año, todo). */
export function DateRangeFilter({ value, onChange }: { value: DateRange; onChange: (r: DateRange) => void }) {
  return (
    <div className="date-range">
      <input className="input" type="date" value={value.desde ?? ''} aria-label="Desde"
        onChange={(e) => onChange({ ...value, desde: e.target.value || null })} />
      <span className="muted">–</span>
      <input className="input" type="date" value={value.hasta ?? ''} aria-label="Hasta" min={value.desde ?? undefined}
        onChange={(e) => onChange({ ...value, hasta: e.target.value || null })} />
      <div className="chips">
        {presets.map((p) => {
          const r = p.range()
          const active = r.desde === value.desde && r.hasta === value.hasta
          return <button key={p.label} type="button" className={`chip${active ? ' active' : ''}`} onClick={() => onChange(r)}>{p.label}</button>
        })}
      </div>
    </div>
  )
}
