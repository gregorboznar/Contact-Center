import {
  createContext,
  forwardRef,
  useContext,
  useState,
  type ButtonHTMLAttributes,
  type HTMLAttributes,
  type PropsWithChildren,
} from "react"

import { cn } from "@/lib/utils"

interface TabsContextValue {
  onValueChange: (value: string) => void
  value: string
}

const TabsContext = createContext<TabsContextValue | null>(null)

function useTabsContext() {
  const context = useContext(TabsContext)

  if (!context) {
    throw new Error("Tabs components must be used inside Tabs.")
  }

  return context
}

interface TabsProps extends PropsWithChildren<HTMLAttributes<HTMLDivElement>> {
  defaultValue: string
}

function Tabs({ children, className, defaultValue, ...props }: TabsProps) {
  const [value, setValue] = useState(defaultValue)

  return (
    <TabsContext.Provider value={{ onValueChange: setValue, value }}>
      <div className={className} {...props}>
        {children}
      </div>
    </TabsContext.Provider>
  )
}

const TabsList = forwardRef<HTMLDivElement, HTMLAttributes<HTMLDivElement>>(
  ({ className, ...props }, ref) => (
    <div
      ref={ref}
      className={cn("inline-flex h-10 items-center rounded-lg bg-muted p-1 text-muted-foreground", className)}
      {...props}
    />
  ),
)

interface TabsTriggerProps extends ButtonHTMLAttributes<HTMLButtonElement> {
  value: string
}

const TabsTrigger = forwardRef<HTMLButtonElement, TabsTriggerProps>(
  ({ children, className, value, ...props }, ref) => {
    const { onValueChange, value: selectedValue } = useTabsContext()

    return (
      <button
        ref={ref}
        aria-selected={selectedValue === value}
        className={cn(
          "inline-flex h-8 items-center justify-center rounded-md px-3 text-sm font-medium transition-colors outline-none focus-visible:ring-2 focus-visible:ring-ring/30 focus-visible:ring-offset-2 focus-visible:ring-offset-background aria-selected:bg-background aria-selected:text-foreground aria-selected:shadow-sm",
          className,
        )}
        type="button"
        onClick={() => onValueChange(value)}
        {...props}
      >
        {children}
      </button>
    )
  },
)

interface TabsContentProps extends HTMLAttributes<HTMLDivElement> {
  value: string
}

const TabsContent = forwardRef<HTMLDivElement, TabsContentProps>(
  ({ children, className, value, ...props }, ref) => {
    const { value: selectedValue } = useTabsContext()

    if (selectedValue !== value) {
      return null
    }

    return (
      <div ref={ref} className={cn("outline-none", className)} {...props}>
        {children}
      </div>
    )
  },
)

TabsList.displayName = "TabsList"
TabsTrigger.displayName = "TabsTrigger"
TabsContent.displayName = "TabsContent"

export { Tabs, TabsContent, TabsList, TabsTrigger }
