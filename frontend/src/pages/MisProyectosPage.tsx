import { Lock, Pencil, Plus, Trash2 } from 'lucide-react'
import { useState } from 'react'
import { api } from '../api/client'
import type { MiProyectoRow, ProyectoForm } from '../api/types'
import { ConfirmDialog } from '../components/ConfirmDialog'
import { DataTable, type Column } from '../components/DataTable'
import { PageBody, PageHeader } from '../components/Layout'
import { ProyectoFormModal } from '../components/ProyectoFormModal'
import { Saldo } from '../components/Saldo'
import { useToast } from '../components/Toast'
import { formatHours } from '../lib/format'

const columns: Column<MiProyectoRow>[] = [
  { key: 'codigo', header: 'Código', width: '110px' },
  { key: 'nombre', header: 'Nombre' },
  { key: 'cliente', header: 'Cliente' },
  { key: 'fase', header: 'Fase' },
  {
    key: 'tipo', header: 'Tipo', width: '120px',
    render: (p) => <span className={`badge badge-${p.tipo.toLowerCase()}`}>{p.tipo === 'General' && <Lock size={12} />}{p.tipo}</span>,
  },
  { key: 'fechaDesde', header: 'Válido desde', kind: 'date', width: '130px' },
  { key: 'fechaHasta', header: 'Válido hasta', kind: 'date', width: '130px' },
  { key: 'horas', header: 'Mis horas', kind: 'hours', width: '100px' },
  { key: 'presupuesto', header: 'Presupuesto (h)', kind: 'hours', width: '130px' },
  { key: 'saldo', header: 'Saldo (h)', kind: 'hours', width: '100px', render: (p) => <Saldo value={p.saldo} periodo={p.saldoPeriodo} /> },
]

const toBody = (f: ProyectoForm) => ({ codigo: f.codigo, nombre: f.nombre, cliente: f.cliente, fase: f.fase, descripcion: f.descripcion })

export default function MisProyectosPage() {
  const toast = useToast()
  const [refresh, setRefresh] = useState(0)
  const [form, setForm] = useState<{ row?: MiProyectoRow } | null>(null)
  const [deleting, setDeleting] = useState<MiProyectoRow | null>(null)
  const reload = () => setRefresh((n) => n + 1)

  async function submit(f: ProyectoForm) {
    if (form?.row) {
      await api.put(`/api/proyectos/${form.row.id}`, toBody(f))
      toast.success('Proyecto actualizado.')
    } else {
      await api.post('/api/proyectos', toBody(f))
      toast.success('Proyecto creado.')
    }
    reload()
  }

  return (
    <>
      <PageHeader title="Mis proyectos" subtitle="Tus proyectos personales y los generales que tienes asignados (estos solo los gestiona un administrador).">
        <button className="btn btn-primary" onClick={() => setForm({})}><Plus size={18} /> Nuevo proyecto</button>
      </PageHeader>
      <PageBody>
        <DataTable<MiProyectoRow>
          endpoint="/api/proyectos"
          columns={columns}
          rowKey={(p) => p.id}
          defaultSort={{ key: 'nombre', dir: 'asc' }}
          exportName="Mis proyectos"
          emptyText="Todavía no tienes proyectos."
          refreshKey={refresh}
          actions={(p) => p.editable ? (
            <>
              <button className="btn-icon" title="Modificar" aria-label="Modificar" onClick={() => setForm({ row: p })}><Pencil size={16} /></button>
              <button className="btn-icon" aria-label="Eliminar" disabled={!p.eliminable}
                title={p.eliminable ? 'Eliminar' : `No se puede eliminar: tiene ${formatHours(p.horas)} h imputadas`}
                onClick={() => setDeleting(p)}>
                <Trash2 size={16} />
              </button>
            </>
          ) : <span className="lock-hint" title="Proyecto general: lo gestiona un administrador"><Lock size={15} /></span>}
        />
      </PageBody>

      {form && (
        <ProyectoFormModal
          title={form.row ? 'Modificar proyecto' : 'Nuevo proyecto personal'}
          general={false}
          initial={form.row ? {
            codigo: form.row.codigo ?? '', nombre: form.row.nombre, cliente: form.row.cliente ?? '',
            fase: form.row.fase ?? '', descripcion: form.row.descripcion ?? '',
          } : undefined}
          onSubmit={submit}
          onClose={() => setForm(null)}
        />
      )}
      {deleting && (
        <ConfirmDialog
          danger
          title="Eliminar proyecto"
          confirmLabel="Eliminar"
          message={<>¿Eliminar el proyecto <strong>{deleting.nombre}</strong>?</>}
          onConfirm={async () => {
            try {
              await api.del(`/api/proyectos/${deleting.id}`)
              toast.success('Proyecto eliminado.')
              reload()
            } catch (e) {
              toast.error(e)
              throw e
            }
          }}
          onClose={() => setDeleting(null)}
        />
      )}
    </>
  )
}
