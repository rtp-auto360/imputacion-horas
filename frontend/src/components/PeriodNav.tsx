import { CalendarDays, CalendarRange, ChevronLeft, ChevronRight, LocateFixed } from 'lucide-react'
import {
  addDays, addMonths, endOfMonth, endOfWeek, formatMonth, formatWeekRange, startOfMonth, startOfWeek, today, type IsoDate,
} from '../lib/dates'

export type PeriodMode = 'semana' | 'mes'

export type Period = { mode: PeriodMode; desde: IsoDate; hasta: IsoDate }

export function periodFor(mode: PeriodMode, anchor: IsoDate): Period {
  return mode === 'semana'
    ? { mode, desde: startOfWeek(anchor), hasta: endOfWeek(anchor) }
    : { mode, desde: startOfMonth(anchor), hasta: endOfMonth(anchor) }
}

type Props = { period: Period; onChange: (period: Period) => void }

/** Conmutador semana/mes con anterior, siguiente y volver al periodo actual. */
export function PeriodNav({ period, onChange }: Props) {
  const current = periodFor(period.mode, today())
  const isCurrent = current.desde === period.desde
  const move = (dir: -1 | 1) =>
    onChange(periodFor(period.mode, period.mode === 'semana' ? addDays(period.desde, 7 * dir) : addMonths(period.desde, dir)))

  return (
    <div className="period-nav">
      <div className="segmented" role="tablist">
        <button className={period.mode === 'semana' ? 'active' : ''} onClick={() => onChange(periodFor('semana', isCurrent ? today() : period.desde))}>
          <CalendarDays size={16} /> Semana
        </button>
        <button className={period.mode === 'mes' ? 'active' : ''} onClick={() => onChange(periodFor('mes', isCurrent ? today() : period.desde))}>
          <CalendarRange size={16} /> Mes
        </button>
      </div>
      <div className="period-arrows">
        <button className="btn-icon" onClick={() => move(-1)} title={period.mode === 'semana' ? 'Semana anterior' : 'Mes anterior'}>
          <ChevronLeft size={18} />
        </button>
        <span className="period-label">{period.mode === 'semana' ? formatWeekRange(period.desde) : formatMonth(period.desde)}</span>
        <button className="btn-icon" onClick={() => move(1)} title={period.mode === 'semana' ? 'Semana siguiente' : 'Mes siguiente'}>
          <ChevronRight size={18} />
        </button>
      </div>
      <button className={`btn btn-secondary${isCurrent ? ' active' : ''}`} onClick={() => onChange(current)} disabled={isCurrent}>
        <LocateFixed size={16} /> {period.mode === 'semana' ? 'Semana actual' : 'Mes actual'}
      </button>
    </div>
  )
}
