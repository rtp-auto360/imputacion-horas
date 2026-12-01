import { Check, X } from 'lucide-react'
import { useEffect, useMemo, useState } from 'react'
import { api } from '../../api/client'
import type { ProyectoImputable, ReglasImputacion, ResumenPeriodo } from '../../api/types'
import { formatDate, today, type IsoDate } from '../../lib/dates'
import { formatHours } from '../../lib/format'
import { motivoBloqueo } from '../../lib/reglas'
import { HoursInput } from '../HoursInput'
import { Modal } from '../Modal'
import { useToast } from '../Toast'
import { ContextPanel } from './ContextPanel'
import { proyectoSubtitulo, proyectoTitulo } from './proyectoLabel'

type Props = {
  reglas: ReglasImputacion
  /** Fecha propuesta (p.ej. hoy o el último día del periodo visible). */
  fechaInicial: IsoDate
  /** Horas ya imputadas por día en el periodo visible (valor inicial mientras se consulta el día). */
  totalesDia: Record<IsoDate, number>
  proyectoInicial?: number
  onClose: () => void
  onSaved: () => void
}

export function AddImputacionModal({ reglas, fechaInicial, totalesDia, proyectoInicial, onClose, onSaved }: Props) {
  const toast = useToast()
  const [fecha, setFecha] = useState<IsoDate>(fechaInicial)
  const [proyectos, setProyectos] = useState<ProyectoImputable[] | null>(null)
  const [proyectoId, setProyectoId] = useState<number | null>(proyectoInicial ?? null)
  const [horas, setHoras] = useState<number | null>(null)
  const [saving, setSaving] = useState(false)

  // Solo proyectos válidos en la fecha elegida.
  useEffect(() => {
    let cancelled = false
    api.get<ProyectoImputable[]>('/api/proyectos/imputables', { fecha })
      .then((list) => {
        if (cancelled) return
        setProyectos(list)
        setProyectoId((id) => (id !== null && list.some((p) => p.id === id) ? id : null))
      })
      .catch((e) => toast.error(e))
    return () => { cancelled = true }
  }, [fecha, toast])

  // Horas ya imputadas ese día en todos los proyectos (puede estar fuera del periodo visible).
  const [yaDia, setYaDia] = useState<number>(totalesDia[fechaInicial] ?? 0)
  useEffect(() => {
    let cancelled = false
    api.get<ResumenPeriodo>('/api/imputaciones/resumen', { desde: fecha, hasta: fecha })
      .then((r) => !cancelled && setYaDia(r.total))
      .catch(() => {})
    return () => { cancelled = true }
  }, [fecha])

  const proyecto = proyectos?.find((p) => p.id === proyectoId) ?? null
  const bloqueo = motivoBloqueo(fecha, proyecto, reglas)
  const disponible = Math.max(reglas.maxHorasDia - yaDia, 0)
  const excede = horas !== null && yaDia + horas > reglas.maxHorasDia
  const valido = proyecto !== null && horas !== null && horas > 0 && !bloqueo && !excede

  const generales = useMemo(() => proyectos?.filter((p) => p.tipo === 'General') ?? [], [proyectos])
  const personales = useMemo(() => proyectos?.filter((p) => p.tipo === 'Personal') ?? [], [proyectos])

  async function save() {
    if (!valido) return
    setSaving(true)
    try {
      await api.post('/api/imputaciones', { proyectoId, fecha, horas })
      toast.success(`Imputadas ${formatHours(horas)} h el ${formatDate(fecha)}.`)
      onSaved()
      onClose()
    } catch (e) {
      toast.error(e)
    } finally {
      setSaving(false)
    }
  }

  return (
    <Modal
      title="Añadir imputación"
      onClose={onClose}
      footer={
        <>
          <button className="btn btn-secondary" onClick={onClose}><X size={16} /> Cancelar</button>
          <button className="btn btn-primary" onClick={save} disabled={!valido || saving}><Check size={16} /> Guardar</button>
        </>
      }
    >
      <form className="form" onSubmit={(e) => { e.preventDefault(); void save() }}>
        <label className="field">
          <span>Fecha</span>
          <input className="input" type="date" value={fecha} max={today()} required
            onChange={(e) => e.target.value && setFecha(e.target.value)} />
        </label>

        <label className="field">
          <span>Proyecto</span>
          <select className="input" value={proyectoId ?? ''} onChange={(e) => setProyectoId(e.target.value ? Number(e.target.value) : null)}>
            <option value="">{proyectos === null ? 'Cargando…' : proyectos.length ? 'Elige un proyecto' : 'No hay proyectos válidos en esta fecha'}</option>
            {generales.length > 0 && (
              <optgroup label="Generales">
                {generales.map((p) => <option key={p.id} value={p.id}>{label(p)}</option>)}
              </optgroup>
            )}
            {personales.length > 0 && (
              <optgroup label="Personales">
                {personales.map((p) => <option key={p.id} value={p.id}>{label(p)}</option>)}
              </optgroup>
            )}
          </select>
        </label>

        {proyecto && <ContextPanel proyectoId={proyecto.id} />}

        <div className="field">
          <span>Horas</span>
          <div className="field-row">
            <HoursInput value={horas} onChange={setHoras} max={reglas.maxHorasDia} ariaLabel="Horas" />
            <span className={`hint${excede ? ' hint-error' : ''}`}>
              {bloqueo
                ? bloqueo
                : excede
                  ? `Superas el máximo diario: ya tienes ${formatHours(yaDia)} h ese día (máx. ${formatHours(reglas.maxHorasDia)} h).`
                  : `Disponibles ese día: ${formatHours(disponible)} h de ${formatHours(reglas.maxHorasDia)} h.`}
            </span>
          </div>
        </div>
        <button type="submit" hidden />
      </form>
    </Modal>
  )
}

function label(p: ProyectoImputable) {
  const sub = proyectoSubtitulo(p)
  return sub ? `${proyectoTitulo(p)} (${sub})` : proyectoTitulo(p)
}
