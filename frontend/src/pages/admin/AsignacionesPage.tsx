import { FolderKanban, List, Save, Undo2, User } from 'lucide-react'
import { useEffect, useMemo, useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { api } from '../../api/client'
import type { AsignacionRow } from '../../api/types'
import { CheckList } from '../../components/CheckList'
import { DataTable, type Column } from '../../components/DataTable'
import { proyectoTitulo } from '../../components/imputaciones/proyectoLabel'
import { PageBody, PageHeader } from '../../components/Layout'
import { SearchSelect } from '../../components/SearchSelect'
import { Tabs } from '../../components/Tabs'
import { useToast } from '../../components/Toast'
import { formatDate } from '../../lib/dates'
import { rangoTexto } from '../../lib/reglas'
import { nombreUsuario, useGenerales, useUsuarios } from '../../lib/useUsuarios'

type Modo = 'proyecto' | 'usuario' | 'todas'

const columns: Column<AsignacionRow>[] = [
  { key: 'codigo', header: 'Código', width: '110px' },
  { key: 'proyecto', header: 'Proyecto' },
  { key: 'cliente', header: 'Cliente' },
  { key: 'usuarioNombre', header: 'Usuario', render: (a) => a.usuarioNombre ?? a.usuarioEmail },
  { key: 'usuarioEmail', header: 'Email' },
  { key: 'fechaDesde', header: 'Válido desde', kind: 'date', width: '125px' },
  { key: 'fechaHasta', header: 'Válido hasta', kind: 'date', width: '125px' },
  { key: 'asignadoEn', header: 'Asignado', kind: 'datetime', width: '150px' },
]

/**
 * Asignación ágil de proyectos generales: un proyecto a varios usuarios o varios proyectos
 * a un usuario (lista de casillas con buscador), más el listado completo de asignaciones.
 */
export default function AsignacionesPage() {
  const toast = useToast()
  const [params, setParams] = useSearchParams()
  const usuarios = useUsuarios()
  const generales = useGenerales()
  const [modo, setModo] = useState<Modo>(params.get('usuario') ? 'usuario' : 'proyecto')
  const [proyecto, setProyecto] = useState<string | null>(params.get('proyecto'))
  const [usuario, setUsuario] = useState<string | null>(params.get('usuario'))
  const [original, setOriginal] = useState<Set<string> | null>(null)
  const [seleccion, setSeleccion] = useState<Set<string>>(new Set())
  const [saving, setSaving] = useState(false)
  const [refresh, setRefresh] = useState(0)

  const clave = modo === 'proyecto' ? proyecto : modo === 'usuario' ? usuario : null

  // Carga el conjunto actual del proyecto o usuario elegido.
  useEffect(() => {
    setOriginal(null)
    if (!clave || modo === 'todas') return
    let cancelled = false
    const url = modo === 'proyecto'
      ? `/api/admin/asignaciones/proyecto/${clave}`
      : `/api/admin/asignaciones/usuario/${encodeURIComponent(clave)}`
    api.get<(string | number)[]>(url)
      .then((list) => {
        if (cancelled) return
        const set = new Set(list.map(String))
        setOriginal(set)
        setSeleccion(new Set(set))
      })
      .catch((e) => toast.error(e))
    return () => { cancelled = true }
  }, [clave, modo, refresh, toast])

  useEffect(() => {
    const next = new URLSearchParams()
    if (modo === 'proyecto' && proyecto) next.set('proyecto', proyecto)
    if (modo === 'usuario' && usuario) next.set('usuario', usuario)
    setParams(next, { replace: true })
  }, [modo, proyecto, usuario, setParams])

  const userOptions = useMemo(() => usuarios?.map((u) => ({ value: u.email, label: nombreUsuario(u), sub: `${u.email} · ${u.rol}` })) ?? null, [usuarios])
  const projectOptions = useMemo(() => generales?.map((p) => ({
    value: String(p.id),
    label: proyectoTitulo(p),
    sub: [p.cliente, p.fase, rangoTexto(p)].filter(Boolean).join(' · '),
  })) ?? null, [generales])

  const cambios = useMemo(() => {
    if (!original) return { altas: 0, bajas: 0 }
    return {
      altas: [...seleccion].filter((v) => !original.has(v)).length,
      bajas: [...original].filter((v) => !seleccion.has(v)).length,
    }
  }, [original, seleccion])
  const dirty = cambios.altas + cambios.bajas > 0

  async function save() {
    if (!clave) return
    setSaving(true)
    try {
      const r = modo === 'proyecto'
        ? await api.put<{ altas: number; bajas: number }>(`/api/admin/asignaciones/proyecto/${clave}`, { usuarios: [...seleccion] })
        : await api.put<{ altas: number; bajas: number }>(`/api/admin/asignaciones/usuario/${encodeURIComponent(clave)}`, { proyectos: [...seleccion].map(Number) })
      toast.success(`Asignaciones guardadas: ${r.altas} alta(s), ${r.bajas} baja(s).`)
      setRefresh((n) => n + 1)
    } catch (e) {
      toast.error(e)
    } finally {
      setSaving(false)
    }
  }

  const proyectoSel = generales?.find((p) => String(p.id) === proyecto)

  return (
    <>
      <PageHeader title="Asignaciones" subtitle="Qué usuarios pueden imputar en cada proyecto general.">
        {modo !== 'todas' && original && (
          <>
            {dirty && <span className="muted">{cambios.altas} alta(s) · {cambios.bajas} baja(s) sin guardar</span>}
            <button className="btn btn-secondary" disabled={!dirty || saving} onClick={() => setSeleccion(new Set(original))}><Undo2 size={16} /> Descartar</button>
            <button className="btn btn-primary" disabled={!dirty || saving} onClick={save}><Save size={18} /> Guardar</button>
          </>
        )}
      </PageHeader>
      <PageBody>
        <Tabs<Modo>
          tabs={[
            { key: 'proyecto', label: 'Por proyecto', icon: <FolderKanban size={16} /> },
            { key: 'usuario', label: 'Por usuario', icon: <User size={16} /> },
            { key: 'todas', label: 'Todas las asignaciones', icon: <List size={16} /> },
          ]}
          active={modo}
          onChange={setModo}
        />

        {modo === 'proyecto' && (
          <>
            <div className="filters">
              <FolderKanban size={16} className="muted" />
              <SearchSelect options={projectOptions} value={proyecto} onChange={setProyecto} placeholder="Buscar proyecto general" ariaLabel="Proyecto" />
              {proyectoSel?.fechaDesde && (
                <span className="muted">Imputable del {formatDate(proyectoSel.fechaDesde)}{proyectoSel.fechaHasta ? ` al ${formatDate(proyectoSel.fechaHasta)}` : ' en adelante'}</span>
              )}
            </div>
            {!proyecto && <div className="empty-state"><p>Elige un proyecto general para asignarle usuarios.</p></div>}
            {proyecto && original && userOptions && (
              <CheckList options={userOptions} selected={seleccion} onChange={setSeleccion} searchPlaceholder="Filtrar usuarios" />
            )}
          </>
        )}

        {modo === 'usuario' && (
          <>
            <div className="filters">
              <User size={16} className="muted" />
              <SearchSelect options={userOptions} value={usuario} onChange={setUsuario} placeholder="Buscar usuario" ariaLabel="Usuario" />
            </div>
            {!usuario && <div className="empty-state"><p>Elige un usuario para asignarle proyectos generales.</p></div>}
            {usuario && original && projectOptions && (
              <CheckList options={projectOptions} selected={seleccion} onChange={setSeleccion} searchPlaceholder="Filtrar proyectos" />
            )}
          </>
        )}

        {modo === 'todas' && (
          <DataTable<AsignacionRow>
            endpoint="/api/admin/asignaciones"
            columns={columns}
            rowKey={(a) => `${a.proyectoId}:${a.usuarioEmail}`}
            defaultSort={{ key: 'proyecto', dir: 'asc' }}
            exportName="Asignaciones"
            emptyText="No hay asignaciones."
            refreshKey={refresh}
          />
        )}
      </PageBody>
    </>
  )
}
