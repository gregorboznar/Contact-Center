import { ClipboardListIcon, LayoutGridIcon, type LucideIcon } from "lucide-react"

import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card"

interface AdminPlaceholderPageProps {
  description: string
  title: string
}

const placeholderBlocks: Array<{
  description: string
  icon: LucideIcon
  title: string
}> = [
  {
    description: "Sketch the core UI module here when this section is ready to ship.",
    icon: ClipboardListIcon,
    title: "Workflow blocks",
  },
  {
    description: "Keep rollout guidance, release scope, and key metrics visible for the team.",
    icon: LayoutGridIcon,
    title: "Operational notes",
  },
  {
    description: "Use this placeholder as a clean shadcn surface for future production content.",
    icon: ClipboardListIcon,
    title: "Next step",
  },
]

function AdminPlaceholderPage({ description, title }: AdminPlaceholderPageProps) {
  return (
    <div className="flex flex-col gap-6">
      <div className="flex flex-col gap-2">
        <h1 className="text-3xl font-semibold tracking-tight text-foreground">{title}</h1>
        <p className="max-w-2xl text-sm text-muted-foreground sm:text-base">{description}</p>
      </div>

      <div className="grid gap-4 lg:grid-cols-3">
        {placeholderBlocks.map((block) => (
          <Card key={block.title}>
            <CardHeader className="gap-4">
              <div className="flex size-10 items-center justify-center rounded-lg bg-muted text-foreground">
                <block.icon className="size-4" />
              </div>
              <div className="flex flex-col gap-1">
                <CardTitle>{block.title}</CardTitle>
                <CardDescription>{block.description}</CardDescription>
              </div>
            </CardHeader>

            <CardContent>
              <div className="grid gap-2">
                <div className="h-10 rounded-lg bg-muted" />
                <div className="h-24 rounded-lg border border-dashed border-border bg-muted/50" />
              </div>
            </CardContent>
          </Card>
        ))}
      </div>
    </div>
  )
}

export { AdminPlaceholderPage }
