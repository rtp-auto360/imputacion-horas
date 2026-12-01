type P = { codigo: string | null; nombre: string; cliente?: string | null; fase?: string | null }

/** "GEN01 · General Uno" */
export function proyectoTitulo(p: P): string {
  return p.codigo ? `${p.codigo} · ${p.nombre}` : p.nombre
}

/** "Masorange · OyM" (vacío si no hay cliente ni fase) */
export function proyectoSubtitulo(p: P): string {
  return [p.cliente, p.fase].filter(Boolean).join(' · ')
}
