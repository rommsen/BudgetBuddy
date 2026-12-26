/// Der Kopf der Seite „Reports“ (ledger-xk67j, ADR 0115 Nachtrag 2026-12-22): Titel und die Tabs der drei
/// Reports (budgeting-s0shb). Jeder Tab ist eine Route (`#/reports`, `#/reports/vermoegen`, `#/reports/ausgabenentwicklung`),
/// deshalb behalten Neuladen und Zurück den Tab.
module Components.Reports.Head

open Feliz
open Types
open Client.DesignSystem

/// Der dritte Name mit weichem Trennstrich (U+00AD): bei 412 px bricht er zu „Ausgaben-entwicklung“ um.
let private trendLabel = "Ausgaben\u00ADentwicklung"

/// Der Kopf mit dem Tab der Seite `page` als gewähltem. `navigate` öffnet die Seite eines anderen Tabs.
let view (page: Page) (navigate: Page -> unit) : ReactElement =
    let tab (label: string) (target: Page) : Tabs.Tab =
        { Label = label
          IsActive = (page = target)
          OnClick = fun () -> if page <> target then navigate target }
    Html.div [
        prop.custom ("data-testid", "reports-head")
        prop.className "flex flex-col gap-1"
        prop.children [
            PageHeader.topAboveTabs "Reports"
            Html.div [
                prop.className "md:max-w-[560px]"
                prop.children [
                    Tabs.bar "report-tabs" "Reports" [
                        tab "Einnahmen und Ausgaben" Reports
                        tab "Vermögen" ReportsWealth
                        tab trendLabel ReportsTrend
                    ]
                ]
            ]
        ]
    ]
