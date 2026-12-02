import { Check, Eye, FolderKanban, UserCheck } from 'lucide-react'
import { useEffect, useMemo, useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { api } from '../api/client'
import type { PersonaProyectoRow, ProyectoResumible, SituacionProyecto } from '../api/types'
import { DataTable, type Column } from '../components/DataTable'
import { proyectoTitulo } from '../components/imputaciones/proyectoLabel'
import { PageBody, PageHeader } from '../components/Layout'
import { Saldo } from '../components/Saldo'
import { SearchSelect } from '../components/SearchSelect'
import { useToast } from '../components/Toast'
import { formatDate } from '../lib/dates'
import { formatHours } from '../lib/format'
import { descripcionTipoPresupuesto } from '../lib/tiposPresupuesto'

const columnas: Column<PersonaProyectoRow>[] = [
  { key: 'nombre', header: 'Usuario', render: (p) => p.nombre ?? p.email },
  { key: 'email', header: 'Email' },
  {
    key: 'asignado', header: 'Asignado', width: '110px', align: 'center',
    render: (p) => p.asignado ? <Check size={16} aria-label="Sí" /> : <span className="muted">No</span>,
  },
  { key: 'horas', header: 'Horas imputadas', kind: 'hours', width: '150px' },
  { key: 'dias', header: 'Días con horas', kind: 'number', width: '140px' },
  { key: 'ultimaImputacion', header: 'Última imputación', kind: 'date', width: '160px' },
]

/**
 * Situación de un proyecto general y de sus personas. Usuario: proyectos asignados o que supervisa;
 * admin: todos. Admin y supervisor ven todas las personas; un usuario normal, solo su fila.
 */
export default function ResumenProyectosPage() {
  const toast = useToast()
  const [params, setParams] = useSearchParams()
  const [proyectos, setProyectos] = useState<ProyectoResumible[] | null>(null)
  const [situacion, setSituacion] = useState<SituacionProyecto | null>(null)
  const seleccionado = params.get('proyecto')

  useEffect(() => {
    api.get<ProyectoResumible[]>('/api/resumen-proyectos/proyectos')
      .then(setProyectos)
      .catch((e) => { toast.error(e); setProyectos([]) })
  }, [toast])

  useEffect(() => {
    setSituacion(null)
    if (!seleccionado) return
    let cancelled = false
    api.get<SituacionProyecto>(`/api/resumen-proyectos/${seleccionado}`)
      .then((s) => !cancelled && setSituacion(s))
      .catch((e) => !cancelled && toast.error(e))
    return () => { cancelled = true }
  }, [seleccionado, toast])

  const opciones = useMemo(() => proyectos?.map((p) => ({
    value: String(p.id),
    label: p.fase && p.fase !== p.nombre ? `${proyectoTitulo(p)} · ${p.fase}` : proyectoTitulo(p),
    sub: [p.cliente, rango(p.fechaDesde, p.fechaHasta), p.esSupervisor ? 'supervisas este proyecto' : null].filter(Boolean).join(' · '),
  })) ?? null, [proyectos])

  function elegir(id: string | null) {
    const next = new URLSearchParams(params)
    if (id) next.set('proyecto', id)
    else next.delete('proyecto')
    setParams(next, { replace: true })
  }

  return (
    <>
      <PageHeader title="Resumen proyectos" subtitle="Situación de los proyectos en los que participas.">
        <div className="filters page-header-filter">
          <FolderKanban size={16} className="muted" />
          <SearchSelect options={opciones} value={seleccionado} onChange={elegir} placeholder="Buscar proyecto" ariaLabel="Proyecto" />
        </div>
      </PageHeader>
      <PageBody>
        {proyectos?.length === 0 && <div className="empty-state"><p>No tienes proyectos asignados.</p></div>}
        {proyectos && proyectos.length > 0 && !seleccionado && (
          <div className="empty-state"><p>Elige un proyecto para ver su situación.</p></div>
        )}

        {situacion && (
          <>
            <section className="resumen-situacion">
              <h2>
                {proyectoTitulo(situacion)}
                {situacion.fase && situacion.fase !== situacion.nombre && <span className="muted"> · {situacion.fase}</span>}
              </h2>
              <p className="muted">
                {[situacion.cliente, situacion.supervisorEmail && `Supervisor: ${situacion.supervisorNombre ?? situacion.supervisorEmail}`]
                  .filter(Boolean).join(' · ')}
              </p>
              <div className="table-scroll">
                <table className="simple-table situacion-table">
                  <thead>
                    <tr>
                      <th>Inicio</th><th>Fin</th><th>Personas</th><th>Con horas imputadas</th>
                      <th>Total horas imputadas</th><th>Presupuesto</th><th>Saldo</th>
                    </tr>
                  </thead>
                  <tbody>
                    <tr>
                      <td>{formatDate(situacion.fechaDesde)}</td>
                      <td>{situacion.fechaHasta ? formatDate(situacion.fechaHasta) : <span className="muted">sin fin</span>}</td>
                      <td className="num">{situacion.personas}</td>
                      <td className="num">{situacion.personasConHoras}</td>
                      <td className="num">{formatHours(situacion.horas)} h</td>
                      <td className="num" title={descripcionTipoPresupuesto(situacion.tipoPresupuesto)}>
                        {formatHours(situacion.presupuesto)} h
                        {situacion.presupuesto > 0 && situacion.tipoPresupuesto && <span className="badge">{situacion.tipoPresupuesto}</span>}
                      </td>
                      <td className="num">
                        <Saldo value={situacion.saldo} sufijo=" h" periodo={situacion.saldoPeriodo} />
                        {situacion.presupuesto > 0 && situacion.saldoPeriodo && <div className="hint">{situacion.saldoPeriodo}</div>}
                      </td>
                    </tr>
                  </tbody>
                </table>
              </div>
            </section>

            <section className="resumen-personas">
              <h3>
                Personas del proyecto
                <span className="hint">
                  {situacion.veTodasLasPersonas
                    ? <><Eye size={13} /> Ves a todas las personas del proyecto</>
                    : <><UserCheck size={13} /> Solo ves tus horas</>}
                </span>
              </h3>
              <DataTable<PersonaProyectoRow>
                key={situacion.id}
                endpoint={`/api/resumen-proyectos/${situacion.id}/personas`}
                columns={columnas}
                rowKey={(p) => p.email}
                defaultSort={{ key: 'horas', dir: 'desc' }}
                exportName={`Personas ${situacion.codigo ?? situacion.nombre}`}
                emptyText="Nadie tiene horas ni está asignado a este proyecto."
              />
            </section>
          </>
        )}
      </PageBody>
    </>
  )
}

function rango(desde: string | null, hasta: string | null) {
  if (!desde) return null
  return hasta ? `${formatDate(desde)} – ${formatDate(hasta)}` : `desde ${formatDate(desde)}`
}
