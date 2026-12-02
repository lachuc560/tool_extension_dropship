import { useState } from 'react'
import { Drawer } from './Drawer'
import { Icon } from './Icon'
import './InfoPanel.css'

/**
 * InfoPanel (UI-14, benchmark DoctorX "infobar"): hướng dẫn ngắn theo ngữ cảnh từng trang,
 * thay cho docs rời. Nút ⓘ đặt cạnh title (thay tooltip h-info cũ), panel 380px trượt từ
 * phải qua primitive Drawer (focus trap, Escape, trả focus), mặc định đóng.
 */

export type InfoSection = { h: string; p: string }

export function InfoPanel({ title, sections }: { title: string; sections: InfoSection[] }) {
  const [open, setOpen] = useState(false)

  return (
    <>
      <button
        type="button"
        className="tsw h-info"
        aria-label={`Mở hướng dẫn: ${title}`}
        aria-expanded={open}
        title="Hướng dẫn trang"
        onClick={() => setOpen((current) => !current)}
      >
        <Icon name="info" size={15} />
      </button>
      <Drawer open={open} onClose={() => setOpen(false)} className="info-drawer" kicker="Hướng dẫn trang" title={title} closeLabel="Đóng hướng dẫn">
        <div className="id-body">
          {sections.map((section) => (
            <section key={section.h}>
              <h3>{section.h}</h3>
              <p>{section.p}</p>
            </section>
          ))}
        </div>
      </Drawer>
    </>
  )
}
