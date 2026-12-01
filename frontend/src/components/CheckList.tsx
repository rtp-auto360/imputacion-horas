import { CheckSquare, Search, Square } from 'lucide-react'
import { useMemo, useState } from 'react'
import type { Option } from './SearchSelect'

type Props = {
  options: Option[]
  selected: Set<string>
  onChange: (selected: Set<string>) => void
  searchPlaceholder: string
}

const normalize = (s: string) => s.toLowerCase().normalize('NFD').replace(/[̀-ͯ]/g, '')

/** Lista de casillas con buscador y "marcar/desmarcar los visibles" (asignaciones masivas). */
export function CheckList({ options, selected, onChange, searchPlaceholder }: Props) {
  const [query, setQuery] = useState('')
  const visibles = useMemo(() => {
    const q = normalize(query)
    return options.filter((o) => normalize(`${o.label} ${o.sub ?? ''}`).includes(q))
  }, [options, query])

  const setAll = (on: boolean) => {
    const next = new Set(selected)
    for (const o of visibles) {
      if (on) next.add(o.value)
      else next.delete(o.value)
    }
    onChange(next)
  }
  const toggle = (v: string) => {
    const next = new Set(selected)
    if (next.has(v)) next.delete(v)
    else next.add(v)
    onChange(next)
  }

  return (
    <div className="check-list">
      <div className="check-list-toolbar">
        <div className="input-icon">
          <Search size={16} />
          <input className="input" placeholder={searchPlaceholder} value={query} onChange={(e) => setQuery(e.target.value)} />
        </div>
        <button type="button" className="btn btn-ghost btn-sm" onClick={() => setAll(true)}><CheckSquare size={16} /> Marcar {query ? 'visibles' : 'todos'}</button>
        <button type="button" className="btn btn-ghost btn-sm" onClick={() => setAll(false)}><Square size={16} /> Desmarcar {query ? 'visibles' : 'todos'}</button>
        <span className="table-count">{selected.size} de {options.length} seleccionados</span>
      </div>
      <ul className="check-list-items">
        {visibles.length === 0 && <li className="muted">Sin resultados</li>}
        {visibles.map((o) => (
          <li key={o.value}>
            <label className={selected.has(o.value) ? 'checked' : ''}>
              <input type="checkbox" checked={selected.has(o.value)} onChange={() => toggle(o.value)} />
              <span className="pick-main">{o.label}</span>
              {o.sub && <span className="pick-sub">{o.sub}</span>}
            </label>
          </li>
        ))}
      </ul>
    </div>
  )
}
