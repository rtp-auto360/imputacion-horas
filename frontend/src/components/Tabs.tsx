import type { ReactNode } from 'react'

export type Tab<K extends string> = { key: K; label: string; icon?: ReactNode }

/** Pestañas simples (subrayado bajo la activa). */
export function Tabs<K extends string>({ tabs, active, onChange }: { tabs: Tab<K>[]; active: K; onChange: (k: K) => void }) {
  return (
    <div className="tabs" role="tablist">
      {tabs.map((t) => (
        <button key={t.key} role="tab" aria-selected={t.key === active} className={t.key === active ? 'active' : ''} onClick={() => onChange(t.key)}>
          {t.icon}{t.label}
        </button>
      ))}
    </div>
  )
}
