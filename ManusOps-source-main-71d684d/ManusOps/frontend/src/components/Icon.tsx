import type { ComponentType } from 'react'
import {
  ArrowsClockwise,
  BellSimple,
  CaretDown,
  CaretDoubleLeft,
  CaretDoubleRight,
  CaretLeft,
  CaretRight,
  CaretUp,
  CaretUpDown,
  ChartLineUp,
  ChatsCircle,
  CheckSquare,
  Cube,
  DownloadSimple,
  DotsThreeVertical,
  EnvelopeSimple,
  Eye,
  EyeSlash,
  FileText,
  GearSix,
  Info,
  Lightning,
  List,
  MagnifyingGlass,
  MegaphoneSimple,
  Moon,
  NotePencil,
  Package,
  Palette,
  Plus,
  Pulse,
  Question,
  Scan,
  SignOut,
  Sparkle,
  SquaresFour,
  Storefront,
  Sun,
  UserCircle,
  Users,
  UsersThree,
  Warning,
  X,
  type IconProps, Clock, Truck, Tray } from '@phosphor-icons/react'

export type IconName =
  | 'dashboard' | 'orders' | 'listing' | 'chat' | 'finance' | 'account'
  | 'product' | 'source' | 'store' | 'users' | 'team' | 'settings'
  | 'search' | 'bell' | 'menu' | 'collapse' | 'close' | 'arrow'
  | 'refresh' | 'alert' | 'check' | 'zap' | 'activity' | 'plus' | 'help'
  | 'palette' | 'scan' | 'sparkles' | 'chevronDown' | 'info' | 'sun' | 'moon'
  | 'sort' | 'sortAsc' | 'sortDesc'
  | 'first' | 'previous' | 'next' | 'last'
  | 'more' | 'mail' | 'broadcast' | 'note'
  | 'eye' | 'eyeOff'
  | 'clock' | 'truck' | 'inbox'

const icons: Record<IconName, ComponentType<IconProps>> = {
  dashboard: SquaresFour,
  orders: Package,
  listing: FileText,
  chat: ChatsCircle,
  finance: ChartLineUp,
  account: UserCircle,
  product: Cube,
  source: DownloadSimple,
  store: Storefront,
  users: UsersThree,
  team: Users,
  settings: GearSix,
  search: MagnifyingGlass,
  bell: BellSimple,
  menu: List,
  collapse: SignOut,
  close: X,
  arrow: CaretRight,
  refresh: ArrowsClockwise,
  alert: Warning,
  check: CheckSquare,
  zap: Lightning,
  activity: Pulse,
  plus: Plus,
  help: Question,
  palette: Palette,
  scan: Scan,
  sparkles: Sparkle,
  chevronDown: CaretDown,
  info: Info,
  sun: Sun,
  moon: Moon,
  sort: CaretUpDown,
  sortAsc: CaretUp,
  sortDesc: CaretDown,
  first: CaretDoubleLeft,
  previous: CaretLeft,
  next: CaretRight,
  last: CaretDoubleRight,
  more: DotsThreeVertical,
  mail: EnvelopeSimple,
  broadcast: MegaphoneSimple,
  note: NotePencil,
  clock: Clock,
  truck: Truck,
  inbox: Tray,
  eye: Eye,
  eyeOff: EyeSlash,
}

export function Icon({ name, size = 18, className }: { name: IconName; size?: number; className?: string }) {
  const Glyph = icons[name]
  return <Glyph aria-hidden="true" className={className} size={size} weight="light" />
}
