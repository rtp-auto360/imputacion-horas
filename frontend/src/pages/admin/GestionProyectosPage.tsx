import { FileUp, FolderKanban, Lock, Pencil, Plus, Trash2, User, Users } from 'lucide-react'
import { useMemo, useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { api } from '../../api/client'
import type { ImpactoBorrado, ProyectoAdminRow, ProyectoForm } from '../../api/types'
import { ConfirmDialog } from '../../components/ConfirmDialog'
import { DataTable, type Column } from '../../components/DataTable'
import { PageBody, PageHeader } from '../../components/Layout'
import { ImportarProyectosModal } from '../../components/ImportarProyectosModal'
import { ProyectoFormModal } from '../../components/ProyectoFormModal'
import { Saldo } from '../../components/Saldo'
import { SearchSelect } from '../../components/SearchSelect'
import { Tabs } from '../../components/Tabs'
import { useToast } from '../../components/Toast'
import { formatHours, hoursInputText } from '../../lib/format'
import { descripcionTipoPresupuesto, TIPOS_PRESUPUESTO } from '../../lib/tiposPresupuesto'
import { nombreUsuario, useUsuarios } from '../../lib/useUsuarios'

type Pestana = 'generales' | 'personales'

const generalesColumns: Column<ProyectoAdminRow>[] = [
  { key: 'codigo', header: 'Código', width: '110px' },
  { key: 'nombre', header: 'Nombre' },
  { key: 'cliente', header: 'Cliente' },
  { key: 'fase', header: 'Fase' },
  { key: 'fechaDesde', header: 'Válido desde', kind: 'date', width: '125px' },
  { key: 'fechaHasta', header: 'Válido hasta', kind: 'date', width: '125px' },
  {
    key: 'tipoPresupuesto', header: 'Tipo', width: '80px', align: 'center',
    render: (p) => p.tipoPresupuesto && <span className="badge" title={descripcionTipoPresupuesto(p.tipoPresupuesto)}>{p.tipoPresupuesto}</span>,
  },
  { key: 'presupuesto', header: 'Presupuesto (h)', kind: 'hours', width: '130px' },
  { key: 'usuarios', header: 'Usuarios', kind: 'number', width: '100px' },
  { key: 'horas', header: 'Horas', kind: 'hours', width: '90px' },
  { key: 'saldo', header: 'Saldo (h)', kind: 'hours', width: '100px', render: (p) => <Saldo value={p.saldo} periodo={p.saldoPeriodo} /> },
]

const personalesColumns: Column<ProyectoAdminRow>[] = [
  { key: 'propietarioNombre', header: 'Usuario', render: (p) => p.propietarioNombre ?? p.propietarioEmail },
  { key: 'codigo', header: 'Código', width: '110px' },
  { key: 'nombre', header: 'Nombre' },
  { key: 'cliente', header: 'Cliente' },
  { key: 'fase', header: 'Fase' },
  { key: 'horas', header: 'Horas', kind: 'hours', width: '90px' },
  { key: 'creadoEn', header: 'Creado', kind: 'datetime', width: '150px' },
]

const toBody = (f: ProyectoForm, general: boolean) => ({
  codigo: f.codigo, nombre: f.nombre, cliente: f.cliente, fase: f.fase, descripcion: f.descripcion,
  fechaDesde: general ? f.fechaDesde : null, fechaHasta: general ? f.fechaHasta || null : null,
  presupuesto: general ? Number(f.presupuesto ?? 0) : null,
  tipoPresupuesto: general ? f.tipoPresupuesto : null,
  supervisorEmail: general ? f.supervisorEmail ?? '' : null,
})

const toForm = (p: ProyectoAdminRow): ProyectoForm => ({
  codigo: p.codigo ?? '', nombre: p.nombre, cliente: p.cliente ?? '', fase: p.fase ?? '', descripcion: p.descripcion ?? '',
  fechaDesde: p.fechaDesde ?? '', fechaHasta: p.fechaHasta ?? '', presupuesto: hoursInputText(p.presupuesto), tipoPresupuesto: p.tipoPresupuesto ?? undefined,
  supervisorEmail: p.supervisorEmail ?? '',
})

export default function GestionProyectosPage() {
  const toast = useToast()
  const navigate = useNavigate()
  const usuarios = useUsuarios()
  const [tab, setTab] = useState<Pestana>('generales')
  const [usuario, setUsuario] = useState<string | null>(null)
  const [refresh, setRefresh] = useState(0)
  const [form, setForm] = useState<{ row?: ProyectoAdminRow; general: boolean } | null>(null)
  const [borrar, setBorrar] = useState<{ row: ProyectoAdminRow; impacto: ImpactoBorrado } | null>(null)
  const [importando, setImportando] = useState(false)
  const reload = () => setRefresh((n) => n + 1)
  const general = tab === 'generales'

  const userOptions = useMemo(
    () => usuarios?.map((u) => ({ value: u.email, label: nombreUsuario(u), sub: u.email })) ?? null,
    [usuarios])

  /** Usuarios con acceso; si el supervisor actual ya no lo tiene, se añade para no ocultarlo. */
  function opcionesSupervisor(row?: ProyectoAdminRow) {
    if (!userOptions) return null
    if (!row?.supervisorEmail || userOptions.some((o) => o.value === row.supervisorEmail)) return userOptions
    return [
      { value: row.supervisorEmail, label: `${row.supervisorNombre ?? row.supervisorEmail} (sin acceso)`, sub: row.supervisorEmail },
      ...userOptions,
    ]
  }

  async function submit(f: ProyectoForm) {
    const isGeneral = form!.general
    if (form?.row) {
      await api.put(`/api/admin/proyectos/${form.row.id}`, toBody(f, isGeneral))
      toast.success('Proyecto actualizado.')
    } else {
      await api.post('/api/admin/proyectos/generales', toBody(f, true))
      toast.success('Proyecto general creado.')
    }
    reload()
  }

  async function pedirBorrado(row: ProyectoAdminRow) {
    try {
      setBorrar({ row, impacto: await api.get<ImpactoBorrado>(`/api/admin/proyectos/${row.id}/impacto`) })
    } catch (e) {
      toast.error(e)
    }
  }

  const actions = (p: ProyectoAdminRow) => (
    <>
      {general && (
        <button className="btn-icon" title="Asignar usuarios" aria-label="Asignar usuarios"
          onClick={() => navigate(`/admin/asignaciones?proyecto=${p.id}`)}>
          <Users size={16} />
        </button>
      )}
      <button className="btn-icon" title="Modificar" aria-label="Modificar" onClick={() => setForm({ row: p, general })}><Pencil size={16} /></button>
      <button className="btn-icon" title="Eliminar" aria-label="Eliminar" onClick={() => pedirBorrado(p)}><Trash2 size={16} /></button>
    </>
  )

  return (
    <>
      <PageHeader title="Gestión de proyectos" subtitle="Proyectos generales (los gestiona un administrador) y personales de todos los usuarios.">
        {general && (
          <>
            <button className="btn btn-secondary" onClick={() => setImportando(true)}><FileUp size={18} /> Importar Excel</button>
            <button className="btn btn-primary" onClick={() => setForm({ general: true })}><Plus size={18} /> Nuevo proyecto general</button>
          </>
        )}
      </PageHeader>
      <PageBody>
        <Tabs<Pestana>
          tabs={[
            { key: 'generales', label: 'Generales', icon: <Lock size={16} /> },
            { key: 'personales', label: 'Personales', icon: <FolderKanban size={16} /> },
          ]}
          active={tab}
          onChange={setTab}
        />

        {general ? (
          <>
          <p className="legend" aria-label="Leyenda de tipos de presupuesto">
            <strong>Tipo:</strong>
            {TIPOS_PRESUPUESTO.map((t) => (
              <span key={t.codigo}><span className="badge">{t.codigo}</span> {t.descripcion}</span>
            ))}
          </p>
          <DataTable<ProyectoAdminRow>
            key="generales"
            endpoint="/api/admin/proyectos/generales"
            columns={generalesColumns}
            rowKey={(p) => p.id}
            defaultSort={{ key: 'nombre', dir: 'asc' }}
            exportName="Proyectos generales"
            emptyText="No hay proyectos generales."
            refreshKey={refresh}
            actions={actions}
            rowTitle={(p) => p.supervisorEmail
              ? `Supervisor: ${p.supervisorNombre ?? p.supervisorEmail} (${p.supervisorEmail})`
              : 'Sin supervisor'}
          />
          </>
        ) : (
          <>
            <div className="filters">
              <User size={16} className="muted" />
              <SearchSelect options={userOptions} value={usuario} onChange={setUsuario}
                placeholder="Buscar usuario" emptyLabel="Todos los usuarios" ariaLabel="Usuario" />
            </div>
            <DataTable<ProyectoAdminRow>
              key="personales"
              endpoint="/api/admin/proyectos/personales"
              params={{ usuario }}
              columns={personalesColumns}
              rowKey={(p) => p.id}
              defaultSort={{ key: 'propietarioNombre', dir: 'asc' }}
              exportName="Proyectos personales"
              emptyText="No hay proyectos personales."
              refreshKey={refresh}
              actions={actions}
            />
          </>
        )}
      </PageBody>

      {form && (
        <ProyectoFormModal
          title={form.row ? `Modificar proyecto ${form.general ? 'general' : 'personal'}` : 'Nuevo proyecto general'}
          general={form.general}
          supervisores={form.general ? opcionesSupervisor(form.row) : undefined}
          initial={form.row ? toForm(form.row) : undefined}
          onSubmit={submit}
          onClose={() => setForm(null)}
        />
      )}
      {importando && <ImportarProyectosModal onClose={() => setImportando(false)} onImported={reload} />}
      {borrar && (
        <ConfirmDialog
          danger
          title="Eliminar proyecto"
          confirmLabel={borrar.impacto.imputaciones > 0 ? 'Eliminar proyecto e imputaciones' : 'Eliminar'}
          message={borrar.impacto.imputaciones > 0 ? (
            <>
              <p>El proyecto <strong>{borrar.row.nombre}</strong> tiene <strong>{formatHours(borrar.impacto.horas)} h imputadas</strong> ({borrar.impacto.imputaciones} imputaciones de {borrar.impacto.usuarios} usuario{borrar.impacto.usuarios === 1 ? '' : 's'}).</p>
              <p>Se eliminarán el proyecto y todas sus imputaciones. Esta acción no se puede deshacer.</p>
            </>
          ) : <>¿Eliminar el proyecto <strong>{borrar.row.nombre}</strong>? No tiene horas imputadas.</>}
          onConfirm={async () => {
            try {
              await api.del(`/api/admin/proyectos/${borrar.row.id}`, { confirmar: true })
              toast.success('Proyecto eliminado.')
              reload()
            } catch (e) {
              toast.error(e)
              throw e
            }
          }}
          onClose={() => setBorrar(null)}
        />
      )}
    </>
  )
}
