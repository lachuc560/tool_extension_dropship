import Select, { type SelectProps } from 'antd/es/select'
import {
  Children,
  Fragment,
  isValidElement,
  type ChangeEvent,
  type ChangeEventHandler,
  type CSSProperties,
  type ReactNode,
} from 'react'

export type AppSelectOption = {
  value: string
  label: ReactNode
  disabled?: boolean
}

type NativeOptionProps = {
  value?: string | number
  disabled?: boolean
  children?: ReactNode
}

function optionChildrenToOptions(children: ReactNode): AppSelectOption[] {
  const options: AppSelectOption[] = []

  Children.forEach(children, (child) => {
    if (!isValidElement(child)) return
    if (child.type === Fragment) {
      options.push(...optionChildrenToOptions((child.props as { children?: ReactNode }).children))
      return
    }
    if (child.type !== 'option') {
      options.push(...optionChildrenToOptions((child.props as { children?: ReactNode }).children))
      return
    }

    const props = child.props as NativeOptionProps
    options.push({
      value: String(props.value ?? ''),
      label: props.children,
      disabled: props.disabled,
    })
  })

  return options
}

type AppSelectProps = Omit<
  SelectProps<string>,
  'children' | 'defaultValue' | 'onChange' | 'options' | 'size' | 'value'
> & {
  children?: ReactNode
  options?: AppSelectOption[]
  value?: string | number | null
  defaultValue?: string | number | null
  onChange?: ChangeEventHandler<HTMLSelectElement>
  onValueChange?: (value: string) => void
  compact?: boolean
  fullWidth?: boolean
  name?: string
  /**
   * Chỉ đánh dấu yêu cầu cho trình đọc màn hình (`aria-required`). KHÔNG dùng native constraint validation:
   * trước đây prop này render một `<input required>` ẩn `.sr-only`, khiến trình duyệt chặn submit mà không
   * hiện được bong bóng cảnh báo (phần tử bị clip) — bấm nút thành ra không có phản hồi nào.
   * Form dùng AppSelect phải tự kiểm tra giá trị trong `onSubmit` và báo bằng toast.
   */
  required?: boolean
}

function compatibilityEvent(value: string, name?: string): ChangeEvent<HTMLSelectElement> {
  const target = { value, name: name ?? '' }
  return { target, currentTarget: target } as unknown as ChangeEvent<HTMLSelectElement>
}

export function AppSelect({
  children,
  options: providedOptions,
  value,
  defaultValue,
  onChange,
  onValueChange,
  compact = false,
  fullWidth = false,
  className = '',
  showSearch,
  name,
  required = false,
  style,
  ...props
}: AppSelectProps) {
  const options = providedOptions ?? optionChildrenToOptions(children)
  const searchable = showSearch ?? options.length > 8
  const widthStyle: CSSProperties = fullWidth ? { width: '100%', ...style } : style ?? {}
  const normalizedValue = value === null || value === undefined ? undefined : String(value)

  return (
    <span className={`app-select-shell${fullWidth ? ' app-select-shell--full' : ''}`}>
      <Select<string>
        {...props}
        aria-required={required || undefined}
        className={`app-select${compact ? ' app-select--compact' : ''}${className ? ` ${className}` : ''}`}
        value={normalizedValue}
        defaultValue={defaultValue === null || defaultValue === undefined ? undefined : String(defaultValue)}
        options={options}
        optionFilterProp="label"
        showSearch={searchable}
        size={compact ? 'small' : 'middle'}
        style={widthStyle}
        onChange={(nextValue) => {
          onValueChange?.(nextValue)
          onChange?.(compatibilityEvent(nextValue, name))
        }}
      />
    </span>
  )
}
