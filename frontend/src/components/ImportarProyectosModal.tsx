import { CircleAlert, FileSpreadsheet, FileUp, Search, TriangleAlert, Upload, X } from 'lucide-react'
import { useState } from 'react'
import { api } from '../api/client'
import type { ProyectoImportado, ResultadoImportacion } from '../api/types'
import { formatDate } from '../lib/dates'
import { Modal } from './Modal'
import { useToast } from './Toast'

const etiquetas: Record<ProyectoImportado['accion'], string> = { Crear: 'Nuevo', Actualizar: 'Actualizar', SinCambios: 'Sin cambios' }

/**
 * Importación de proyectos generales y asignaciones desde Excel. Primero analiza (no guarda),
 * muestra el resultado y solo importa si no hay errores.
 */
export function ImportarProyectosModal({ onClose, onImported }: { onClose: () => void; onImported: () => void }) {
  const toast = useToast()
  const [archivo, setArchivo] = useState<File | null>(null)
  const [analisis, setAnalisis] = useState<ResultadoImportacion | null>(null)
  const [busy, setBusy] = useState(false)

  async function enviar(aplicar: boolean) {
    if (!archivo) return
    setBusy(true)
    try {
      const r = await api.upload<ResultadoImportacion>('/api/admin/importacion/proyectos', archivo, 'archivo', { aplicar })
      if (aplicar) {
        toast.success(`Importación completada: ${r.crear} proyecto(s) nuevo(s), ${r.actualizar} actualizado(s), ${r.asignacionesNuevas} asignación(es).`)
        onImported()
        onClose()
      } else {
        setAnalisis(r)
      }
    } catch (e) {
      toast.error(e)
    } finally {
      setBusy(false)
    }
  }

  const hayCambios = !!analisis && (analisis.crear + analisis.actualizar + analisis.asignacionesNuevas) > 0
  const puedeImportar = !!analisis && analisis.errores.length === 0 && hayCambios

  return (
    <Modal
      title="Importar proyectos generales desde Excel"
      size="lg"
      onClose={onClose}
      footer={
        <>
          <button className="btn btn-secondary" onClick={onClose}><X size={16} /> Cancelar</button>
          <button className="btn btn-secondary" onClick={() => enviar(false)} disabled={!archivo || busy}><Search size={16} /> Analizar</button>
          <button className="btn btn-primary" onClick={() => enviar(true)} disabled={!puedeImportar || busy}><Upload size={16} /> Importar</button>
        </>
      }
    >
      <p className="muted modal-sub">
        Columnas: <code>codigo_proyecto</code>, <code>proyecto</code>, <code>fase</code>, <code>fecha_inicio</code>, <code>fecha_fin</code>, <code>cliente</code>, <code>usuario</code>.
        Cada código + fase es un proyecto. Se puede volver a importar: crea lo que falta, actualiza nombre, cliente y fechas, y añade asignaciones (nunca quita nada).
      </p>

      <label className="file-drop">
        <FileUp size={20} />
        <span>{archivo ? archivo.name : 'Elige un archivo .xlsx'}</span>
        <input type="file" accept=".xlsx,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
          onChange={(e) => { setArchivo(e.target.files?.[0] ?? null); setAnalisis(null) }} />
      </label>

      {analisis && (
        <div className="import-result">
          <div className="import-stats">
            <span><strong>{analisis.filas - analisis.filasVacias}</strong> filas leídas</span>
            <span><strong>{analisis.crear}</strong> nuevos</span>
            <span><strong>{analisis.actualizar}</strong> a actualizar</span>
            <span><strong>{analisis.sinCambios}</strong> sin cambios</span>
            <span><strong>{analisis.asignacionesNuevas}</strong> asignaciones nuevas</span>
            {analisis.filasRepetidas > 0 && <span className="muted">{analisis.filasRepetidas} filas repetidas ignoradas</span>}
          </div>

          {analisis.errores.length > 0 && (
            <div className="status status-error">
              <CircleAlert size={18} />
              <div>
                <strong>{analisis.errores.length} error(es): corrige el Excel antes de importar.</strong>
                <ul>{analisis.errores.map((e) => <li key={e}>{e}</li>)}</ul>
              </div>
            </div>
          )}
          {analisis.avisos.length > 0 && (
            <div className="status status-warning">
              <TriangleAlert size={18} />
              <div>
                <strong>{analisis.avisos.length} aviso(s): no impiden importar.</strong>
                <ul>{analisis.avisos.map((a) => <li key={a}>{a}</li>)}</ul>
              </div>
            </div>
          )}
          {!hayCambios && analisis.errores.length === 0 && (
            <div className="status status-ok"><FileSpreadsheet size={18} /><strong>Todo está ya importado: no hay cambios.</strong></div>
          )}

          <div className="table-scroll">
            <table className="simple-table">
              <thead>
                <tr><th>Acción</th><th>Código</th><th>Proyecto</th><th>Fase</th><th>Cliente</th><th>Validez</th><th>Usuarios nuevos</th></tr>
              </thead>
              <tbody>
                {analisis.proyectos.map((p) => (
                  <tr key={`${p.codigo}|${p.fase ?? ''}`}>
                    <td><span className={`badge badge-accion-${p.accion.toLowerCase()}`}>{etiquetas[p.accion]}</span></td>
                    <td>{p.codigo}</td>
                    <td>
                      {p.nombre}
                      {p.cambios.length > 0 && <div className="hint">{p.cambios.join(' · ')}</div>}
                    </td>
                    <td>{p.fase}</td>
                    <td>{p.cliente}</td>
                    <td className="nowrap">{formatDate(p.fechaDesde)} – {p.fechaHasta ? formatDate(p.fechaHasta) : 'sin fin'}</td>
                    <td>
                      {p.usuariosNuevos.length > 0 ? p.usuariosNuevos.join(', ') : <span className="muted">—</span>}
                      {p.usuariosYaAsignados.length > 0 && <div className="hint">ya asignados: {p.usuariosYaAsignados.length}</div>}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}
    </Modal>
  )
}
