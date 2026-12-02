import { Check, X } from 'lucide-react'
import { useState } from 'react'
import type { ProyectoForm } from '../api/types'
import { hoursInputText, parseHours } from '../lib/format'
import { TIPO_PRESUPUESTO_DEFECTO, TIPOS_PRESUPUESTO } from '../lib/tiposPresupuesto'
import { Modal } from './Modal'
import { SearchSelect, type Option } from './SearchSelect'
import { useToast } from './Toast'

type Props = {
  title: string
  /** Generales: código obligatorio y fechas de validez. */
  general: boolean
  /** Usuarios elegibles como supervisor (solo generales). */
  supervisores?: Option[] | null
  initial?: Partial<ProyectoForm>
  onSubmit: (form: ProyectoForm) => Promise<void>
  onClose: () => void
}

const CODIGO = /^[A-Za-z0-9]{0,10}$/
const MAX_PRESUPUESTO = 1_000_000

/** Alta y edición de proyectos (personales del usuario y, en admin, generales y personales). */
export function ProyectoFormModal({ title, general, supervisores, initial, onSubmit, onClose }: Props) {
  const toast = useToast()
  const [form, setForm] = useState<ProyectoForm>({
    codigo: initial?.codigo ?? '',
    nombre: initial?.nombre ?? '',
    cliente: initial?.cliente ?? '',
    fase: initial?.fase ?? '',
    descripcion: initial?.descripcion ?? '',
    fechaDesde: initial?.fechaDesde ?? '',
    fechaHasta: initial?.fechaHasta ?? '',
    presupuesto: initial?.presupuesto ?? '0',
    tipoPresupuesto: initial?.tipoPresupuesto ?? TIPO_PRESUPUESTO_DEFECTO,
    supervisorEmail: initial?.supervisorEmail ?? '',
  })
  const [saving, setSaving] = useState(false)
  const set = (k: keyof ProyectoForm) => (e: { target: { value: string } }) => setForm((f) => ({ ...f, [k]: e.target.value }))

  const codigoOk = CODIGO.test(form.codigo) && (!general || form.codigo.trim() !== '')
  const fechasOk = !general || (!!form.fechaDesde && (!form.fechaHasta || form.fechaHasta >= form.fechaDesde))
  const presupuesto = (form.presupuesto ?? '').trim() === '' ? 0 : parseHours(form.presupuesto ?? '')
  const presupuestoOk = !general || (presupuesto !== null && presupuesto >= 0 && presupuesto <= MAX_PRESUPUESTO)
  const valido = form.nombre.trim() !== '' && codigoOk && fechasOk && presupuestoOk

  async function save() {
    if (!valido) return
    setSaving(true)
    try {
      await onSubmit({
        ...form,
        codigo: form.codigo.trim().toUpperCase(),
        fechaDesde: general ? form.fechaDesde : undefined,
        fechaHasta: general ? form.fechaHasta || undefined : undefined,
        presupuesto: general ? String(presupuesto ?? 0) : undefined,
        tipoPresupuesto: general ? form.tipoPresupuesto : undefined,
        supervisorEmail: general ? form.supervisorEmail ?? '' : undefined,
      })
      onClose()
    } catch (e) {
      toast.error(e)
    } finally {
      setSaving(false)
    }
  }

  return (
    <Modal
      title={title}
      onClose={onClose}
      footer={
        <>
          <button className="btn btn-secondary" onClick={onClose}><X size={16} /> Cancelar</button>
          <button className="btn btn-primary" onClick={save} disabled={!valido || saving}><Check size={16} /> Guardar</button>
        </>
      }
    >
      <form className="form form-grid" onSubmit={(e) => { e.preventDefault(); void save() }}>
        <label className="field">
          <span>Código{general ? '' : ' (opcional)'}</span>
          <input className="input input-code" value={form.codigo} maxLength={10} onChange={set('codigo')}
            aria-invalid={!codigoOk} placeholder="P46A" />
          <small className={codigoOk ? 'hint' : 'hint hint-error'}>Letras y números, máximo 10.</small>
        </label>
        <label className="field span-2">
          <span>Nombre</span>
          <input className="input" value={form.nombre} maxLength={200} onChange={set('nombre')} autoFocus required />
        </label>
        <label className="field">
          <span>Cliente</span>
          <input className="input" value={form.cliente} maxLength={200} onChange={set('cliente')} />
        </label>
        <label className="field span-2">
          <span>Fase</span>
          <input className="input" value={form.fase} maxLength={200} onChange={set('fase')} />
        </label>
        {general && (
          <>
            <label className="field">
              <span>Válido desde</span>
              <input className="input" type="date" value={form.fechaDesde} onChange={set('fechaDesde')} required />
            </label>
            <label className="field">
              <span>Válido hasta (opcional)</span>
              <input className="input" type="date" value={form.fechaHasta} min={form.fechaDesde} onChange={set('fechaHasta')} />
            </label>
            <label className="field">
              <span>Tipo de presupuesto</span>
              <select className="input" value={form.tipoPresupuesto} onChange={set('tipoPresupuesto')}>
                {TIPOS_PRESUPUESTO.map((t) => <option key={t.codigo} value={t.codigo}>{t.codigo} · {t.descripcion}</option>)}
              </select>
            </label>
            <label className="field">
              <span>Presupuesto (horas)</span>
              <input className="input" inputMode="decimal" value={form.presupuesto} onChange={set('presupuesto')}
                aria-invalid={!presupuestoOk} placeholder="0"
                onBlur={() => presupuestoOk && setForm((f) => ({ ...f, presupuesto: hoursInputText(presupuesto ?? 0) }))} />
              <small className={presupuestoOk ? 'hint' : 'hint hint-error'}>Horas presupuestadas; 0 si no tiene.</small>
            </label>
            {!fechasOk && form.fechaDesde && <small className="hint hint-error span-3">La fecha final no puede ser anterior a la inicial.</small>}
            {supervisores !== undefined && (
              <div className="field span-3">
                <span>Supervisor</span>
                <SearchSelect options={supervisores} value={form.supervisorEmail || null}
                  onChange={(v) => setForm((f) => ({ ...f, supervisorEmail: v ?? '' }))}
                  placeholder="Buscar usuario" emptyLabel="Sin supervisor" ariaLabel="Supervisor" />
              </div>
            )}
          </>
        )}
        <label className="field span-3">
          <span>Descripción</span>
          <textarea className="input" rows={3} value={form.descripcion} maxLength={2000} onChange={set('descripcion')} />
        </label>
        <button type="submit" hidden />
      </form>
    </Modal>
  )
}
