import { CheckIcon } from "lucide-react"
import { forwardRef, type ButtonHTMLAttributes } from "react"

import { cn } from "@/lib/utils"

interface CheckboxProps
  extends Omit<ButtonHTMLAttributes<HTMLButtonElement>, "onChange"> {
  checked?: boolean
  onCheckedChange?: (checked: boolean) => void
}

const Checkbox = forwardRef<HTMLButtonElement, CheckboxProps>(
  ({ checked = false, className, disabled, onCheckedChange, ...props }, ref) => (
    <button
      ref={ref}
      aria-checked={checked}
      className={cn(
        "inline-flex size-4 items-center justify-center rounded-[4px] border border-input bg-background text-primary shadow-xs outline-none transition-colors focus-visible:ring-3 focus-visible:ring-ring/25 disabled:pointer-events-none disabled:opacity-50",
        checked && "border-primary bg-primary text-primary-foreground",
        className,
      )}
      disabled={disabled}
      role="checkbox"
      type="button"
      onClick={() => onCheckedChange?.(!checked)}
      {...props}
    >
      {checked ? <CheckIcon className="size-3" /> : null}
    </button>
  ),
)

Checkbox.displayName = "Checkbox"

export { Checkbox }
