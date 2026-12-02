import { CalendarClock, LoaderCircle, Lock } from 'lucide-react'
import { useEffect, useState } from 'react'
import { api } from '../../api/client'
import type { Contexto } from '../../api/types'
import { today } from '../../lib/dates'
import { formatHours } from '../../lib/format'
import { rangoTexto } from '../../lib/reglas'
import { Saldo } from '../Saldo'

/**
 * Información del proyecto para los modales de añadir y modificar: horas de la semana en curso,
 * del mes actual y total del proyecto (del usuario efectivo), más su rango de validez.
 */
export function ContextPanel({ proyectoId, refreshKey }: { proyectoId: number; refreshKey?: unknown }) {
  const [ctx, setCtx] = useState<Contexto | null>(null)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    let cancelled = false
    setCtx(null)
    setError(null)
    api.get<Contexto>('/api/imputaciones/contexto', { proyectoId, fecha: today() })
      .then((c) => !cancelled && setCtx(c))
      .catch((e) => !cancelled && setError(e.message))
    return () => { cancelled = true }
  }, [proyectoId, refreshKey])

  if (error) return <div className="alert alert-error">{error}</div>
  if (!ctx) return <div className="context-panel loading"><LoaderCircle size={18} className="spin" /></div>

  const rango = rangoTexto(ctx)
  return (
    <div className="context-panel">
      <div className="context-stats">
        <Stat label="Semana en curso" value={ctx.horasSemana} />
        <Stat label="Mes actual" value={ctx.horasMes} />
        <Stat label="Total del proyecto" value={ctx.horasTotal} />
      </div>
      {ctx.presupuesto > 0 && (
        <div className="context-stats context-budget">
          <Stat label="Presupuesto del proyecto" value={ctx.presupuesto} />
          <div className="stat">
            <span className="stat-value"><Saldo value={ctx.saldo} sufijo=" h" periodo={ctx.saldoPeriodo} /></span>
            <span className="stat-label">Saldo · {ctx.saldoPeriodo}</span>
          </div>
        </div>
      )}
      {rango && (
        <div className="context-range">
          {ctx.tipo === 'General' ? <Lock size={14} /> : <CalendarClock size={14} />}
          Proyecto general · imputable {rango}
        </div>
      )}
    </div>
  )
}

function Stat({ label, value }: { label: string; value: number }) {
  return (
    <div className="stat">
      <span className="stat-value">{formatHours(value)} h</span>
      <span className="stat-label">{label}</span>
    </div>
  )
}
