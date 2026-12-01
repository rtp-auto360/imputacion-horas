import { Check, Lock, PencilLine, Undo2, User, X } from 'lucide-react'
import { useMemo, useState } from 'react'
import { api } from '../../api/client'
import type { ImputacionAdminRow } from '../../api/types'
import { ConfirmDialog } from '../../components/ConfirmDialog'
import { DataTable, type Column } from '../../components/DataTable'
import { DateRangeFilter, thisMonth, type DateRange } from '../../components/DateRangeFilter'
import { HoursInput } from '../../components/HoursInput'
import { PageBody, PageHeader } from '../../components/Layout'
import { Modal } from '../../components/Modal'
import { SearchSelect } from '../../components/SearchSelect'
import { useToast } from '../../components/Toast'
import { formatDate } from '../../lib/dates'
import { formatHours } from '../../lib/format'
import { nombreUsuario, useUsuarios } from '../../lib/useUsuarios'

const columns: Column<ImputacionAdminRow>[] = [
  { key: 'fecha', header: 'Fecha', kind: 'date', width: '110px' },
  { key: 'usuarioNombre', header: 'Usuario', render: (r) => r.usuarioNombre ?? r.usuarioEmail },
  { key: 'codigo', header: 'Código', width: '100px' },
  { key: 'proyecto', header: 'Proyecto' },
  { key: 'cliente', header: 'Cliente' },
  { key: 'fase', header: 'Fase' },
  { key: 'horasImputadas', header: 'Imputadas', kind: 'hours', width: '100px' },
  {
    key: 'horasRectificadas', header: 'Rectificadas', kind: 'hours', width: '115px',
    render: (r) => (
      <span className={r.rectificada ? 'rectificada' : undefined}>
        {r.rectificada && <Lock size={12} />} {formatHours(r.horasRectificadas)}
      </span>
    ),
  },
  { key: 'rectificadoPor', header: 'Rectificado por' },
  { key: 'rectificadoEn', header: 'Rectificado el', kind: 'datetime', width: '150px' },
]

/** Imputaciones de todos los usuarios: consulta y rectificación (las horas imputadas se conservan). */
export default function ImputacionesAdminPage() {
  const toast = useToast()
  const usuarios = useUsuarios()
  const [rango, setRango] = useState<DateRange>(thisMonth)
  const [usuario, setUsuario] = useState<string | null>(null)
  const [refresh, setRefresh] = useState(0)
  const [editing, setEditing] = useState<ImputacionAdminRow | null>(null)
  const [undoing, setUndoing] = useState<ImputacionAdminRow | null>(null)

  const userOptions = useMemo(() => usuarios?.map((u) => ({ value: u.email, label: nombreUsuario(u), sub: u.email })) ?? null, [usuarios])

  return (
    <>
      <PageHeader title="Imputaciones de usuarios" subtitle="Rectificar cambia las horas que cuentan; las imputadas por el consultor se conservan y su imputación queda bloqueada para él." />
      <PageBody>
        <div className="filters">
          <DateRangeFilter value={rango} onChange={setRango} />
          <User size={16} className="muted" />
          <SearchSelect options={userOptions} value={usuario} onChange={setUsuario} placeholder="Buscar usuario" emptyLabel="Todos los usuarios" ariaLabel="Usuario" />
        </div>
        <DataTable<ImputacionAdminRow>
          endpoint="/api/admin/imputaciones"
          params={{ desde: rango.desde, hasta: rango.hasta, usuario }}
          columns={columns}
          rowKey={(r) => r.id}
          defaultSort={{ key: 'fecha', dir: 'desc' }}
          exportName="Imputaciones"
          emptyText="No hay imputaciones con estos filtros."
          refreshKey={refresh}
          actions={(r) => (
            <>
              <button className="btn-icon" title="Rectificar horas" aria-label="Rectificar horas" onClick={() => setEditing(r)}><PencilLine size={16} /></button>
              <button className="btn-icon" title="Deshacer rectificación" aria-label="Deshacer rectificación" disabled={!r.rectificada} onClick={() => setUndoing(r)}>
                <Undo2 size={16} />
              </button>
            </>
          )}
        />
      </PageBody>

      {editing && (
        <RectificarModal row={editing} onClose={() => setEditing(null)} onSaved={() => setRefresh((n) => n + 1)} />
      )}
      {undoing && (
        <ConfirmDialog
          title="Deshacer rectificación"
          confirmLabel="Deshacer"
          message={<>La imputación de <strong>{undoing.usuarioNombre ?? undoing.usuarioEmail}</strong> del {formatDate(undoing.fecha)} en <strong>{undoing.proyecto}</strong> volverá a <strong>{formatHours(undoing.horasImputadas)} h</strong> (lo que imputó) y el consultor podrá modificarla de nuevo.</>}
          onConfirm={async () => {
            try {
              await api.del(`/api/admin/imputaciones/${undoing.id}/rectificacion`)
              toast.success('Rectificación deshecha.')
              setRefresh((n) => n + 1)
            } catch (e) {
              toast.error(e)
              throw e
            }
          }}
          onClose={() => setUndoing(null)}
        />
      )}
    </>
  )
}

function RectificarModal({ row, onClose, onSaved }: { row: ImputacionAdminRow; onClose: () => void; onSaved: () => void }) {
  const toast = useToast()
  const [horas, setHoras] = useState<number | null>(row.horasRectificadas)
  const [saving, setSaving] = useState(false)

  async function save() {
    setSaving(true)
    try {
      await api.put(`/api/admin/imputaciones/${row.id}/rectificacion`, { horas: horas ?? 0 })
      toast.success('Imputación rectificada.')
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
      title="Rectificar imputación"
      size="sm"
      onClose={onClose}
      footer={
        <>
          <button className="btn btn-secondary" onClick={onClose}><X size={16} /> Cancelar</button>
          <button className="btn btn-primary" onClick={save} disabled={saving}><Check size={16} /> Rectificar</button>
        </>
      }
    >
      <dl className="facts">
        <dt>Usuario</dt><dd>{row.usuarioNombre ?? row.usuarioEmail}</dd>
        <dt>Proyecto</dt><dd>{row.codigo ? `${row.codigo} · ` : ''}{row.proyecto}</dd>
        <dt>Fecha</dt><dd>{formatDate(row.fecha)}</dd>
        <dt>Horas imputadas</dt><dd>{formatHours(row.horasImputadas)} h</dd>
      </dl>
      <div className="field">
        <span>Horas rectificadas</span>
        <div className="field-row">
          <HoursInput value={horas} onChange={setHoras} max={24} ariaLabel="Horas rectificadas" />
          <span className="hint">Entre 0 y 24 h, en fracciones de 0,5. 0 = no cuenta.</span>
        </div>
      </div>
    </Modal>
  )
}
