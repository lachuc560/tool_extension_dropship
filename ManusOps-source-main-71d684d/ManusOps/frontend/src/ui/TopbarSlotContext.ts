import { createContext, type Dispatch, type ReactNode, type SetStateAction } from 'react'

export type TopbarSlot = { title: ReactNode; subtitle?: ReactNode; info?: ReactNode }
// Setter ổn định tránh đăng ký lặp khi thanh trên nhận nội dung của trang.
export const TopbarSlotContext = createContext<Dispatch<SetStateAction<TopbarSlot | null>> | null>(null)
