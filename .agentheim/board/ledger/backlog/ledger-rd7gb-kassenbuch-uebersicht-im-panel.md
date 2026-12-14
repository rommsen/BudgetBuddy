---
id: ledger-rd7gb
title: Kassenbuch-Panel ohne Auswahl zeigt die Übersicht des Kontos (Stand, Eingänge und Ausgaben im Monat, Braucht dich, letzter Abruf, Gelöschte), „Abgerufen“ am Handy, rechter Rand bei 1288 px
status: backlog
type: feature
context: ledger
created: 2026-12-14
completed:
depends_on: [design-system-001-styleguide, design-system-y63wj, ledger-gssdy]
blocks: []
tags: [kassenbuch, frontend, skizze, panel, abfrage, handy]
related_adrs: [0017, 0049, 0087, 0103, 0114]
related_research: []
prior_art: [ledger-dxxj7, ledger-cnaz3, ledger-j7ke3, ledger-p3n8k, budgeting-t5ke3]
---

## Why
Roman am 14.12.2026 im Vergleich mit YNAB: Am PC gehe ohne gewählte Buchung viel Fläche verloren, das Panel zeigt
nur „Buchung wählen, um Details zu sehen.“. Dort soll stehen, was das Konto gerade ausmacht und was ihn braucht.

Teil B von dreien aus ledger-dxxj7 (Kassenbuch führt das Auge). Teil A ist ledger-gssdy (Eingänge grün, Chips,
Handy-Zeile), Teil C ist ledger-dxxj7 selbst (Rückweg und Tastenleiste, Gesamtvergleich mit der Skizze).

## What
Vorlage ist die Skizze https://claude.ai/artifact/DTvgbWCXBrZ6ArsLUD1hQ5, Ansichten „Kassenbuch am PC, nichts
gewählt“ (`KassenbuchPc.dc.html`, rechte Spalte) und „Kassenbuch am Handy“ (`KassenbuchHandy.dc.html`, Kopf),
freigegeben von Roman am 14.12.2026.

Von Roman entschieden (14.12.2026):
- **Panel ohne Auswahl (PC)**: Name und Stand des gewählten Kontos groß, Eingänge und Ausgaben des laufenden
  Monats, „Braucht dich“ (zu prüfen, ohne Kategorie, Konto weicht ab; ist nichts offen, steht „✓ alles geprüft“
  und „✓ keine“), letzter Abruf je Bank.
- **„Eingänge“ und „Ausgaben“ im Monat zählen ohne Überträge zwischen eigenen Konten.**
- **„n gelöschte Buchungen zeigen“** als Link unten im Panel. Die Zeile über der Tabelle entfällt.
- **Rechter Rand**: in Romans Screenshots sind „+ Buchung“ und „geprüft“ abgeschnitten, ob vom Zuschnitt, ist offen.
  Bei rund 1288 px Fensterbreite nachstellen, bei echtem Überlauf beheben, mit Regressionsschutz im Layout-Sweep.

Standard des Conductors (14.12.2026, Empfehlungen des Refine):
- Ein Klick in „Braucht dich“ setzt den passenden Chip; offene Fälle heißen „<n> offen ›“ in Gelb.
- Zeilen „<Konto> weicht ab“ stehen nur in „Alle Konten“.
- „Abrufen“ am Handy bleibt der Symbolknopf (Abweichung (e)).

### Stand im Code (14.12.2026)
- Ab 1024 px steht das Panel immer (`panelShown`, `FilterBarColumn` in `src/Client/Components/Ledger/View.fs` um
  Zeile 4907). Ohne Buchung, Auswahl und „Neue Buchung“ ist `panelContentFor` `PanelEmpty`, gerendert als
  `Detail.emptyPanel emptyPanelText` („Buchung wählen, um Details zu sehen.“, um Zeile 4161 und 4990).
- Zähler aus `LedgerEntryPage` (`src/Shared/Domain.fs` um 2059): `NeedsReviewCount`, `AskLenaCount`,
  `WithoutCategoryCount` je Konto oder alle, unabhängig von den Filtern; `DeletedCount` je Konto mit den
  Such-Filtern (`getLedgerEntriesPage`, `src/Server/Ledger/QueryHandlers.fs` um 844).
- „weicht ab“: `BankComparison` mit `deviatingAccountIds` (`src/Client/Components/Ledger/State.fs` um 72), geladen mit
  `LoadBalances` über `LoadBankComparison` (State.fs um 2254 bis 2300).
- Abruf: `getSyncHistory: int -> Async<SyncSession list>` (SyncApi, `src/Shared/Api.fs` um 209); je Lauf
  `Banks: BankFetch list` mit `BankRan (counts, problem)` oder `BankSkipped`, dazu `StartedAt`, `CompletedAt`
  (`src/Shared/Domain.fs` um 585 bis 615). Die Übersicht lädt es heute mit 10 (`todoSourcesCmd`,
  `src/Client/Components/Overview/State.fs` um 52).
- Gelöschte: ab 1024 px `deletedToggleRow` über der Tabelle (`View.fs` um 4383), nur bei `DeletedCount > 0`, mit
  `deletedCountText` („n gelöschte Buchungen ausgeblendet“ bzw. „n Buchungen, davon k gelöscht“) und dem Schalter
  „Gelöschte zeigen“ (`ToggleIncludeDeleted`, Neuaufbau der Liste). Unter 1024 px im Filter-Sheet
  (`Input.countSwitchRow "filter-deleted"`).
- Einen Monatswert für das Kassenbuch gibt es nicht. Der Report „Einnahmen und Ausgaben“ (`getIncomeExpenseReport`,
  budgeting-t5ke3) passt nicht: er rechnet über alle Konten, Einnahmen nur auf „Inflow: Ready to Assign“ und
  Ausgaben netto je Kategorie (Erstattungen mindern). Eine Rechnung im Client geht nicht, die Liste lädt seitenweise.
- Kopf unter 1024 px: `ledgerHeaderLineView` (`View.fs` um 5117) zeigt dort nur den Stand des Spiegels, ohne YNAB
  nichts (`lastRunSubtitle`). „Abrufen“ ist der Symbolknopf `PageHeader.iconButton "Abrufen" Icons.fetch`.
- Übertrag im Server: `uncategorizedShare` (`src/Server/Ledger/Domain.fs` um 484) erkennt ihn an `TransferAccountId`
  oder `TransferEntryId` und an Split-Zeilen mit Ziel `ToTransfer`.

### Monatssummen: neue Lesesicht `getLedgerMonthFlow`
- Anfrage `LedgerMonthFlowQuery = { AccountId: Guid option; Month: string }` („YYYY-MM-01“, `None` = „Alle Konten“),
  Antwort `Result<LedgerMonthFlow, string>` mit `LedgerMonthFlow = { Inflow: Money; Outflow: Money }` (Outflow
  negativ). Im `LedgerApi`.
- Konto: das in der Seitenleiste gewählte (wie Kopf und Panel-Kopf). Monat: der laufende Kalendermonat des Berliner
  Kalendertags (`Client.BerlinDate.today`), der Client schickt den Monatsersten (vorhandenen Formatierer nutzen,
  keine Formatangabe im interpolierten String, `.claude/rules/fable-pitfalls.md`). Gezählt nach Buchungsdatum vom
  Ersten bis zum letzten Tag.
- Je Anteil: ohne Split die ganze Buchung, mit Split jede Zeile einzeln. Positiver Anteil in Eingänge, negativer in
  Ausgaben (Bruttosummen, eine Erstattung ist ein Eingang).
- Überträge zählen nie (Buchung mit `TransferAccountId` oder `TransferEntryId`, Split-Zeile mit Ziel `ToTransfer`),
  auch nicht in „Alle Konten“. Gelöschte (`Removal`) zählen nie, unabhängig von „Gelöschte zeigen“.
- Filter der Liste (Chips, Suche, Zeitraum, Betrag, Sortierung) wirken nicht: die Summen gehören zum Konto wie der
  Zähler „Zu prüfen“.
- Rechnung als reine Funktion in `src/Server/Ledger/Domain.fs`, geladen über `QueryHandlers.fs` und `Persistence.fs`
  in einer Abfrage mit `@`-Parametern, Summe in F# (ADR 0017). Validierung in `src/Server/Validation.fs`.
- Der Client lädt die Summen mit `LoadBalances` (wie `LoadBankComparison`: mit dem Kassenbuch, nach „Abrufen“, nach
  jeder Änderung einer Buchung) und beim Kontowechsel (`SelectFilter`), mit Generationszähler wie
  `BankComparisonGeneration`; geladene Werte bleiben bis zur Antwort stehen.

### „Braucht dich“
- „Zu prüfen“ aus `NeedsReviewCount`, „Ohne Kategorie“ aus `WithoutCategoryCount`, „weicht ab“ aus
  `deviatingAccountIds`. Keine neue Abfrage.
- Bei 0: „✓ alles geprüft“ bzw. „✓ keine“ in `success-soft`, kein Knopf. Über 0: „<n> offen ›“ in Gelb, die Zeile
  ist ein Knopf und setzt den Chip „Zu prüfen“ bzw. „Ohne Kategorie“ (ist er an, bleibt er an). Grund: man bleibt
  im Kassenbuch und prüft mit G; das Durchgehen hat im Kopf schon „n durchgehen“.
- Nur in „Alle Konten“ je abweichendem Konto eine Zeile „<Konto> weicht ab ›“; ein Klick wählt das Konto
  (`SelectFilter (OneAccount id)`), dann steht sein Bankvergleich im Kopf (ledger-j7ke3). Grund für „nur in Alle
  Konten“: bei einem gewählten Konto steht der Vergleich schon im Kopf.

### Letzter Abruf je Bank
Aus `getSyncHistory 50`, ohne Server-Code: je Bank (Reihenfolge Comdirect, ING, Name `importBankName`) der jüngste
Lauf, in dem sie `BankRan` ohne Problem war, Zeit `CompletedAt` (fehlt sie, `StartedAt`) über `dayTimeText` („heute
21:30“). Eine Bank ohne solchen Lauf steht nicht da; ohne Zeile entfällt der Abschnitt. Geladen mit `LoadBalances`.
Am Handy steht unter „Kassenbuch“ „Abgerufen <Zeit>“ mit dem jüngsten Erfolg über alle Banken (dieselbe reine
Funktion), mit YNAB davor der Stand des Spiegels wie heute, getrennt mit „ · “; ohne Abruf nichts.

### Gelöschte
Die Zeile `deletedToggleRow` entfällt. Unten in der Übersicht ein Textknopf: aus „n gelöschte Buchungen zeigen“ (bei 1
„1 gelöschte Buchung zeigen“), nur bei `DeletedCount > 0`; an „n gelöschte Buchungen ausblenden“ (bei 0 „Gelöschte
ausblenden“), solange `IncludeDeleted` gilt. Beide schicken `ToggleIncludeDeleted`. Unter 1024 px bleibt der heutige
Ort (Schalter mit Anzahl im Filter-Sheet, Chip „mit Gelöschten“).

### Gilt weiter und ist in der Skizze nicht gezeichnet
- Zusammenfassung der Auswahl ab zwei Buchungen, „Neue Buchung“ und Detail im Panel: unverändert, sie verdrängen die
  Übersicht wie heute den Satz.
- Kopf am PC: „n durchgehen“ (nur bei n > 0), Bankvergleich unter dem Kopf bei einem gewählten Konto, „weicht ab“
  unter dem Konto in der Seitenleiste, Hinweis zu gescheiterten Kontoständen.
- Summenzeile der Treffer bei gesetztem Filter, „Filter löschen“, Hinweis „Reihenfolge veraltet“.
- Handy: Filter-Sheet mit „Gelöschte zeigen“, Bankvergleich unter dem Feld „Konto“, „+ Buchung“ in der Meldungsleiste.
- Tab „Regeln“ mit seinem Panel unverändert.

### Abweichungen von der Skizze (Standard des Conductors, 14.12.2026)
- (e) „Abrufen“ am Handy bleibt der Symbolknopf `PageHeader.iconButton` mit `Icons.fetch` wie heute und wie auf der
  Übersicht, statt Textknopf „Abrufen“. Grund: dieselbe Aktion sieht an beiden Orten gleich aus (ledger-gy77x,
  Styleguide §5 PageHeader). Punkt für Romans Sichtprüfung.
- (j) Abschnittsköpfe „BRAUCHT DICH“ und „ABRUF“ im Stil des Abschnitts „Konten“ der Seitenleiste
  (`Navigation.sidebar`), der in der Skizze gleich gezeichnet ist.

## Acceptance criteria

### Monatssummen (Server)
- [ ] `getLedgerMonthFlow` im `LedgerApi` (`src/Shared/Api.fs`, Doc-Kommentar mit Zweck und Rückgabe wie die
      Nachbarn), Typen in `src/Shared/Domain.fs`, Regeln nach „Monatssummen“ oben. Validierung in
      `src/Server/Validation.fs`, alle Fehler gesammelt: Monat nicht „YYYY-MM-01“, unbekanntes Konto. Adapter in
      `src/Server/Api.fs` ohne Logik.
- [ ] Reine Funktion in `src/Server/Ledger/Domain.fs` mit Tests je Fall: Eingang, Ausgabe, Übertrag über
      `TransferAccountId`, Übertrag über `TransferEntryId`, Split mit Zeile `ToTransfer` (nur die übrigen Zeilen
      zählen), Split mit Zeilen beider Vorzeichen (je Zeile), Split mit `Uncategorized`-Zeile (zählt), gelöschte
      Buchung (zählt nicht).
- [ ] Handler-Test mit In-Memory-SQLite nach dem Kassenbuch-Muster (`freshAccount`, `testSequencedGroup
      TestGroups.InMemoryDb`): ein Konto und „Alle Konten“; Buchungen am Ersten und am Letzten des Monats zählen,
      am Letzten des Vormonats und am Ersten des Folgemonats nicht.
- [ ] `src/Tests/RemotingEndpointNegativeTests.fs` hat eine Zeile für `getLedgerMonthFlow` (ungültiger Monat,
      unbekanntes Konto). `src/Tests/RemotingPipelineTests.fs`: `LedgerApi` hat dort schon einen Aufruf, ohne neues
      Interface bleibt es dabei (Doktrin Punkt 10).
- [ ] Kein N+1: eine Abfrage für die Buchungen des Monats, Summe in F#.

### Übersicht im Panel (PC, ab 1024 px)
- [ ] Bei `PanelEmpty` zeigt das Panel die Übersicht in der Hülle von `Detail.panelWith`, Innenabstand 20 × 24 px,
      von oben mit 20 px Abstand:
  - [ ] Kontoname bzw. „Alle Konten“ 12 px `text-secondary`; darunter der Stand Mono 28 px halbfett (Kontostand
        nach §2: `text-primary`, negativ Rot; beim Laden `Loading.amountSkeleton`, nach einem Fehler fehlt er, der
        vorhandene Hinweis zu den Ständen nennt den Fehler); darunter „Keine Buchung gewählt“ 12 px `text-muted`.
  - [ ] Zwei Kacheln nebeneinander (gleich breit, 12 px Abstand, Innenabstand 12 × 14 px, Radius 10 px, Fläche
        `bg-card`, Rand `border-subtle`): „Eingänge im <Monat>“ und „Ausgaben im <Monat>“ (12 px `text-secondary`,
        Monat über `Shared.Budgeting.monthNameLabel`), darunter der Betrag Mono 17 px halbfett: Eingänge in
        `success-soft` mit „+“, Ausgaben `text-primary` mit „-“. Beim Laden Platzhalter, nach einem Fehler statt der
        Kacheln „Monatssummen konnten nicht geladen werden“ mit „Erneut versuchen“ (`ErrorDisplay.cardCompactWith`).
  - [ ] „BRAUCHT DICH“ (Kopf nach (j)), Zeilen 44 px mit Linie `border-subtle`, links das Wort 14 px
        `text-primary`, rechts der Stand 13 px nach „Braucht dich“ oben; Kontozeilen 48 px, Name 14 px, „weicht ab“
        12 px Gelb, „›“ Gelb. Solange die Liste lädt, Platzhalter an der Stelle der Zahlen. Gelb nie ohne Wort (§2).
  - [ ] „ABRUF“ (Kopf nach (j)), je Bank eine Zeile 32 px, 13 px, Name `text-secondary`, Zeit `text-primary`.
        Scheitert `getSyncHistory`, fehlt der Abschnitt ohne Toast.
  - [ ] Unten links der Textknopf zu den Gelöschten nach „Gelöschte“ oben, 12 px `text-muted`, unterstrichen. Gibt es
        keinen DS-Knopf in dieser Gestalt, wird er eine Variante in `Button.fs` mit Zeile **Button** im Styleguide und
        Eintrag auf `/styleguide`.
- [ ] `deletedToggleRow` entfällt samt `deletedCountText`, wenn danach kein Aufrufer bleibt (Tests anpassen oder
      streichen); unter 1024 px bleibt alles wie heute.
- [ ] Was die Übersicht zeigt, ist eine reine Funktion des Modells (Vorbild `panelContentFor`,
      `bankComparisonDisplay`), getestet unter .NET: Kontoname, Stand, Monatsname, Zustand der Summen, „Zu prüfen“
      und „Ohne Kategorie“ erledigt oder offen mit Zahl, abweichende Konten nur in „Alle Konten“, Text des Knopfs zu
      den Gelöschten (fehlt, zeigen mit 1 und n, ausblenden mit und ohne Zahl). Die Bankzeilen aus
      `SyncSession list` sind eine eigene reine Funktion mit Tests: Reihenfolge, jüngster Erfolg gewinnt, ein späterer
      Fehlschlag ändert die Zeit nicht, `BankSkipped` zählt nicht, ohne `CompletedAt` gilt `StartedAt`, ohne Erfolg
      keine Zeile; dazu die Zeile „Abgerufen …“ am Handy (ohne Abruf keine, mit YNAB nach dem Spiegel).
- [ ] Die Klicks in „Braucht dich“ sind im Client-`update` getestet: Chip „Zu prüfen“ bzw. „Ohne Kategorie“ ist danach
      an, auch wenn er vorher an war; die Kontozeile wählt das Konto.
- [ ] Die Bausteine (Kopf mit Stand, Kachel, Zeile „Braucht dich“ erledigt/offen/Konto, Bankzeile) liegen in
      `src/Client/DesignSystem/` (etwa `Detail.overview*`), mit Zeile im Styleguide §5 (**Detail**) und einem
      Abschnitt auf `/styleguide` mit allen Zuständen. Neue Größen (28 px; 17 px kommt aus ledger-gssdy) als Token in
      `Tokens.FontSizes`, kein `text-[Npx]` im Feature-Code.
- [ ] Styleguide: §7.6 und §7.12 nennen für das Kassenbuch die Übersicht statt des Satzes (das leere Panel anderer
      Seiten bleibt); §7.14 bekommt die Ausnahme „Die Übersicht im Panel des Kassenbuchs hat wie die Skizze mehr
      Größen: Abschnittskopf 10 px, Wörter 12 px, Werte 13 px, Zeilen 14 px, Kacheln 17 px, Stand 28 px.“; §2
      „Praktische Konsequenzen“ sagt, dass die Kacheln keine Einzelbeträge mit Rot und Grün sind (Eingänge
      `success-soft`, Ausgaben neutral wie in der Liste).

### Rechter Rand bei rund 1288 px
- [ ] Nachstellen: Fenster 1288 × 800, Tab „Buchungen“, nichts gewählt und eine geprüfte Buchung gewählt, Screenshots
      im Outcome. Ist „+ Buchung“ oder „geprüft“ abgeschnitten oder ragt über den Rand, ist es ein Layoutbug:
      Regressionstest im Sweep, rot vor dem Fix in `npm run test:sweeps` (Doktrin Punkt 8), dann Fix. Ist nichts
      abgeschnitten, sagt das Outcome das mit den Screenshots.

### Fixtures, Sweep, Vergleich, Gate
- [ ] Jeder Mock der Kassenbuch-Seite (`mockLedger` in `scripts/layout-states.mjs`, `mockLedgerApi` in
      `scripts/ledger-status-column.mjs` und die übrigen `scripts/*.test.mjs` mit `getLedgerEntriesPage`) beantwortet
      `getLedgerMonthFlow` und `getSyncHistory`, im selben Schritt wie der Endpoint. Kein bestehender Record in
      `src/Shared/` bekommt ein Pflichtfeld; tut es einer doch, werden die Fixtures im selben Schritt mitgezogen.
- [ ] Layout-Sweep ohne neuen Zustand (`MAX_LAYOUT_STATES` = 63 ist erreicht): `kassenbuch` und `kassenbuch-detail`
      bekommen die Breite 1288 dazu (Kommentar mit ledger-rd7gb und dem Grund). Ein PC-Zustand zeigt die Übersicht
      mit offenen Zeilen in „Braucht dich“, einer Zeile „weicht ab“ („Alle Konten“), zwei Bankzeilen und dem Knopf zu
      den Gelöschten; der Handy-Teil von `kassenbuch` zeigt „Abgerufen …“. Welche Zustände wie erweitert wurden, steht
      im Outcome. `npm run test:sweeps` grün (Layout und Tasten).
- [ ] Ausschnitt neben der Skizze verglichen, Abweichungen nur die genannten: Screenshot von BB bei 1440 × 900 (nichts
      gewählt, rechte Spalte) und 390 × 844 (Kopf) neben den Screenshots der Skizze (Pfade gibt der Conductor mit), im
      Outcome mit Pfaden und den Unterschieden; jeder ist (e), (j) oder Daten.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.
- [ ] README des Kontexts über `README_DELTA`, geprüft mit `npm run check:readme-delta -- --bc ledger`: neue Lesesicht
      (Key commands bzw. Sichten), **Buchungs-Detail** (Übersicht statt Satz), **Kassenbuch am PC** (Zeile Gelöschte
      entfällt, Knopf im Panel), **Kassenbuch unter 1024 px** (Kopf „Abgerufen“).

### Sichtprüfung durch Roman (Prüfliste nach dem Bau)
- [ ] Das Panel ohne Auswahl wirkt nicht überladen und zeigt auf einen Blick, was das Konto braucht. [human-eye]
- [ ] (e) Abrufen am Handy als Symbol: Skizze und BB nebeneinander (390 px). [human-eye]

## Notes
- Skizze: Quelltext unter `/private/tmp/claude-501/s/444968196774/scratchpad/skizze-final/` (kann nach einem
  Neustart weg sein; der Conductor legt die Dateien vor dem work-Lauf neu ab, Artifact
  https://claude.ai/artifact/DTvgbWCXBrZ6ArsLUD1hQ5). Screenshots der Skizze besorgt der Conductor vor dem work-Lauf
  von Roman. Die Skizze kommt nicht ins Repo, sie enthält echte Buchungen: daraus nur Farben, Maße und Texte der
  Oberfläche.
- Farben der Skizze auf Tokens: `#111128` = `bg-card`, `#1c1c38` = `border-subtle`, `#2a2a4a` = `border`,
  `#e8e8f0`/`#a3a3bd`/`#8787a5` = text primary/secondary/muted, `#cdb27a` = `attention`, `#78dc90` = `success-soft`
  (aus design-system-y63wj). Panel 432 px bei 1440 px = 30 % (§7.6).
- Läuft nach ledger-gssdy, weil beide `src/Client/Components/Ledger/View.fs`, `Detail.fs`, den Styleguide und
  `scripts/layout-states.mjs` (Zustand `kassenbuch`) anfassen. ledger-dxxj7 (Teil C) läuft danach.
- Code-Stellen: `panelContentFor`, `emptyPanelText` (View.fs um 4150), `deletedToggleRow` (um 4383),
  `FilterBarColumn` (um 4907), `ledgerHeaderLine`, `ledgerHeaderLineView` (um 5098), `dayTimeText` (um 946),
  `LoadBalances` (State.fs um 2254), `getLedgerEntriesPage` (QueryHandlers.fs um 844), `uncategorizedShare`
  (Ledger/Domain.fs um 484).
- Nachtrag Conductor, 14.12.2026: Screenshots und Quelltext der Skizze liegen dauerhaft unter
  `~/my_apps/budgetbuddy-dev/skizzen/auge-fuehren/` (`Main.png`, `Handy.png`, `KassenbuchPc.png`,
  `KassenbuchPcDetail.png`, `KassenbuchHandy.png`, je 2x, dazu die `.dc.html`). Das ersetzt frühere Sätze, die
  Screenshots fehlten. Außerhalb des Repos, weil die Skizze echte Buchungen zeigt; nichts davon ins Repo kopieren.
