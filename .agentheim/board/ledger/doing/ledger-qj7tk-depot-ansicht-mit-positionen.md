---
id: ledger-qj7tk
title: "Depot-Ansicht im Kassenbuch: Positionen eines Wertpapierkontos mit Stückzahl, Kurs und Kurszeitpunkt, Wert, Einstand, Gewinn oder Verlust, Marke „neu“ und Papier einordnen"
status: doing
type: feature
context: ledger
created: 2026-12-18
completed:
depends_on: [design-system-001-styleguide, banking-import-rrvwj, ledger-zjh7n, ledger-nwd34, ledger-be7st]
blocks: []
tags: [kassenbuch, depot, frontend, skizze]
related_adrs: [0117, 0016]
related_research: [depots-neben-budget-2026-12-18, consors-depot-und-kursquellen-2026-12-18]
prior_art: [ledger-d3p7v]
---

## Why
Roman will je Wertpapier Stückzahl, Kurs, Einstand und Gewinn oder Verlust sehen (ADR 0117 Punkt 7).

## What
Im Kassenbuch bei einem Wertpapierkonto die Positionen des letzten Depotbestands: Name, WKN, Stück, Kurs mit Kurszeitpunkt, Wert, Einstand, Gewinn oder Verlust absolut und in Prozent, Summe. Dazu Marke „neu“, der Dialog „Neues Papier im Depot“ (Budget-Geld oder Vermögen; Budget-Geld legt ein neues Konto im Budget an, ohne Buchung, ADR 0117 Nachträge 2026-12-19 und 2026-12-20, Befehl „Papier einordnen“ aus `ledger-zjh7n`) und bei einem Konto im Budget der Hinweis „Kauf oder Verkauf nicht zugeordnet“ mit Sprung zur Buchung. Ins Direkt-Depot (außerhalb) kommen Käufe und Verkäufe nie als Übertrag, dort gibt es den Hinweis nicht. Entscheidungen Roman 2026-12-19 zur Skizze: Kopf und Panel wie heute in BB („n durchgehen“ nur auf dem Tab Buchungen; Eingänge/Ausgaben, Zu prüfen, Ohne Kategorie, Gelöschte im Panel); ein nicht zugeordneter Kauf oder Verkauf zeigt eine echte Abweichung wie „weicht ab“ (`Card.bankDeviation`, Kursänderung als eigene Zeile), sonst bleibt die Lücke zwischen zwei Bewertungen neutral grau; die Seitenleiste trennt die Konten in „Budget“ und „Vermögen“ (gilt auf jeder Seite, „Alle im Budget“ summiert nur Budget-Konten, die Kontenwahl am Handy trennt genauso); ein Klick auf eine Position öffnet ihr Detail im Panel, am Handy als Sheet. Entscheidung Roman 2026-12-20: kein Umhängen, das Detail hat keine Knöpfe.

## Acceptance criteria
- [x] Skizze je Ansicht unter `design/skizzen/ledger-qj7tk/` (Handy 412 px und PC), von Roman freigegeben (2026-12-19), auf Romans Auftrag angepasst am 2026-12-20 (ADR 0117 Nachtrag 2026-12-20): `direkt-depot.html`, `geldmarkt-etf.html`, `position-detail.html`, `neues-papier.html` (vorher `position-umhaengen.html`). [human-eye]
- [ ] `npm run skizze:vergleich -- ledger-qj7tk` endet mit Exit 0, Abweichungen nur die genannten. Die vier Zustände baut der Worker in `design/skizzen/ledger-qj7tk/vergleich.mjs` (Vorlage `stateNamed("kassenbuch")`, eigene Depot-Fixtures), nicht in `scripts/layout-states.mjs`: dort ist `MAX_LAYOUT_STATES` (66) erreicht.
- [x] Jedes sichtbare Element der freigegebenen Skizze steht als Kriterium in dieser Task (Abschnitt „Aus der Skizze“).

### Aus der Skizze

Markup 1:1 aus der Skizze (Klassen, Struktur, `data-testid`, Baustein laut `data-ds`, `.claude/rules/skizze-abgleich.md`). Daten in Fixtures erfunden, ISINs und WKN mit Land XX.

**Seitenleiste (jede Seite, ab 1024 px; Rail und Leiste unten unverändert)**
- [ ] Die Gruppe „Konten“ heißt „Budget“. Sie beginnt mit „Alle im Budget“ (Summe nur der Konten im Budget) und zeigt nur Konten im Budget, ein Wertpapierkonto im Budget (Geldmarkt-ETF) steht zwischen den übrigen.
- [ ] Darunter die Gruppe „Vermögen“ mit den Konten außerhalb des Budgets (Direkt-Depot). Ihr Kopf `sidebar-account-group` (`neu: Navigation.sidebarGroupHead`) trägt rechts die Summe der Gruppe in Mono 12 px `tabular-nums` ohne Großschrift; der Kopf selbst wie „Konten“ heute (Mono 11 px, Großschrift, `tracking-[0.14em]`, `text-text-muted`). Die Gruppe „Budget“ hat keine Summe im Kopf.
- [ ] Ein Wertpapierkonto zeigt unter dem Namen in `text-attention` 11 px (`sidebar-account-hint`) „neues Papier“, solange eine Position „neu“ ist (nur im Auffangkonto, in der Skizze beim Direkt-Depot), sonst „nicht zugeordnet“, solange ein Kauf oder Verkauf nicht zugeordnet ist (nur im Budget, ohne eigene Ansicht); Zeile dann `min-h-[34px] py-1.5` wie heute bei „weicht ab“.
- [ ] Die Kontenwahl am Handy (Sheet hinter `ledger-account-field`) trennt genauso in „Budget“ und „Vermögen“.

**Kopf und Bankvergleich**
- [ ] Kopf wie heute: „Kassenbuch“, Zeile am PC „<Konto> · <Stand> · Bewertet am <Datum> · Abgerufen <Zeit>“ (`ledger-header-line`, `ledger-header-balance`), am Handy nur „Abgerufen <Zeit>“ (`ledger-header-handy`); Knöpfe „Abrufen“ und „Buchung“ wie heute. Kein „n durchgehen“ auf dem Tab „Positionen“.
- [ ] Ist auf einem Konto im Budget ein Kauf oder Verkauf nicht zugeordnet: `Card.bankDeviation` (`ledger-bank-deviation`) mit „Weicht um <Betrag mit Vorzeichen> von der Bank ab“ und drei Zeilen: „Bank, Kurswert <Kurszeit>“, „Stand, bewertet am <Datum>“, „Davon Kursänderung, erwartet“ (Betrag mit Vorzeichen in `text-text-secondary`). Abweichung = Kurswert − Stand − Kursänderung seit der Bewertung. Am PC unter dem Kopf mit `min-w-[340px]`, am Handy unter dem Feld „Konto“ in voller Breite. Zustand ohne eigene Ansicht: das Markup steht in der Skizzenfassung vom 19.12. (`git show 8d0890f4:design/skizzen/ledger-qj7tk/direkt-depot.html`), damals beim Direkt-Depot.
- [ ] Sonst `ledger-valuation-gap` (`neu: Card.valuationGap`): Rand `border-border-subtle`, Kopf „Kurswert heute <Betrag mit Vorzeichen> gegenüber dem Stand“ in `text-text-secondary` 14 px, Zeilen „Kurswert, <Kurszeit>“ und „Stand, bewertet am <Datum>“; dritte Zeile im Budget „Mit der nächsten Bewertung nach „Zu verteilen““ mit Betrag (grün `text-success-soft` bei Plus, `text-error` bei Minus), außerhalb „Nächste Bewertung, ohne Budget-Wirkung“ mit dem Monat in `text-text-secondary`. Gleiche Lage wie `Card.bankDeviation`.

**Tabs, Feld „Konto“, Hinweis**
- [ ] Tab „Positionen“ zwischen „Buchungen“ und „Regeln“ (`ledger-tabs`), nur bei einem Wertpapierkonto.
- [ ] Am Handy `ledger-account-field` (`Input.selectFieldWithAmount`) mit Kontoname und Stand wie heute.
- [ ] Nur bei einem Konto im Budget, Markup wie im Bankvergleich aus der Fassung 8d0890f4: `depot-unassigned-trade` (`neu: Card.unassignedTrade`): Rand `border-attention/20` auf `bg-surface-app`, Radius 10 px; „Kauf oder Verkauf nicht zugeordnet“ in `text-attention` 14 px, darunter der Satz mit Papier, Stückdifferenz und Bewertungsdatum 12 px `text-text-muted`; rechts (am Handy darunter) „Zur Buchung ›“ als `Button.quietAccentText` (`depot-unassigned-trade-jump`), springt zur Buchung im Tab „Buchungen“.

**Positionen ab 1280 px (Tabelle)**
- [ ] `depot-positions` (`Table.wrapper` mit `table-sticky-thead`), Spalten „Position · WKN“, „Stück × Kurs · Zeit“ (176 px), „Wert · Einstand“ (132 px), „Gewinn/Verlust“ (132 px), Köpfe `ListRoles.columnHeader`.
- [ ] Zeile `depot-position-row` (`neu: Table.calmRowTwoLine`, 56 px, sonst wie `Table.calmRow`) mit je zwei Zeilen: Name 14 px `font-medium` mit Ellipse und `title`, darunter WKN Mono 12 px gedämpft; „<Stück> × <Kurs>“ Mono 14 px, darunter Kurszeit 12 px; Wert Mono 14 px `font-medium`, darunter Einstand 12 px gedämpft; Gewinn/Verlust mit Vorzeichen und darunter Prozent mit einer Nachkommastelle, beide grün (`text-success-soft`) bei Plus, `text-error` bei Minus, `text-text-secondary` bei 0.
- [ ] Gewählte Zeile wie im Kassenbuch: `bg-surface-hover` und `aria-selected="true"`.
- [ ] Fuß `depot-positions-total`: „Summe“ mit „<n> Positionen“ (bzw. „1 Position“) gedämpft, Summe Wert und Einstand, Gewinn/Verlust gesamt mit Prozent.

**Positionen unter 1280 px (Liste, Handy und PC neben dem Panel)**
- [ ] `depot-positions-list` in einer Karte (Radius `rounded-xl`, Rand `border-border-subtle`); je Position `depot-position-row` mit den Klassen der Handy-Zeile des Kassenbuchs (`ListRoles.mobileRowPadding`) und drei Zeilen: Name und Wert; „<Stück> × <Kurs> · <Kurszeit>“ und Gewinn/Verlust; „WKN <wkn> · Einstand <Betrag>“ und Prozent. Fuß `depot-positions-total` auf `bg-surface-elevated` mit Summe, Einstand und Gewinn/Verlust mit Prozent.

**Marken**
- [ ] Position mit Marke „neu“: `Badge.warningSmall` „neu“ hinter dem Namen (`depot-position-new`) und gelbe Statuskante links (`ListRoles.statusEdge`), in Tabelle und Liste.
- [ ] Kurs älter als ein Handelstag: Kurszeit mit „, alt“ in `text-attention` mit `title` „Kurs älter als ein Handelstag“ (`depot-price-stale`).

**Panel ohne gewählte Position (ab 1024 px)**
- [ ] Kopf „<Konto> · im Budget“ bzw. „· außerhalb des Budgets“, Stand (`overview-balance`), darunter „Stand der Bewertung vom <Datum>“.
- [ ] Kacheln wie heute „Eingänge im <Monat>“ und „Ausgaben im <Monat>“, dazu zweite Reihe „Einstand“ (`overview-cost`) und „Gewinn/Verlust“ (`overview-gain`, Farbe wie in der Tabelle), alle `Detail.overviewTile`.
- [ ] „Braucht dich“: „Zu prüfen“ und „Ohne Kategorie“ wie heute; bei offenen Punkten „Kauf oder Verkauf“ mit „nicht zugeordnet ›“ (`overview-unassigned-trade`, nur im Budget, Markup aus 8d0890f4) und je neue Position ihr Name mit „neu ›“ (`overview-new-position`, nur im Auffangkonto), beide `Detail.overviewPickRow` in `text-attention`; ohne offene Punkte „Käufe und Verkäufe“ mit „✓ zugeordnet“ (`overview-depot-done`, `Detail.overviewCheckRow`).
- [ ] „Abruf“ mit Bank und Depot-Kürzel „ING, Depot ····<letzte vier>“ und Zeit (`overview-fetch-row`); „<n> gelöschte Buchung zeigen“ wie heute.

**Detail einer Position (Panel ab 1024 px, darunter Sheet)**
- [ ] Ein Klick auf eine Position ohne Marke „neu“ öffnet ihr Detail; auf eine neue Position öffnet er „Neues Papier im Depot“.
- [ ] Panel `ledger-panel-position`: `Detail.backRow` „‹ Übersicht“ und Schließen, `Detail.titleHead` mit dem Namen und „WKN <wkn> · ISIN <isin>“ (WKN und ISIN Mono).
- [ ] Feldzeilen (`Detail.fieldRow`): „Stück“ (`position-field-quantity`), „Kurs“ mit Kurszeit darunter (`position-field-price`), „Wert“ halbfett (`position-field-value`), „Einstand“ mit „<Betrag> je Stück“ (`position-field-cost`), „Gewinn/Verlust“ mit Prozent (`position-field-gain`), „Konto“ mit „Budget-Geld“ bzw. „Vermögen, außerhalb des Budgets“ (`position-field-account`).
- [ ] Am Handy `position-sheet` (`BottomSheet.view`) mit Name und „WKN · ISIN“ im Kopf und denselben Feldzeilen, ohne Knöpfe.

**Neues Papier im Depot (Dialog ab 1024 px, darunter Sheet)**
- [ ] `depot-move-dialog` (`Modal.view`, `max-w-md`) bzw. `depot-move-sheet` (`BottomSheet.view`): Titel „Neues Papier im Depot“, darunter „Ist <Papier> Budget-Geld oder Vermögen?“.
- [ ] Zeilen „WKN“, „Stück × Kurs, <Kurszeit>“, „Wert“; Abschnitt „Was passiert“ mit „Vermögen“ (`depot-assign-consequence-outside`: „Bleibt im Direkt-Depot, außerhalb des Budgets. Im Budget ändert sich nichts.“) und „Neues Budget-Konto“ (`depot-assign-consequence-budget`: „BB legt für das Papier ein eigenes Konto im Budget an, wie ein Tagesgeld, ohne Buchung. Den Kauf setzt du danach als Übertrag auf dieses Konto.“).
- [ ] Feld „Name des Kontos“ (`depot-new-account-name`, `Input.text`), vorbelegt mit dem Namen des Papiers, `enterkeyhint="done"`.
- [ ] Zwei gleich gewichtete Knöpfe `Button.view` `Outline`: „Vermögen“ (`depot-assign-outside`, nimmt die Marke „neu“ weg) und „Neues Budget-Konto“ (`depot-assign-budget`, legt über „Papier einordnen“ das Konto an, ohne Buchung). Am PC im Fuß rechts, am Handy untereinander.

**Hinweis „Kauf oder Verkauf nicht zugeordnet“: Satz und Sprung (Entscheidung Roman 2026-12-21)**
- [ ] Sprung „Zur Buchung ›“ nur, wenn die Lesesicht einen Kauf-Kandidaten liefert (Regel in ledger-be7st): Konto der Buchung wählen, Tab „Buchungen“, Buchung gewählt; sonst kein Knopf, der Satz endet mit „Setze den Kauf als Übertrag auf dieses Konto.“
- [ ] Satz mit Basis-Bewertung wie in der Skizze („<Papier>: <n> Stück mehr als bei der Bewertung am <Datum>. …“, bei einem Verkauf „weniger“). Ohne Basis-Bewertung (frisch eingeordnetes Papier): „<Papier>: <n> Stück, noch nicht bewertet. Setze den Kauf als Übertrag auf dieses Konto, dann bewertet BB den vollen Kurswert.“ Gilt in `depot-unassigned-trade` und sinngemäß in `overview-unassigned-trade`.

**„weicht ab“ bei Wertpapierkonten**
- [ ] Ein Wertpapierkonto zeigt in der Seitenleiste (`sidebarAccountHint`) und in der Übersicht (`overview-deviating-account`) nie „weicht ab“ wegen einer Lücke zwischen Bankstand und Stand; dort stehen nur „neues Papier“ bzw. „nicht zugeordnet“. Grund: Papiere mit Marke „neu“ zählen im Bankstand, nicht in der Bewertung, und zwischen zwei Bewertungen bewegt sich der Kurs. Test in `State.fs`-Ebene (rein) für Auffangkonto mit neuem Papier und Budget-Depot mit Lücke.
- [ ] Hat ein Konto beides (neues Papier und nicht zugeordnet), gewinnt „neues Papier“ (nur Auffangkonto, im Budget nicht möglich; Test nur, wenn der Typ es zulässt).

**Kurs „alt“**
- [ ] „älter als ein Handelstag“ heißt: der Berliner Tag der Kurszeit liegt vor dem letzten Werktag (Mo bis Fr, ohne Feiertage) vor heute. Rein, Zeit als Parameter, Test für Montag mit Kurs vom Freitag (nicht alt) und vom Donnerstag (alt).

**Neue DS-Bausteine (von Roman bei der Freigabe gesehen)**
- [ ] `Navigation.sidebarGroupHead`, `Card.valuationGap`, `Card.unassignedTrade` und `Table.calmRowTwoLine` angelegt, mit den Klassen der Skizze, je im Styleguide-Inventar eingetragen und auf `/styleguide` gezeigt.
- [ ] Browser-Test mit Kennung im Namen: `[flow:papier-einordnen]` (Position „neu“ wählen, „Neues Budget-Konto“, Konto erscheint unter „Budget“), falls `FLOWS` in `scripts/browser-usage.mjs` noch keinen passenden Flow hat, sonst die vorhandene Kennung.
- [ ] Dialog „Neues Papier im Depot“: eine Ablehnung von „Papier einordnen“ steht als Fehlertext im Dialog bzw. Sheet, der bleibt offen; nach Erfolg schließt er, die Ansicht lädt neu („Vermögen“: Marke „neu“ weg; „Neues Budget-Konto“: Konto steht unter „Budget“).
- [ ] README ledger nachgezogen: kein „angezeigt erst mit ledger-qj7tk“ mehr; Depot-Ansicht, Hinweis und Sprung beschrieben.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Grundlage: ADR 0117 (Depots als Wertpapierkonten), Spike `ledger-d3p7v`. Keine echten Bestände, ISINs, Depotnummern oder Beträge in Code, Tests, Fixtures oder Doku (Repo öffentlich).

Verfeinert 2026-12-20 gegen `main` (728ae694): nach dem YNAB-Rückbau geprüft. Die Skizze enthält keine entfernten
Elemente („wartet auf YNAB“, „Erneut senden“); die Test-Ids für Kopf, Bankvergleich, Feld „Konto“, Tabs und Panel aus
„Aus der Skizze“ (`ledger-header-line`, `ledger-header-balance`, `ledger-header-handy`, `ledger-bank-deviation`,
`ledger-account-field`, `ledger-tabs`, `overview-balance`, `overview-fetch-row`, `sidebar-account-hint`) stehen in
`src/Client`. `MAX_LAYOUT_STATES` ist weiter 66, `design/skizzen/ledger-qj7tk/vergleich.mjs` liegt als Platzhalter
bereit. Bauen erst nach `ledger-zjh7n`, `banking-import-rrvwj` und `ledger-nwd34`.

Angepasst 2026-12-20 abends (Entscheidung Roman, ADR 0117 Nachtrag 2026-12-20: kein Umhängen, kein Übertrag über die
Budget-Grenze): Skizze geändert. Direkt-Depot mit `ledger-valuation-gap` (Variante außerhalb) statt
`ledger-bank-deviation`, ohne `depot-unassigned-trade` und ohne `overview-unassigned-trade`; Hinweis in der Seitenleiste
„neues Papier“; Positionsdetail ohne Knopfzeile (`position-actions`, `position-assign` samt Hinweis, auch im Sheet);
Dialog mit neuem Satz zu „Neues Budget-Konto“; Ansicht `position-umhaengen` heißt jetzt `neues-papier` (auch in
`vergleich.mjs`, Zustand `kassenbuch-depot-neues-papier`). `Card.bankDeviation` für ein Depot-Konto, `Card.unassignedTrade`
und `overview-unassigned-trade` gelten nur noch im Budget (etwa ein Sparplan-Kauf auf dem Geldmarkt-ETF, der noch nicht
als Übertrag gesetzt ist) und haben keine eigene Ansicht; Markup aus 8d0890f4.

Verfeinert 2026-12-21 abends gegen `main` (e45b8653), nach ledger-nwd34: alle Abhängigkeiten erledigt. Auf dem Server
fehlte die ganze Leseseite (kein Endpoint für Positionen und für „Papier einordnen“), dafür der Abschnitt „Lesesicht und
Endpoints“, abgetrennt als ledger-be7st (Lesesicht und Endpoints der Depot-Ansicht). Entscheidungen Roman: „Zur Buchung ›“ nur bei genau einem Kauf-Kandidaten (Toleranz 2 %), sonst kein Knopf;
Satz ohne Basis „noch nicht bewertet“. Gefunden am Code: `deviatingAccountIds` (`src/Client/Components/Ledger/State.fs`)
macht heute jedes Depot-Konto mit Lücke zu „weicht ab“, das Auffangkonto also dauerhaft, solange ein Papier „neu“ ist.
Der Bankvergleich selbst (`Card.bankDeviation` im Kopf) zeigt bei Wertpapierkonten künftig `Card.valuationGap` bzw. bei
nicht zugeordnetem Kauf die Abweichung abzüglich Kursänderung, wie oben.

Server-Seite fertig mit ledger-be7st (43d484bc, Review-Fixes 76aaccfe und d8419207): `LedgerApi.getDepotAccountView`
(Typ `DepotAccountView` in `src/Shared/Domain.fs`; `TotalValue`, `TotalCost`, `TotalGain` sind `option`, fehlen bei
gemischten Währungen) und `LedgerApi.classifySecurity` (`SecurityClassificationInput` mit `ClassifyAsWealth` oder
`ClassifyIntoNewAccount`, Ablehnung als `string list`). Die Sicht liefert auch `PriceChangeSinceValuation` für die Zeile
„Davon Kursänderung, erwartet“, `DepotId` für „Papier einordnen“, `CostPrice` je Position für „<Betrag> je Stück“ und
beim Befund den Kauf-Kandidaten (Buchung und Konto) für „Zur Buchung ›“. Die Endpoints haben noch keinen Client-Aufrufer:
die Fixtures in `scripts/*.test.mjs` brauchen für die Depot-Zustände eigene Antworten.
