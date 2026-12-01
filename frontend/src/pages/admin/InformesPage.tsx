import { FolderKanban, List, Users } from 'lucide-react'
import { useState } from 'react'
import type { InformeRow } from '../../api/types'
import { DataTable, type Column } from '../../components/DataTable'
import { DateRangeFilter, type DateRange } from '../../components/DateRangeFilter'
import { PageBody, PageHeader } from '../../components/Layout'
import { Modal } from '../../components/Modal'
import { Tabs } from '../../components/Tabs'
import { formatDate } from '../../lib/dates'

type Agrupar = 'proyecto' | 'usuario' | 'detalle'

const c = {
  codigo: { key: 'codigo', header: 'Código', width: '100px' },
  proyecto: { key: 'proyecto', header: 'Proyecto' },
  cliente: { key: 'cliente', header: 'Cliente' },
  fase: { key: 'fase', header: 'Fase' },
  tipo: { key: 'tipo', header: 'Tipo', width: '100px' },
  usuario: { key: 'usuarioNombre', header: 'Usuario', render: (r: InformeRow) => r.usuarioNombre ?? r.usuarioEmail },
  email: { key: 'usuarioEmail', header: 'Email' },
  usuarios: { key: 'usuarios', header: 'Usuarios', kind: 'number', width: '95px' },
  proyectos: { key: 'proyectos', header: 'Proyectos', kind: 'number', width: '95px' },
  dias: { key: 'dias', header: 'Días', kind: 'number', width: '80px' },
  imputadas: { key: 'horasImputadas', header: 'Imputadas', kind: 'hours', width: '100px' },
  horas: { key: 'horas', header: 'Horas', kind: 'hours', width: '90px' },
} satisfies Record<string, Column<InformeRow>>

const columnas: Record<Agrupar, Column<InformeRow>[]> = {
  proyecto: [c.codigo, c.proyecto, c.cliente, c.fase, c.tipo, c.usuarios, c.dias, c.imputadas, c.horas],
  usuario: [c.usuario, c.email, c.proyectos, c.dias, c.imputadas, c.horas],
  detalle: [c.codigo, c.proyecto, c.cliente, c.fase, c.usuario, c.email, c.dias, c.imputadas, c.horas],
}

const nombres: Record<Agrupar, string> = { proyecto: 'Horas por proyecto', usuario: 'Horas por persona', detalle: 'Horas proyecto-persona' }

const rowKey = (r: InformeRow) => `${r.proyectoId ?? ''}:${r.usuarioEmail ?? ''}`

/**
 * Informes de horas (rectificadas, con las imputadas al lado). Por proyecto se ve el desglose
 * por usuario al pulsar la fila; por persona, el desglose por proyecto.
 */
export default function InformesPage() {
  const [agrupar, setAgrupar] = useState<Agrupar>('proyecto')
  const [rango, setRango] = useState<DateRange>(() => {
    const y = new Date().getFullYear()
    return { desde: `${y}-01-01`, hasta: `${y}-12-31` }
  })
  const [desglose, setDesglose] = useState<InformeRow | null>(null)

  const rangoTexto = rango.desde || rango.hasta
    ? `${rango.desde ? formatDate(rango.desde) : '…'} – ${rango.hasta ? formatDate(rango.hasta) : '…'}`
    : 'todas las fechas'

  return (
    <>
      <PageHeader title="Informes" subtitle="Horas vigentes (rectificadas) por proyecto y por persona." />
      <PageBody>
        <Tabs<Agrupar>
          tabs={[
            { key: 'proyecto', label: 'Por proyecto', icon: <FolderKanban size={16} /> },
            { key: 'usuario', label: 'Por persona', icon: <Users size={16} /> },
            { key: 'detalle', label: 'Proyecto y persona', icon: <List size={16} /> },
          ]}
          active={agrupar}
          onChange={setAgrupar}
        />
        <div className="filters"><DateRangeFilter value={rango} onChange={setRango} /></div>
        <DataTable<InformeRow>
          key={agrupar}
          endpoint="/api/admin/informes/horas"
          params={{ agrupar, desde: rango.desde, hasta: rango.hasta }}
          columns={columnas[agrupar]}
          rowKey={rowKey}
          defaultSort={{ key: 'horas', dir: 'desc' }}
          exportName={nombres[agrupar]}
          emptyText="No hay horas en este periodo."
          onRowClick={agrupar === 'detalle' ? undefined : setDesglose}
        />
        {agrupar !== 'detalle' && <p className="hint">Pulsa una fila para ver el desglose {agrupar === 'proyecto' ? 'por usuario' : 'por proyecto'}.</p>}
      </PageBody>

      {desglose && (
        <Modal
          size="lg"
          title={agrupar === 'proyecto'
            ? `${desglose.codigo ? `${desglose.codigo} · ` : ''}${desglose.proyecto}`
            : desglose.usuarioNombre ?? desglose.usuarioEmail ?? ''}
          onClose={() => setDesglose(null)}
        >
          <p className="muted modal-sub">{agrupar === 'proyecto' ? 'Horas por usuario' : 'Horas por proyecto'} · {rangoTexto}</p>
          <DataTable<InformeRow>
            endpoint="/api/admin/informes/horas"
            params={{
              agrupar: 'detalle', desde: rango.desde, hasta: rango.hasta,
              proyectoId: agrupar === 'proyecto' ? desglose.proyectoId : null,
              usuario: agrupar === 'usuario' ? desglose.usuarioEmail : null,
            }}
            columns={agrupar === 'proyecto' ? [c.usuario, c.email, c.dias, c.imputadas, c.horas] : [c.codigo, c.proyecto, c.cliente, c.fase, c.dias, c.imputadas, c.horas]}
            rowKey={rowKey}
            defaultSort={{ key: 'horas', dir: 'desc' }}
            exportName={agrupar === 'proyecto' ? `Usuarios ${desglose.proyecto}` : `Proyectos ${desglose.usuarioNombre ?? desglose.usuarioEmail}`}
          />
        </Modal>
      )}
    </>
  )
}
