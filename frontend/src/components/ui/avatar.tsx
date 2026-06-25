import { forwardRef, type HTMLAttributes } from "react"

import { cn } from "@/lib/utils"

const Avatar = forwardRef<HTMLDivElement, HTMLAttributes<HTMLDivElement>>(
  ({ className, ...props }, ref) => (
    <div
      ref={ref}
      className={cn(
        "flex size-8 shrink-0 items-center justify-center rounded-full bg-muted text-sm font-semibold text-foreground",
        className,
      )}
      {...props}
    />
  ),
)

const AvatarFallback = forwardRef<HTMLSpanElement, HTMLAttributes<HTMLSpanElement>>(
  ({ className, ...props }, ref) => (
    <span ref={ref} className={cn("leading-none", className)} {...props} />
  ),
)

Avatar.displayName = "Avatar"
AvatarFallback.displayName = "AvatarFallback"

export { Avatar, AvatarFallback }
