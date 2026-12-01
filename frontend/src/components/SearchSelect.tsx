import { ChevronDown, Search, X } from 'lucide-react'
import { useEffect, useMemo, useRef, useState } from 'react'

export type Option = { value: string; label: string; sub?: string }

type Props = {
  options: Option[] | null
  value: string | null
  onChange: (value: string | null) => void
  placeholder: string
  /** Texto del valor "vacío" (p.ej. "Todos los usuarios"); si no se indica, no se puede vaciar. */
  emptyLabel?: string
  ariaLabel?: string
}

const normalize = (s: string) => s.toLowerCase().normalize('NFD').replace(/[̀-ͯ]/g, '')

/** Desplegable con buscador: elegir de la lista o escribir para filtrar. */
export function SearchSelect({ options, value, onChange, placeholder, emptyLabel, ariaLabel }: Props) {
  const [open, setOpen] = useState(false)
  const [query, setQuery] = useState('')
  const box = useRef<HTMLDivElement>(null)
  const selected = options?.find((o) => o.value === value) ?? null

  useEffect(() => {
    if (!open) return
    const onDoc = (e: MouseEvent) => { if (!box.current?.contains(e.target as Node)) setOpen(false) }
    document.addEventListener('mousedown', onDoc)
    return () => document.removeEventListener('mousedown', onDoc)
  }, [open])

  const filtered = useMemo(() => {
    const q = normalize(query)
    return (options ?? []).filter((o) => normalize(`${o.label} ${o.sub ?? ''}`).includes(q)).slice(0, 200)
  }, [options, query])

  function choose(v: string | null) {
    onChange(v)
    setOpen(false)
    setQuery('')
  }

  return (
    <div className="search-select" ref={box}>
      <button type="button" className="input search-select-trigger" onClick={() => setOpen((o) => !o)} aria-label={ariaLabel} aria-expanded={open}>
        <span className={selected ? '' : 'muted'}>{selected ? selected.label : (emptyLabel ?? placeholder)}</span>
        {selected && emptyLabel
          ? <X size={16} onClick={(e) => { e.stopPropagation(); choose(null) }} aria-label="Quitar selección" />
          : <ChevronDown size={16} />}
      </button>
      {open && (
        <div className="search-select-panel">
          <div className="input-icon">
            <Search size={16} />
            <input className="input" autoFocus placeholder={placeholder} value={query} onChange={(e) => setQuery(e.target.value)}
              onKeyDown={(e) => {
                if (e.key === 'Enter' && filtered[0]) { e.preventDefault(); choose(filtered[0].value) }
                if (e.key === 'Escape') setOpen(false)
              }} />
          </div>
          <ul className="pick-list">
            {emptyLabel && !query && (
              <li><button type="button" onClick={() => choose(null)}><span /><span className="pick-main muted">{emptyLabel}</span></button></li>
            )}
            {options === null && <li className="muted">Cargando…</li>}
            {options !== null && filtered.length === 0 && <li className="muted">Sin resultados</li>}
            {filtered.map((o) => (
              <li key={o.value}>
                <button type="button" className={o.value === value ? 'selected' : ''} onClick={() => choose(o.value)}>
                  <span />
                  <span className="pick-main">{o.label}</span>
                  {o.sub && <span className="pick-sub">{o.sub}</span>}
                </button>
              </li>
            ))}
          </ul>
        </div>
      )}
    </div>
  )
}
