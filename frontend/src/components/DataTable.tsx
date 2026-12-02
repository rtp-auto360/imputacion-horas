import { ArrowDown, ArrowUp, ArrowUpDown, FileSpreadsheet, LoaderCircle } from 'lucide-react'
import { useCallback, useEffect, useLayoutEffect, useRef, useState, type ReactNode } from 'react'
import { api } from '../api/client'
import type { TablePage } from '../api/types'
import { formatDate, formatDateTime } from '../lib/dates'
import { formatHours } from '../lib/format'
import { useToast } from './Toast'

export type ColumnKind = 'text' | 'date' | 'datetime' | 'hours' | 'number'

export type Column<T> = {
  /** Clave de la columna en la API (sort y f.<key>). */
  key: string
  header: string
  kind?: ColumnKind
  /** Valor a mostrar; por defecto row[key] formateado según kind. */
  render?: (row: T) => ReactNode
  align?: 'left' | 'right' | 'center'
  width?: string
  sortable?: boolean
  filterable?: boolean
}

type Props<T> = {
  /** Endpoint de tabla (TableEngine en el backend). */
  endpoint: string
  columns: Column<T>[]
  rowKey: (row: T) => string | number
  /** Parámetros extra para la API (p.ej. usuario). Al cambiar, se recarga. */
  params?: Record<string, string | number | null | undefined>
  defaultSort?: { key: string; dir: 'asc' | 'desc' }
  exportName: string
  /** Acciones por fila (botones de icono) en la última columna. */
  actions?: (row: T) => ReactNode
  onRowClick?: (row: T) => void
  /** Texto que se muestra al pasar el ratón por la fila (atributo title). */
  rowTitle?: (row: T) => string | undefined
  /** Cambiar este valor fuerza la recarga (tras crear, editar o borrar). */
  refreshKey?: unknown
  emptyText?: string
}

const PAGE = 100
const MIN_HEIGHT = 280
const BOTTOM_GAP = 48 // margen inferior de .page-body (40px) + holgura

/**
 * Tabla estándar de la aplicación: orden por cabecera, fila de filtros por columna,
 * scroll infinito de 100 en 100, contador de registros y export a Excel.
 * Orden, filtros y paginación se resuelven en el servidor.
 */
export function DataTable<T>({
  endpoint, columns, rowKey, params, defaultSort, exportName, actions, onRowClick, rowTitle, refreshKey, emptyText = 'No hay registros.',
}: Props<T>) {
  const toast = useToast()
  const [sort, setSort] = useState(defaultSort ?? null)
  const [filters, setFilters] = useState<Record<string, string>>({})
  const [debounced, setDebounced] = useState<Record<string, string>>({})
  const [items, setItems] = useState<T[]>([])
  const [total, setTotal] = useState(0)
  const [filtered, setFiltered] = useState(0)
  const [loading, setLoading] = useState(false)
  const [exporting, setExporting] = useState(false)
  const requestId = useRef(0)
  const sentinel = useRef<HTMLDivElement>(null)
  const scroller = useRef<HTMLDivElement>(null)
  const [maxHeight, setMaxHeight] = useState<number>()

  // La tabla ocupa el alto disponible hasta el final de la ventana y tiene su propio scroll vertical.
  useLayoutEffect(() => {
    const el = scroller.current
    if (!el) return
    const fit = () => {
      const top = el.getBoundingClientRect().top + window.scrollY
      setMaxHeight(Math.max(MIN_HEIGHT, window.innerHeight - top - BOTTOM_GAP))
    }
    fit()
    window.addEventListener('resize', fit)
    const observer = new ResizeObserver(fit) // cambia si crece lo que hay encima (filtros, avisos…)
    observer.observe(document.body)
    return () => { window.removeEventListener('resize', fit); observer.disconnect() }
  }, [])

  useEffect(() => {
    const t = setTimeout(() => setDebounced(filters), 300)
    return () => clearTimeout(t)
  }, [filters])

  const paramsKey = JSON.stringify(params ?? {})
  const query = useCallback((offset: number, extra?: Record<string, string>) => {
    const q: Record<string, string | number | null | undefined> = { ...(params ?? {}), offset, limit: PAGE, ...extra }
    if (sort) { q.sort = sort.key; q.dir = sort.dir }
    for (const [k, v] of Object.entries(debounced)) if (v.trim()) q[`f.${k}`] = v.trim()
    return q
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [debounced, paramsKey, sort])

  const load = useCallback(async (offset: number) => {
    const id = ++requestId.current
    setLoading(true)
    try {
      const page = await api.get<TablePage<T>>(endpoint, query(offset))
      if (id !== requestId.current) return
      setItems((prev) => (offset === 0 ? page.items : [...prev, ...page.items]))
      setTotal(page.total)
      setFiltered(page.filtered)
    } catch (e) {
      if (id === requestId.current) toast.error(e)
    } finally {
      if (id === requestId.current) setLoading(false)
    }
  }, [endpoint, query, toast])

  // Recarga completa al cambiar orden, filtros, parámetros o refreshKey.
  useEffect(() => { void load(0) }, [load, refreshKey])

  // Scroll infinito: cuando el centinela entra en pantalla se pide el siguiente bloque.
  const hasMore = items.length < filtered
  useEffect(() => {
    const el = sentinel.current
    if (!el || !hasMore) return
    const observer = new IntersectionObserver((entries) => {
      if (entries[0].isIntersecting && !loading) void load(items.length)
    }, { root: scroller.current, rootMargin: '200px' })
    observer.observe(el)
    return () => observer.disconnect()
  }, [hasMore, items.length, load, loading])

  function toggleSort(key: string) {
    setSort((s) => (s?.key !== key ? { key, dir: 'asc' } : s.dir === 'asc' ? { key, dir: 'desc' } : null))
  }

  async function exportXlsx() {
    setExporting(true)
    try {
      await api.download(endpoint, query(0, { format: 'xlsx' }), `${exportName}.xlsx`)
    } catch (e) {
      toast.error(e)
    } finally {
      setExporting(false)
    }
  }

  const isFiltered = Object.values(debounced).some((v) => v.trim())

  return (
    <div className="data-table">
      <div className="table-meta">
        <span className="table-count">
          {isFiltered
            ? `${filtered.toLocaleString('es-ES')} de ${total.toLocaleString('es-ES')} ${total === 1 ? 'registro' : 'registros'}`
            : `${total.toLocaleString('es-ES')} ${total === 1 ? 'registro' : 'registros'}`}
        </span>
        <button className="btn-icon" onClick={exportXlsx} disabled={exporting || filtered === 0}
          title={isFiltered ? 'Exportar a Excel (filtrado)' : 'Exportar a Excel'} aria-label="Exportar a Excel">
          {exporting ? <LoaderCircle size={18} className="spin" /> : <FileSpreadsheet size={18} />}
        </button>
      </div>

      <div className="table-scroll" ref={scroller} style={{ maxHeight }}>
        <table>
          <thead>
            <tr>
              {columns.map((c) => {
                const sortable = c.sortable !== false
                const active = sort?.key === c.key
                return (
                  <th key={c.key} style={{ width: c.width, textAlign: c.align ?? defaultAlign(c.kind) }}>
                    {sortable ? (
                      <button className={`th-sort${active ? ' active' : ''}`} onClick={() => toggleSort(c.key)}>
                        {c.header}
                        {active ? (sort!.dir === 'asc' ? <ArrowUp size={14} /> : <ArrowDown size={14} />) : <ArrowUpDown size={14} className="th-sort-idle" />}
                      </button>
                    ) : c.header}
                  </th>
                )
              })}
              {actions && <th className="th-actions" />}
            </tr>
            <tr className="filter-row">
              {columns.map((c) => (
                <th key={c.key}>
                  {c.filterable !== false && (
                    <input
                      className="input input-filter"
                      value={filters[c.key] ?? ''}
                      onChange={(e) => setFilters((f) => ({ ...f, [c.key]: e.target.value }))}
                      placeholder="Buscar…"
                      aria-label={`Filtrar ${c.header}`}
                    />
                  )}
                </th>
              ))}
              {actions && <th />}
            </tr>
          </thead>
          <tbody>
            {items.map((row) => (
              <tr key={rowKey(row)} className={onRowClick ? 'clickable' : undefined} title={rowTitle?.(row)}
                onClick={onRowClick ? () => onRowClick(row) : undefined}>
                {columns.map((c) => (
                  <td key={c.key} style={{ textAlign: c.align ?? defaultAlign(c.kind) }}>
                    {c.render ? c.render(row) : formatCell((row as Record<string, unknown>)[c.key], c.kind)}
                  </td>
                ))}
                {actions && (
                  <td className="td-actions" onClick={(e) => e.stopPropagation()}>
                    <div className="td-actions-inner">{actions(row)}</div>
                  </td>
                )}
              </tr>
            ))}
            {!loading && items.length === 0 && (
              <tr><td className="table-empty" colSpan={columns.length + (actions ? 1 : 0)}>{emptyText}</td></tr>
            )}
          </tbody>
        </table>
        {/* Dentro de la caja con scroll: al llegar al final de la tabla se carga el siguiente bloque. */}
        <div ref={sentinel} className="table-sentinel">
          {loading && <LoaderCircle size={18} className="spin" />}
        </div>
      </div>
    </div>
  )
}

function defaultAlign(kind?: ColumnKind) {
  return kind === 'hours' || kind === 'number' ? 'right' : 'left'
}

function formatCell(value: unknown, kind?: ColumnKind): ReactNode {
  if (value === null || value === undefined) return ''
  switch (kind) {
    case 'date': return formatDate(String(value))
    case 'datetime': return formatDateTime(String(value))
    case 'hours': return formatHours(Number(value))
    case 'number': return Number(value).toLocaleString('es-ES')
    default: return typeof value === 'boolean' ? (value ? 'Sí' : 'No') : String(value)
  }
}
