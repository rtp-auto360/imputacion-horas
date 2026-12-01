import { Check, X } from 'lucide-react'
import { useState, type ReactNode } from 'react'
import { Modal } from './Modal'

type Props = {
  title: string
  message: ReactNode
  confirmLabel?: string
  danger?: boolean
  /** Si lanza, se considera que ya mostró el error y el diálogo no se cierra. */
  onConfirm: () => Promise<void> | void
  onClose: () => void
}

export function ConfirmDialog({ title, message, confirmLabel = 'Confirmar', danger, onConfirm, onClose }: Props) {
  const [busy, setBusy] = useState(false)

  async function confirm() {
    setBusy(true)
    try {
      await onConfirm()
      onClose()
    } catch {
      // onConfirm ya informó del error (toast); el diálogo sigue abierto para reintentar o cancelar.
    } finally {
      setBusy(false)
    }
  }

  return (
    <Modal
      title={title}
      onClose={onClose}
      size="sm"
      footer={
        <>
          <button className="btn btn-secondary" onClick={onClose} disabled={busy}><X size={16} /> Cancelar</button>
          <button className={`btn ${danger ? 'btn-danger' : 'btn-primary'}`} onClick={confirm} disabled={busy}>
            <Check size={16} /> {confirmLabel}
          </button>
        </>
      }
    >
      <div className="confirm-message">{message}</div>
    </Modal>
  )
}
