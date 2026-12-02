import { ChevronDown, ChevronRight, FileSpreadsheet, LoaderCircle, Lock, Pencil, Plus, Trash2 } from 'lucide-react'
import { useCallback, useEffect, useMemo, useState } from 'react'
import { api } from '../api/client'
import type { DiaImputacion, ProyectoPeriodo, ResumenPeriodo } from '../api/types'
import { ConfirmDialog } from '../components/ConfirmDialog'
import { AddImputacionModal } from '../components/imputaciones/AddImputacionModal'
import { EditHorasModal } from '../components/imputaciones/EditHorasModal'
import { proyectoSubtitulo, proyectoTitulo } from '../components/imputaciones/proyectoLabel'
import { PageBody, PageHeader } from '../components/Layout'
import { PeriodNav, periodFor, type Period } from '../components/PeriodNav'
import { useToast } from '../components/Toast'
import { daysBetween, formatDate, formatWeekday, formatWeekRange, formatMonth, isWeekend, today, type IsoDate } from '../lib/dates'
import { formatHours } from '../lib/format'
import { rangoTexto, useReglas } from '../lib/reglas'

const PERIOD_KEY = 'hp.periodo'

function initialPeriod(): Period {
  try {
    const saved = sessionStorage.getItem(PERIOD_KEY)
    if (saved) return JSON.parse(saved) as Period
  } catch { /* sin almacenamiento */ }
  return periodFor('semana', today())
}

type Confirmacion =
  | { kind: 'dia'; proyecto: ProyectoPeriodo; dia: DiaImputacion }
  | { kind: 'periodo'; proyecto: ProyectoPeriodo }

export default function MisHorasPage() {
  const toast = useToast()
  const reglas = useReglas()
  const [period, setPeriod] = useState<Period>(initialPeriod)
  const [data, setData] = useState<ResumenPeriodo | null>(null)
  const [reload, setReload] = useState(0)
  const [expanded, setExpanded] = useState<Set<number>>(new Set())
  const [soloConHoras, setSoloConHoras] = useState(false)
  const [adding, setAdding] = useState(false)
  const [exportando, setExportando] = useState(false)
  const [editing, setEditing] = useState<ProyectoPeriodo | null>(null)
  const [confirm, setConfirm] = useState<Confirmacion | null>(null)

  useEffect(() => {
    try { sessionStorage.setItem(PERIOD_KEY, JSON.stringify(period)) } catch { /* sin almacenamiento */ }
  }, [period])

  useEffect(() => {
    let cancelled = false
    api.get<ResumenPeriodo>('/api/imputaciones/resumen', { desde: period.desde, hasta: period.hasta })
      .then((r) => !cancelled && setData(r))
      .catch((e) => toast.error(e))
    return () => { cancelled = true }
  }, [period, reload, toast])

  const refresh = useCallback(() => setReload((n) => n + 1), [])

  const totalesDia = useMemo(
    () => Object.fromEntries((data?.totalesDia ?? []).map((t) => [t.fecha, t.horas])) as Record<IsoDate, number>,
    [data])

  const proyectos = (data?.proyectos ?? []).filter((p) => !soloConHoras || p.horas > 0)
  const periodoTexto = period.mode === 'semana' ? `la semana del ${formatWeekRange(period.desde)}` : formatMonth(period.desde)
  const hoy = today()
  const fechaPropuesta = hoy >= period.desde && hoy <= period.hasta ? hoy : period.hasta < hoy ? period.hasta : hoy

  /** "Fichero reporte horas" de Berocam de la semana visible (respeta "Solo proyectos con horas"). */
  async function exportarSemana() {
    setExportando(true)
    try {
      await api.download('/api/imputaciones/reporte-semanal', { fecha: period.desde, soloConHoras }, 'Fichero reporte horas.xlsx')
    } catch (e) {
      toast.error(e)
    } finally {
      setExportando(false)
    }
  }

  function toggle(id: number) {
    setExpanded((s) => {
      const next = new Set(s)
      if (next.has(id)) next.delete(id)
      else next.add(id)
      return next
    })
  }

  async function runConfirm(c: Confirmacion) {
    try {
      if (c.kind === 'dia') {
        await api.del(`/api/imputaciones/${c.dia.id}`)
        toast.success(`Eliminada la imputación del ${formatDate(c.dia.fecha)}.`)
      } else {
        await api.del(`/api/imputaciones/proyecto/${c.proyecto.proyectoId}`, { desde: period.desde, hasta: period.hasta })
        toast.success(`Eliminadas las horas de ${c.proyecto.nombre} en ${periodoTexto}.`)
      }
      refresh()
    } catch (e) {
      toast.error(e)
      throw e
    }
  }

  return (
    <>
      <PageHeader title="Mis horas">
        {period.mode === 'semana' && (
          <button className="btn btn-secondary" onClick={exportarSemana} disabled={exportando} title="Fichero reporte horas de la semana visible">
            {exportando ? <LoaderCircle size={18} className="spin" /> : <FileSpreadsheet size={18} />} Exportar Excel
          </button>
        )}
        <PeriodNav period={period} onChange={setPeriod} />
        <button className="btn btn-primary" onClick={() => setAdding(true)} disabled={!reglas}>
          <Plus size={18} /> Añadir
        </button>
      </PageHeader>

      <PageBody>
        {period.mode === 'semana' && reglas && (
          <div className="day-strip">
            {daysBetween(period.desde, period.hasta).map((d) => {
              const h = totalesDia[d] ?? 0
              const estado = h >= reglas.maxHorasDia ? 'full' : h > 0 ? 'partial' : ''
              return (
                <div key={d} className={`day-strip-cell ${estado}${d === hoy ? ' today' : ''}${isWeekend(d) ? ' weekend' : ''}`}>
                  <span className="day-strip-label">{formatWeekday(d)}</span>
                  <span className="day-strip-value">{formatHours(h)} <small>/ {formatHours(reglas.maxHorasDia)} h</small></span>
                </div>
              )
            })}
          </div>
        )}

        <div className="list-toolbar">
          <span className="table-count">Total del periodo: <strong>{formatHours(data?.total ?? 0)} h</strong></span>
          <label className="checkbox">
            <input type="checkbox" checked={soloConHoras} onChange={(e) => setSoloConHoras(e.target.checked)} />
            Solo proyectos con horas
          </label>
        </div>

        <div className="project-list">
          {data && proyectos.length === 0 && (
            <div className="empty-state">
              <p>{soloConHoras ? `No has imputado horas en ${periodoTexto}.` : 'No tienes proyectos en este periodo. Créalos en Mis proyectos o pide que te asignen uno.'}</p>
            </div>
          )}
          {proyectos.map((p) => {
            const open = expanded.has(p.proyectoId)
            const rango = rangoTexto(p)
            const rectificadas = p.dias.some((d) => d.rectificada)
            return (
              <div key={p.proyectoId} className={`project-row${open ? ' open' : ''}${p.horas === 0 ? ' empty' : ''}`}>
                <div className="project-main" onClick={() => toggle(p.proyectoId)} role="button" aria-expanded={open}>
                  <span className="project-chevron">{open ? <ChevronDown size={18} /> : <ChevronRight size={18} />}</span>
                  <div className="project-text">
                    <span className="project-title">
                      {proyectoTitulo(p)}
                      {p.tipo === 'General' && <span className="badge badge-general"><Lock size={12} /> General</span>}
                    </span>
                    <span className="project-sub">
                      {[proyectoSubtitulo(p), rango && `Imputable ${rango}`].filter(Boolean).join(' · ')}
                    </span>
                  </div>
                  <span className="project-hours">
                    {formatHours(p.horas)} h
                    {rectificadas && p.horasImputadas !== p.horas && <small>imputadas {formatHours(p.horasImputadas)} h</small>}
                  </span>
                  <div className="row-actions" onClick={(e) => e.stopPropagation()}>
                    <button className="btn-icon" title="Modificar horas" aria-label="Modificar horas" onClick={() => setEditing(p)} disabled={!reglas}>
                      <Pencil size={16} />
                    </button>
                    <button className="btn-icon" title={`Eliminar las horas del periodo`} aria-label="Eliminar las horas del periodo"
                      disabled={p.horas === 0 && p.dias.length === 0} onClick={() => setConfirm({ kind: 'periodo', proyecto: p })}>
                      <Trash2 size={16} />
                    </button>
                  </div>
                </div>

                {open && (
                  <div className="project-days">
                    {p.dias.length === 0 && <span className="muted">Sin imputaciones en este periodo.</span>}
                    {p.dias.map((d) => (
                      <div key={d.id} className="project-day">
                        <span className="project-day-date">{formatWeekday(d.fecha)} · {formatDate(d.fecha)}</span>
                        <span className="project-day-hours">
                          {d.rectificada && <Lock size={13} />}
                          {formatHours(d.horas)} h
                          {d.rectificada && d.horasImputadas !== d.horas && <small>(imputadas {formatHours(d.horasImputadas)} h)</small>}
                        </span>
                        <button className="btn-icon" disabled={d.rectificada}
                          title={d.rectificada ? 'Rectificada por un administrador' : 'Eliminar esta imputación'}
                          aria-label="Eliminar esta imputación"
                          onClick={() => setConfirm({ kind: 'dia', proyecto: p, dia: d })}>
                          <Trash2 size={15} />
                        </button>
                      </div>
                    ))}
                  </div>
                )}
              </div>
            )
          })}
        </div>
      </PageBody>

      {adding && reglas && (
        <AddImputacionModal reglas={reglas} fechaInicial={fechaPropuesta} totalesDia={totalesDia}
          onClose={() => setAdding(false)} onSaved={refresh} />
      )}
      {editing && reglas && (
        <EditHorasModal proyecto={editing} period={period} reglas={reglas} totalesDia={totalesDia}
          onClose={() => setEditing(null)} onSaved={refresh} />
      )}
      {confirm && (
        <ConfirmDialog
          danger
          title={confirm.kind === 'dia' ? 'Eliminar imputación' : 'Eliminar horas del periodo'}
          confirmLabel="Eliminar"
          message={confirm.kind === 'dia'
            ? <>Se eliminarán <strong>{formatHours(confirm.dia.horas)} h</strong> de <strong>{confirm.proyecto.nombre}</strong> del {formatDate(confirm.dia.fecha)}.</>
            : <>Se eliminarán las <strong>{formatHours(confirm.proyecto.horas)} h</strong> de <strong>{confirm.proyecto.nombre}</strong> en {periodoTexto}.</>}
          onConfirm={() => runConfirm(confirm)}
          onClose={() => setConfirm(null)}
        />
      )}
    </>
  )
}
