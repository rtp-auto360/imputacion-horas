import { CalendarDays, CalendarRange, ChevronLeft, ChevronRight, LocateFixed } from 'lucide-react'
import { useEffect, useState } from 'react'
import { api } from '../api/client'
import type { ResumenAnual } from '../api/types'
import { proyectoTitulo } from '../components/imputaciones/proyectoLabel'
import { PageBody, PageHeader } from '../components/Layout'
import { Saldo } from '../components/Saldo'
import { useToast } from '../components/Toast'
import { formatDate } from '../lib/dates'
import { formatHours } from '../lib/format'

/** Horas por proyecto mes a mes o semana a semana de un año, independiente del periodo de "Mis horas". */
export default function ResumenAnualPage() {
  const toast = useToast()
  const actual = new Date().getFullYear()
  const [anio, setAnio] = useState(actual)
  const [agrupacion, setAgrupacion] = useState<'mes' | 'semana'>('mes')
  const [data, setData] = useState<ResumenAnual | null>(null)

  useEffect(() => {
    let cancelled = false
    api.get<ResumenAnual>('/api/imputaciones/anual', { anio, agrupacion })
      .then((r) => !cancelled && setData(r))
      .catch((e) => toast.error(e))
    return () => { cancelled = true }
  }, [anio, agrupacion, toast])

  const cell = (v: number) => (v ? formatHours(v) : <span className="zero">–</span>)

  return (
    <>
      <PageHeader title="Resumen anual" subtitle="Tus horas por proyecto a lo largo del año.">
        <div className="segmented">
          <button className={agrupacion === 'mes' ? 'active' : ''} onClick={() => setAgrupacion('mes')}><CalendarRange size={16} /> Meses</button>
          <button className={agrupacion === 'semana' ? 'active' : ''} onClick={() => setAgrupacion('semana')}><CalendarDays size={16} /> Semanas</button>
        </div>
        <div className="period-arrows">
          <button className="btn-icon" onClick={() => setAnio((a) => a - 1)} title="Año anterior"><ChevronLeft size={18} /></button>
          <span className="period-label year">{anio}</span>
          <button className="btn-icon" onClick={() => setAnio((a) => a + 1)} title="Año siguiente"><ChevronRight size={18} /></button>
        </div>
        <button className={`btn btn-secondary${anio === actual ? ' active' : ''}`} disabled={anio === actual} onClick={() => setAnio(actual)}>
          <LocateFixed size={16} /> Año actual
        </button>
      </PageHeader>

      <PageBody>
        {data && data.filas.length === 0 ? (
          <div className="empty-state"><p>No tienes horas imputadas en {anio}.</p></div>
        ) : data && (
          <div className="table-scroll">
            <table className="matrix">
              <thead>
                <tr>
                  <th className="matrix-name">Proyecto</th>
                  {data.periodos.map((p) => (
                    <th key={p.indice} title={`${formatDate(p.desde)} – ${formatDate(p.hasta)}`}>{p.etiqueta}</th>
                  ))}
                  <th className="matrix-total">Total</th>
                  <th className="matrix-budget" title="Horas presupuestadas del proyecto">Presupuesto</th>
                  <th className="matrix-budget" title="Presupuesto − horas de todos los usuarios en el periodo del tipo de presupuesto (C total, A año, M mes, S semana). Pasa el ratón por cada saldo para ver su periodo.">Saldo</th>
                </tr>
              </thead>
              <tbody>
                {data.filas.map((f) => (
                  <tr key={f.proyectoId}>
                    <td className="matrix-name" title={f.fase ? `${proyectoTitulo(f)} · ${f.fase}` : proyectoTitulo(f)}>
                      {proyectoTitulo(f)}{f.fase && <span className="muted"> · {f.fase}</span>}
                    </td>
                    {f.valores.map((v, i) => <td key={i}>{cell(v)}</td>)}
                    <td className="matrix-total">{formatHours(f.total)}</td>
                    <td className="matrix-budget">{formatHours(f.presupuesto)}</td>
                    <td className="matrix-budget"><Saldo value={f.saldo} periodo={f.saldoPeriodo} /></td>
                  </tr>
                ))}
              </tbody>
              <tfoot>
                <tr>
                  <td className="matrix-name">Total</td>
                  {data.totales.map((v, i) => <td key={i}>{cell(v)}</td>)}
                  <td className="matrix-total">{formatHours(data.total)}</td>
                  <td className="matrix-budget" />
                  <td className="matrix-budget" />
                </tr>
              </tfoot>
            </table>
          </div>
        )}
      </PageBody>
    </>
  )
}
