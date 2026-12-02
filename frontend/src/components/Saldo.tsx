import { formatHours } from '../lib/format'

/** Saldo de horas de un proyecto: en rojo si se ha superado el presupuesto. */
export function Saldo({ value, sufijo = '' }: { value: number; sufijo?: string }) {
  return <span className={value < 0 ? 'saldo-negativo' : undefined}>{formatHours(value)}{sufijo}</span>
}
