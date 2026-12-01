import { Minus, Plus } from 'lucide-react'
import { useEffect, useState } from 'react'
import { formatHours, isHalfStep, parseHours } from '../lib/format'

type Props = {
  value: number | null
  onChange: (value: number | null) => void
  max?: number
  disabled?: boolean
  compact?: boolean
  ariaLabel?: string
}

/** Horas en fracciones de 0,5 con botones −/+. Admite "7,5" y "7.5"; vacío = sin horas. */
export function HoursInput({ value, onChange, max = 24, disabled, compact, ariaLabel }: Props) {
  const [text, setText] = useState(value ? formatHours(value) : '')

  useEffect(() => {
    setText(value ? formatHours(value) : '')
  }, [value])

  const parsed = parseHours(text)
  const invalid = text.trim() !== '' && (parsed === null || parsed < 0 || parsed > max || !isHalfStep(parsed))

  function commit(next: number | null) {
    const clamped = next === null ? null : Math.min(Math.max(next, 0), max)
    onChange(clamped === 0 ? null : clamped)
  }

  return (
    <div className={`hours-input${compact ? ' compact' : ''}${invalid ? ' invalid' : ''}`}>
      {!compact && (
        <button type="button" className="btn-icon" disabled={disabled || !value} onClick={() => commit((value ?? 0) - 0.5)} aria-label="Restar media hora">
          <Minus size={14} />
        </button>
      )}
      <input
        className="input"
        inputMode="decimal"
        value={text}
        disabled={disabled}
        aria-label={ariaLabel}
        aria-invalid={invalid}
        placeholder="0"
        onChange={(e) => setText(e.target.value)}
        onBlur={() => {
          if (text.trim() === '') return commit(null)
          if (!invalid && parsed !== null) commit(parsed)
        }}
        onKeyDown={(e) => {
          if (e.key === 'ArrowUp') { e.preventDefault(); commit((value ?? 0) + 0.5) }
          if (e.key === 'ArrowDown') { e.preventDefault(); commit((value ?? 0) - 0.5) }
        }}
      />
      {!compact && (
        <button type="button" className="btn-icon" disabled={disabled || (value ?? 0) >= max} onClick={() => commit((value ?? 0) + 0.5)} aria-label="Sumar media hora">
          <Plus size={14} />
        </button>
      )}
    </div>
  )
}
