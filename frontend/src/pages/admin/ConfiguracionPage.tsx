import { CircleAlert, CircleCheck, Database, PlugZap, Save, Undo2 } from 'lucide-react'
import { useEffect, useState } from 'react'
import { api } from '../../api/client'
import type { Configuracion, IntranetDbCheck } from '../../api/types'
import { HoursInput } from '../../components/HoursInput'
import { PageBody, PageHeader } from '../../components/Layout'
import { useToast } from '../../components/Toast'
import { invalidateReglas } from '../../lib/reglas'

type Form = { intranetDbPath: string; maxHorasDia: number | null; permitirFinDeSemana: boolean }

const toForm = (c: Configuracion): Form => ({
  intranetDbPath: c.intranetDbPath ?? '', maxHorasDia: c.maxHorasDia, permitirFinDeSemana: c.permitirFinDeSemana,
})

export default function ConfiguracionPage() {
  const toast = useToast()
  const [config, setConfig] = useState<Configuracion | null>(null)
  const [form, setForm] = useState<Form | null>(null)
  const [prueba, setPrueba] = useState<IntranetDbCheck | null>(null)
  const [busy, setBusy] = useState(false)

  useEffect(() => {
    api.get<Configuracion>('/api/configuracion')
      .then((c) => { setConfig(c); setForm(toForm(c)) })
      .catch((e) => toast.error(e))
  }, [toast])

  if (!config || !form) return <PageHeader title="Configuración" />

  const dirty = JSON.stringify(form) !== JSON.stringify(toForm(config))
  const valido = form.maxHorasDia !== null && form.maxHorasDia > 0

  async function probar() {
    setBusy(true)
    try {
      setPrueba(await api.post<IntranetDbCheck>('/api/configuracion/probar-intranet', { path: form!.intranetDbPath || config!.intranetDbPathRespaldo }))
    } catch (e) {
      toast.error(e)
    } finally {
      setBusy(false)
    }
  }

  async function save() {
    setBusy(true)
    try {
      const c = await api.put<Configuracion>('/api/configuracion', {
        intranetDbPath: form!.intranetDbPath.trim() || null,
        maxHorasDia: form!.maxHorasDia,
        permitirFinDeSemana: form!.permitirFinDeSemana,
      })
      setConfig(c)
      setForm(toForm(c))
      setPrueba(null)
      invalidateReglas()
      toast.success('Configuración guardada.')
    } catch (e) {
      toast.error(e)
    } finally {
      setBusy(false)
    }
  }

  const estado = prueba ?? config.estadoIntranet

  return (
    <>
      <PageHeader title="Configuración">
        <button className="btn btn-secondary" disabled={!dirty || busy} onClick={() => { setForm(toForm(config)); setPrueba(null) }}><Undo2 size={16} /> Descartar</button>
        <button className="btn btn-primary" disabled={!dirty || !valido || busy} onClick={save}><Save size={18} /> Guardar</button>
      </PageHeader>
      <PageBody>
        <div className="settings">
          <section className="card">
            <h2><Database size={18} /> Base de datos de usuarios (Intranet)</h2>
            <p className="muted">De aquí se leen los usuarios y sus roles <code>imputacion-horas-*</code>. La ruta es la del servidor donde se ejecuta la aplicación.</p>
            <label className="field">
              <span>Ruta de intranet.db</span>
              <div className="field-row">
                <input className="input input-path" value={form.intranetDbPath} placeholder={config.intranetDbPathRespaldo || 'C:\\…\\intranet.db'}
                  onChange={(e) => { setForm({ ...form, intranetDbPath: e.target.value }); setPrueba(null) }} />
                <button className="btn btn-secondary" onClick={probar} disabled={busy}><PlugZap size={16} /> Probar conexión</button>
              </div>
              <small className="hint">Vacío = usar la ruta de respaldo de appsettings.json{config.intranetDbPathRespaldo ? `: ${config.intranetDbPathRespaldo}` : ' (no configurada)'}.</small>
            </label>
            <div className={`status ${estado.ok ? 'status-ok' : 'status-error'}`}>
              {estado.ok ? <CircleCheck size={18} /> : <CircleAlert size={18} />}
              <div>
                <strong>{prueba ? 'Resultado de la prueba' : 'Estado actual'}: {estado.mensaje}</strong>
                {estado.ok && <div className="muted">{estado.usuarios} usuarios en la Intranet, {estado.usuariosConRol} con acceso a esta aplicación · {estado.path}</div>}
                {!estado.ok && estado.path && <div className="muted">{estado.path}</div>}
              </div>
            </div>
          </section>

          <section className="card">
            <h2>Reglas de imputación</h2>
            <div className="field">
              <span>Máximo de horas por día (todos los proyectos)</span>
              <div className="field-row">
                <HoursInput value={form.maxHorasDia} max={24} onChange={(v) => setForm({ ...form, maxHorasDia: v })} ariaLabel="Máximo de horas por día" />
                <span className="hint">Por defecto 8 h.</span>
              </div>
            </div>
            <label className="checkbox">
              <input type="checkbox" checked={form.permitirFinDeSemana} onChange={(e) => setForm({ ...form, permitirFinDeSemana: e.target.checked })} />
              Permitir imputar horas en sábado y domingo
            </label>
          </section>
        </div>
      </PageBody>
    </>
  )
}
