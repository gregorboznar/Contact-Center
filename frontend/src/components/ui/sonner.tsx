import { Toaster as Sonner, type ToasterProps } from "sonner"

import { useTheme } from "@/providers/theme-provider"

function Toaster(props: ToasterProps) {
  const { resolvedTheme } = useTheme()

  return (
    <Sonner
      theme={resolvedTheme}
      position="top-right"
      richColors
      closeButton
      {...props}
    />
  )
}

export { Toaster }
