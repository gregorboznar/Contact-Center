import {
  ActivityIcon,
  CreditCardIcon,
  DollarSignIcon,
  DownloadIcon,
  UsersIcon,
} from "lucide-react"

import { Button } from "@/components/ui/button"
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card"
import { Tabs, TabsContent, TabsList, TabsTrigger } from "@/components/ui/tabs"
import { Avatar, AvatarFallback } from "@/components/ui/avatar"
import { cn } from "@/lib/utils"

const metricCards = [
  { delta: "+20.1% from last month", icon: DollarSignIcon, label: "Total Revenue", value: "$45,231.89" },
  { delta: "+180.1% from last month", icon: UsersIcon, label: "Subscriptions", value: "+2350" },
  { delta: "+19% from last month", icon: CreditCardIcon, label: "Sales", value: "+12,234" },
  { delta: "+201 since last hour", icon: ActivityIcon, label: "Active Now", value: "+573" },
]

const chartData = [
  { label: "Jan", value: 2200 },
  { label: "Feb", value: 3300 },
  { label: "Mar", value: 3800 },
  { label: "Apr", value: 5400 },
  { label: "May", value: 4000 },
  { label: "Jun", value: 5300 },
  { label: "Jul", value: 2250 },
  { label: "Aug", value: 4150 },
  { label: "Sep", value: 4650 },
  { label: "Oct", value: 3200 },
  { label: "Nov", value: 2100 },
  { label: "Dec", value: 5600 },
]

const recentSales = [
  { amount: "+$1,999.00", email: "olivia.martin@email.com", name: "Olivia Martin" },
  { amount: "+$39.00", email: "jackson.lee@email.com", name: "Jackson Lee" },
  { amount: "+$299.00", email: "isabella.nguyen@email.com", name: "Isabella Nguyen" },
  { amount: "+$99.00", email: "will@email.com", name: "William Kim" },
  { amount: "+$39.00", email: "sofia.davis@email.com", name: "Sofia Davis" },
]

const chartLabels = ["$6000", "$4500", "$3000", "$1500", "$0"]

function getInitials(name: string) {
  return name
    .split(" ")
    .map((part) => part[0] ?? "")
    .join("")
    .slice(0, 2)
    .toUpperCase()
}

function RevenueChart() {
  const maxValue = Math.max(...chartData.map((item) => item.value))

  return (
    <div className="relative h-[320px]">
      <div className="absolute inset-y-0 left-0 flex w-12 flex-col justify-between text-xs text-muted-foreground">
        {chartLabels.map((label) => (
          <span key={label}>{label}</span>
        ))}
      </div>

      <div className="ml-14 grid h-full grid-rows-4">
        {[0, 1, 2, 3].map((row) => (
          <div key={row} className="border-t border-border/70" />
        ))}
      </div>

      <div className="absolute inset-x-0 bottom-0 left-14 flex h-full items-end gap-3">
        {chartData.map((item) => (
          <div key={item.label} className="flex flex-1 flex-col items-center justify-end gap-2">
            <div
              className={cn(
                "w-full max-w-10 rounded-t-md bg-primary shadow-sm transition-transform hover:-translate-y-1",
              )}
              style={{ height: `${(item.value / maxValue) * 100}%` }}
            />
            <span className="text-xs text-muted-foreground">{item.label}</span>
          </div>
        ))}
      </div>
    </div>
  )
}

function AdminDashboardPage() {
  return (
    <div className="flex flex-col gap-6">
      <div className="flex flex-col gap-4 md:flex-row md:items-start md:justify-between">
        <div className="flex flex-col gap-2">
          <h1 className="text-3xl font-semibold tracking-tight text-foreground">Dashboard</h1>
          <p className="max-w-2xl text-sm text-muted-foreground sm:text-base">
            A clean operations snapshot with the same overall spacing and visual rhythm as shadcn-admin.
          </p>
        </div>

        <Button className="self-start md:self-auto">
          <DownloadIcon data-icon="inline-start" />
          Download
        </Button>
      </div>

      <Tabs className="flex flex-col gap-6" defaultValue="overview">
        <TabsList className="w-fit">
          <TabsTrigger value="overview">Overview</TabsTrigger>
          <TabsTrigger value="analytics">Analytics</TabsTrigger>
          <TabsTrigger value="reports">Reports</TabsTrigger>
          <TabsTrigger value="notifications">Notifications</TabsTrigger>
        </TabsList>

        <TabsContent value="overview">
          <div className="flex flex-col gap-6">
            <section className="grid gap-4 md:grid-cols-2 xl:grid-cols-4">
              {metricCards.map((card) => (
                <Card key={card.label}>
                  <CardHeader className="flex flex-row items-center justify-between gap-2 pb-2">
                    <CardTitle className="text-sm font-medium">{card.label}</CardTitle>
                    <card.icon className="size-4 text-muted-foreground" />
                  </CardHeader>
                  <CardContent>
                    <div className="text-3xl font-semibold tracking-tight">{card.value}</div>
                    <p className="mt-1 text-sm text-muted-foreground">{card.delta}</p>
                  </CardContent>
                </Card>
              ))}
            </section>

            <section className="grid gap-4 xl:grid-cols-[minmax(0,1.8fr)_minmax(320px,1fr)]">
              <Card>
                <CardHeader>
                  <CardTitle>Overview</CardTitle>
                </CardHeader>
                <CardContent>
                  <RevenueChart />
                </CardContent>
              </Card>

              <Card>
                <CardHeader className="gap-1">
                  <CardTitle>Recent Sales</CardTitle>
                  <CardDescription>You made 265 sales this month.</CardDescription>
                </CardHeader>
                <CardContent className="flex flex-col gap-5">
                  {recentSales.map((sale) => (
                    <div key={sale.email} className="flex items-center justify-between gap-3">
                      <div className="flex min-w-0 items-center gap-3">
                        <Avatar className="size-10">
                          <AvatarFallback>{getInitials(sale.name)}</AvatarFallback>
                        </Avatar>
                        <div className="min-w-0">
                          <p className="truncate text-sm font-medium text-foreground">{sale.name}</p>
                          <p className="truncate text-sm text-muted-foreground">{sale.email}</p>
                        </div>
                      </div>
                      <p className="text-sm font-semibold text-foreground">{sale.amount}</p>
                    </div>
                  ))}
                </CardContent>
              </Card>
            </section>
          </div>
        </TabsContent>

        <TabsContent value="analytics">
          <Card>
            <CardHeader>
              <CardTitle>Analytics</CardTitle>
              <CardDescription>
                This tab is ready for charts, conversion funnels, and deeper reporting modules.
              </CardDescription>
            </CardHeader>
          </Card>
        </TabsContent>

        <TabsContent value="reports">
          <Card>
            <CardHeader>
              <CardTitle>Reports</CardTitle>
              <CardDescription>
                Keep downloadable summaries, exports, and scheduled report cards here.
              </CardDescription>
            </CardHeader>
          </Card>
        </TabsContent>

        <TabsContent value="notifications">
          <Card>
            <CardHeader>
              <CardTitle>Notifications</CardTitle>
              <CardDescription>
                Use this surface for alerts, release notes, and team visibility later on.
              </CardDescription>
            </CardHeader>
          </Card>
        </TabsContent>
      </Tabs>
    </div>
  )
}

export { AdminDashboardPage }
