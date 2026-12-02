import { formatHours } from '../lib/format'

/** Saldo de horas de un proyecto: en rojo si se ha superado el presupuesto; el periodo, al pasar el ratón. */
export function Saldo({ value, sufijo = '', periodo }: { value: number; sufijo?: string; periodo?: string | null }) {
  return (
    <span className={value < 0 ? 'saldo-negativo' : undefined} title={periodo ? `Saldo del periodo: ${periodo}` : undefined}>
      {formatHours(value)}{sufijo}
    </span>
  )
}
