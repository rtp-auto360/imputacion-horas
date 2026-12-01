import { Construction } from 'lucide-react'
import { PageBody, PageHeader } from '../components/Layout'

/** Página aún no implementada (se completa en las fases 4 y 5 de PLAN.md). */
export default function Placeholder({ title, fase }: { title: string; fase: string }) {
  return (
    <>
      <PageHeader title={title} />
      <PageBody>
        <div className="empty-state">
          <Construction size={28} />
          <p>Esta sección se construye en la {fase} del plan.</p>
        </div>
      </PageBody>
    </>
  )
}
