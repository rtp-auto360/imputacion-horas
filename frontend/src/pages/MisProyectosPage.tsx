import { Lock } from 'lucide-react'
import type { MiProyectoRow } from '../api/types'
import { DataTable, type Column } from '../components/DataTable'
import { PageBody, PageHeader } from '../components/Layout'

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
  { key: 'horas', header: 'Horas', kind: 'hours', width: '100px' },
]

// Fase 3: listado. El CRUD de proyectos personales llega en la fase 4 (tarea 4.5).
export default function MisProyectosPage() {
  return (
    <>
      <PageHeader title="Mis proyectos" subtitle="Tus proyectos personales y los generales que tienes asignados." />
      <PageBody>
        <DataTable<MiProyectoRow>
          endpoint="/api/proyectos"
          columns={columns}
          rowKey={(p) => p.id}
          defaultSort={{ key: 'nombre', dir: 'asc' }}
          exportName="Mis proyectos"
          emptyText="Todavía no tienes proyectos."
        />
      </PageBody>
    </>
  )
}
