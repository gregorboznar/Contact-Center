import { XIcon } from "lucide-react"
import {
  createContext,
  useContext,
  useEffect,
  type MouseEvent,
  type HTMLAttributes,
  type PropsWithChildren,
} from "react"
import { createPortal } from "react-dom"

import { cn } from "@/lib/utils"

interface DialogContextValue {
  dismissible?: boolean
  open: boolean
  onOpenChange?: (open: boolean) => void
}

const DialogContext = createContext<DialogContextValue | null>(null)

function useDialog() {
  const context = useContext(DialogContext)

  if (!context) {
    throw new Error("Dialog components must be used inside Dialog.")
  }

  return context
}

function Dialog({
  children,
  dismissible = true,
  onOpenChange,
  open,
}: PropsWithChildren<DialogContextValue>) {
  return (
    <DialogContext.Provider value={{ dismissible, open, onOpenChange }}>
      {children}
    </DialogContext.Provider>
  )
}

function DialogOverlay({ className, ...props }: HTMLAttributes<HTMLDivElement>) {
  return (
    <div
      className={cn("fixed inset-0 z-50 bg-black/30 backdrop-blur-sm", className)}
      {...props}
    />
  )
}

function DialogContent({ children, className, ...props }: HTMLAttributes<HTMLDivElement>) {
  const { dismissible, onOpenChange, open } = useDialog()

  const handleBackdropClick = (event: MouseEvent<HTMLDivElement>) => {
    if (dismissible && event.target === event.currentTarget) {
      onOpenChange?.(false)
    }
  }

  useEffect(() => {
    if (!open) {
      return
    }

    const handleKeyDown = (event: KeyboardEvent) => {
      if (dismissible && event.key === "Escape") {
        onOpenChange?.(false)
      }
    }

    document.addEventListener("keydown", handleKeyDown)
    return () => document.removeEventListener("keydown", handleKeyDown)
  }, [dismissible, onOpenChange, open])

  if (!open) {
    return null
  }

  return createPortal(
    <>
      <DialogOverlay />
      <div
        className="fixed inset-0 z-50 flex items-center justify-center p-4"
        onClick={handleBackdropClick}
      >
        <div
          className={cn(
            "relative w-full max-w-2xl rounded-2xl border bg-background p-6 shadow-lg sm:p-7",
            className,
          )}
          {...props}
        >
          {children}
          {dismissible ? (
            <button
              aria-label="Close dialog"
              className="absolute right-4 top-4 inline-flex size-9 items-center justify-center rounded-md border border-transparent text-muted-foreground transition-colors hover:bg-muted hover:text-foreground"
              type="button"
              onClick={() => onOpenChange?.(false)}
            >
              <XIcon className="size-4" />
            </button>
          ) : null}
        </div>
      </div>
    </>,
    document.body,
  )
}

function DialogHeader({ className, ...props }: HTMLAttributes<HTMLDivElement>) {
  return <div className={cn("flex flex-col gap-1.5", className)} {...props} />
}

function DialogFooter({ className, ...props }: HTMLAttributes<HTMLDivElement>) {
  return (
    <div className={cn("flex flex-col-reverse gap-3 sm:flex-row sm:justify-end", className)} {...props} />
  )
}

function DialogTitle({ className, ...props }: HTMLAttributes<HTMLHeadingElement>) {
  return <h2 className={cn("text-xl font-semibold text-foreground", className)} {...props} />
}

function DialogDescription({ className, ...props }: HTMLAttributes<HTMLParagraphElement>) {
  return <p className={cn("text-sm text-muted-foreground", className)} {...props} />
}

export {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
}
