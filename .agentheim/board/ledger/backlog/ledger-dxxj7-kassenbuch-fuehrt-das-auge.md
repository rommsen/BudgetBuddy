---
id: ledger-dxxj7
title: Kassenbuch Rückweg aus dem Detail („‹ Übersicht“, zweiter Klick wählt ab), kurze Tastenleiste mit „Alle Kürzel“, Gesamtvergleich mit der Skizze
status: backlog
type: feature
context: ledger
created: 2026-12-14
completed:
depends_on: [design-system-001-styleguide, design-system-y63wj, ledger-gssdy, ledger-rd7gb]
blocks: []
tags: [kassenbuch, frontend, skizze, panel, tastatur]
related_adrs: [0049, 0087, 0096]
related_research: []
prior_art: [ledger-cnaz3, ledger-zfj78, ledger-q1hw2, budgeting-m1bce]
---

## Why
Roman am 14.12.2026 im Vergleich mit YNAB: Aus einer gewählten Buchung führt am PC kein sichtbarer Weg zurück zur
Übersicht, nur das ✕ und Esc. Die Tastenleiste unten listet acht Einträge und bricht neben dem Panel mehrzeilig um.

Teil C von dreien. Teil A ist ledger-gssdy (Eingänge grün, Chips, Handy-Zeile), Teil B ist ledger-rd7gb
(Übersicht im Panel). Dieser Teil schließt mit dem Vergleich aller Kassenbuch-Ansichten mit der Skizze.

## What
Vorlage ist die Skizze https://claude.ai/artifact/DTvgbWCXBrZ6ArsLUD1hQ5, Ansichten „Kassenbuch am PC, nichts
gewählt“ (`KassenbuchPc.dc.html`), „Kassenbuch am PC, Buchung gewählt“ (`KassenbuchPcDetail.dc.html`) und
„Kassenbuch am Handy“ (`KassenbuchHandy.dc.html`), freigegeben von Roman am 14.12.2026.

Von Roman entschieden (14.12.2026):
- **Rückweg aus dem Detail**: oben im Panel ein Knopf „‹ Übersicht“, daneben weiter ✕; Esc wie heute; ein zweiter
  Klick auf die gewählte Zeile wählt sie ab.
- **Tastenleiste**: eine Zeile mit den wichtigsten Kürzeln, rechts „Alle Kürzel“ mit Chevron, das die übrigen
  aufklappt.

### Stand im Code (14.12.2026)
- Schließen: ✕ schickt `detailCloseStep` (`src/Client/Components/Ledger/State.fs` um Zeile 1788: erst
  Payee-Auswahl, Betrag, Memo, Split-Editor, dann `CloseDetail`), Esc geht über `EscapePressed`. `Client.State`
  wertet `CloseDetail` und `EscapePressed` als Schließen durch den Nutzer (`closedByUser`, `src/Client/State.fs` um
  985) und verlässt die Route `#/ledger/entry/<id>` (`entryRouteExit` um 266: zurück ins Budget, wenn man aus dem
  Kategorie-Detail kam, sonst zur Liste).
- Klick auf eine Zeile am PC: `rowClickMsg` (`View.fs` um 543): Strg/Cmd `ClickRowWithModifier ToggleRow`, Umschalt
  `RangeToRow`, sonst `OpenDetail`. `OpenDetail` im `update` (State.fs um 2518): im Auswahl-Modus nichts, bei
  laufender Auswahl nur die Fokuszeile, sonst `showDetail`. Enter auf der Fokuszeile ist `OpenFocusedDetail`.
- Kopf des Details im Panel: `Detail.titleHead` (Payee, „<Tag> · <Konto>“, rechts ✕ 44 px).
- Tastenleiste: `keyboardHintItems` (`View.fs` um 2567), acht Einträge: „↑ ↓ J K bewegen“, „Enter Detail“, „G
  geprüft“, „⇧+G ungeprüft“, „L Lena fragen“, „Leertaste oder ⇧+↓ auswählen“, „/ suchen, Pfeile wirken auch
  dort“, „Esc schließen“; gerendert von `keyboardHint` fest am unteren Rand von der Navigation bis zum Panel,
  gemessen über `MeasuredBottomBar`, nur ohne Auswahl (`keyboardHintVisible`, `desktopBarFor`). Belegt sind die
  Tasten in `ledgerOwnKey` und `keyCommandFor` (`Types.fs` um 3638).

### Rückweg
- Im Detail-Panel des Tabs „Buchungen“ steht über dem Payee die Zeile `Detail.backRow` aus design-system-y63wj
  mit der Beschriftung „Übersicht“ („‹ Übersicht“ links, ✕ rechts). Darunter Payee und „<Tag> · <Konto>“ wie heute,
  ohne zweites ✕. Nicht im Sheet, nicht im Durchgehen, nicht in „Neue Buchung“, in der Zusammenfassung der Auswahl
  oder im Regel-Formular.
- „‹ Übersicht“ schickt dasselbe wie ✕ (`detailCloseStep`), auch für die Route.
- Ein Klick ohne Taste auf die Zeile, deren Detail im Panel offen ist, schickt ebenfalls `detailCloseStep`; eine
  andere Zeile öffnet wie heute ihr Detail.
- Keine Kollision: Strg/Cmd und Umschalt bleiben Auswahl. Bei laufender Auswahl setzt ein Klick wie heute nur die
  Fokuszeile. Enter (`OpenFocusedDetail`) öffnet weiter nur, geschlossen wird per Tastatur mit Esc. Am Handy und in
  der Kompaktliste mit Sheet deckt das Sheet die Zeile, dort ändert sich nichts.

### Tastenleiste
- Kurze Zeile (immer): „↑ ↓ J K bewegen“, „Enter Detail“, „G geprüft“, „L Lena fragen“, „Leertaste auswählen“,
  „/ suchen“, rechts der Knopf „Alle Kürzel ▾“.
- „Alle Kürzel“ klappt in derselben Leiste eine zweite Zeile auf (kein Popover, kein Fokusfang): „⇧+G ungeprüft“,
  „⇧+↑ ⇧+↓ Auswahl erweitern“, „Pfeile wirken auch in der Suche“, „Esc schließen“. Der Knopf zeigt dann „▴“,
  `aria-expanded` sagt den Stand. Höhe misst `MeasuredBottomBar` wie heute, Abstandshalter und Rückmeldungen folgen.
- Der Stand gilt nur für die Sitzung (Feld im Modell, nach dem Neuladen zu). Grund: einfachste Regel, nichts zu
  speichern.

### Gilt weiter und ist in der Skizze nicht gezeichnet
- Inhalt, Ordnung und Aktionen des Details (ledger-zfj78), Bestätigungen am Feld, Prüfstand „geprüft“ in `success`.
- Alle Tasten (`ledgerOwnKey`, `keyCommandFor`, Styleguide §7.8) unverändert, nur die Leiste zeigt sie anders. Esc
  schließt zuerst das Panel, dann die Auswahl (ADR 0096 Punkt 2).
- Mehrfachauswahl samt Leiste bei einer und ab zwei Buchungen (an der Stelle der Tastenleiste), Zusammenfassung im
  Panel.
- Durchgehen mit eigener Tastenleiste (`reviewKeys`) und eigenem Detail-Kopf.
- Kompaktliste ohne Maus ohne Tastenleiste (`listInteractionTraits … FooterHint`).

### Abweichungen von der Skizze (Standard des Conductors, 14.12.2026)
Gesammelt für alle drei Teile; dieser Teil prüft sie im Gesamtvergleich. (c) und (f) baut ledger-gssdy, (e) und (j)
ledger-rd7gb.
- (a) Gewählte Zeile am PC: BB behält `ListRoles.selectedRow` (Akzent 7 % und 2-px-Kante) statt Fläche `bg-hover`
  und 3-px-Kante. Grund: Auswahl-Grammatik aus ledger-cnaz3 (Prototyp Version 17), gilt auf allen Seiten.
  Punkt für Romans Sichtprüfung.
- (b) Tastenleiste: Tasten als Tastenkästchen (`ReviewCard.kbd`) wie heute und wie im Durchgehen statt Mono-Text;
  Lage fest am unteren Rand von der Navigation bis zum Panel wie heute (die Skizze zeichnet sie am Ende der Spalte).
  Grund: gleiche Gestalt wie die Tastenleiste des Durchgehens. Punkt für Romans Sichtprüfung.
- (c) Filter-Chips in der Gestalt von `ChipBar.chipWith` (ledger-gssdy).
- (d) Kopf am PC: „Abrufen“ mit Symbol und „+ Buchung“ mit Plus-Symbol wie heute (ledger-cnaz3). Grund: DS-Knöpfe
  mit Symbol, die Skizze vereinfacht.
- (e) „Abrufen“ am Handy als Symbolknopf (ledger-rd7gb).
- (f) Kategorie am Handy in `text-secondary` (ledger-gssdy).
- (g) ✕ in der Größe von `Detail.backRow` (design-system-y63wj) bzw. 44 px wie heute statt 36 px. Grund: Trefferfläche
  wie das übrige Panel.
- (h) Spaltenkopf am PC 42 px und Memo-Spalte erst ab 1500 px wie heute; bei 1440 px zeigt BB keine Memo-Spalte,
  die Skizze schon. Grund: Notiz der Skizze „Payee, Kategorie und Memo kürzen am PC weiter, das gefüllte Panel
  ändert daran nichts“; die Spaltenstufen neben dem Panel (`visibleColumnsBesidePanel`) bleiben. Punkt für Romans
  Sichtprüfung.
- (i) Name des Knopfs „Alle Kürzel“ für Vorleser „Alle Kürzel zeigen“ statt „Alle Tastenkürzel zeigen“: der sichtbare
  Text muss im Namen stehen.
- (j) Abschnittsköpfe im Panel im Stil von „Konten“ in der Seitenleiste (ledger-rd7gb).

## Acceptance criteria

### Rückweg
- [ ] Das Detail-Panel des Tabs „Buchungen“ zeigt oben `Detail.backRow` mit „Übersicht“, darunter `Detail.titleHead`
      ohne ✕ (oder die Variante, die design-system-y63wj dafür vorsieht). An den anderen genannten Orten bleibt der
      heutige Kopf.
- [ ] „‹ Übersicht“ und ein Klick ohne Taste auf die offene Zeile schicken `detailCloseStep`; nach dem letzten Schritt
      zeigt das Panel die Übersicht aus ledger-rd7gb, die Route `#/ledger/entry/<id>` wird verlassen wie bei ✕.
- [ ] Die Wahl der Nachricht für einen Klick auf eine Zeile ist rein (`rowClickMsg` mit dem offenen Detail und dem
      Schließschritt als Eingabe), getestet unter .NET: offene Zeile ohne Taste schließt, andere Zeile öffnet, Strg/Cmd
      und Umschalt wählen wie heute, bei laufender Auswahl kein Schließen. Ein Test zeigt, dass `OpenFocusedDetail`
      auf der offenen Zeile das Detail offen lässt.

### Tastenleiste
- [ ] Ohne Auswahl zeigt die Leiste die kurze Zeile nach „Tastenleiste“ oben, rechts den Knopf „Alle Kürzel ▾“ (28 px
      hoch, Innenabstand 0 10 px, Radius 6 px, Rand `border`, 12 px `text-secondary`, Name „Alle Kürzel zeigen“,
      `aria-expanded`). Ein Klick klappt die zweite Zeile auf und zu, der Knopf zeigt dann „▴“. Gibt es keinen
      DS-Knopf in dieser Gestalt, wird er eine Variante in `Button.fs` mit Zeile **Button** im Styleguide und Eintrag
      auf `/styleguide`.
- [ ] Die Einträge kommen aus einer reinen Funktion (Stand zu oder offen), getestet unter .NET: zu genau die sechs der
      Skizze in dieser Folge; offen zusätzlich die vier übrigen; jede in `ledgerOwnKey` und `keyCommandFor` belegte
      Taste (↑, ↓, J, K, Enter, G, ⇧+G, L, Leertaste, ⇧+↑, ⇧+↓, /, Esc) steht offen mindestens einmal da (Orakel ist
      diese Liste im Test, nicht `keyboardHintItems`). Das Umschalten ist im Client-`update` getestet.
- [ ] Styleguide §7.8 nennt die kurze Zeile und „Alle Kürzel“.

### Sweep
- [ ] Layout-Sweep ohne neuen Zustand: im Zustand `kassenbuch` markiert `oneRow` bei 1440 px die kurze Tastenleiste
      als eine Zeile; bei 1288 px (Breite aus ledger-rd7gb) darf sie umbrechen, „Alle Kürzel“ bleibt am Ende
      sichtbar. `kassenbuch-detail` zeigt bei 1440 und 1288 px die Zeile mit „‹ Übersicht“. Kommentar mit ledger-dxxj7.
- [ ] Tasten-Sweep (`scripts/key-invariants.test.mjs`) grün; Esc schließt das Detail und das Panel zeigt danach die
      Übersicht. `npm run test:sweeps` grün.

### Gesamtvergleich mit der Skizze
- [ ] Seite neben der Skizze verglichen, Abweichungen nur die genannten: Screenshots von BB bei 1440 × 900 (nichts
      gewählt, eine Buchung gewählt) und 390 × 844 neben den Screenshots der drei Ansichten der Skizze (Pfade gibt der
      Conductor mit), je Ansicht im Outcome mit Pfaden und der Liste der Unterschiede. Jeder Unterschied ist eine der
      Abweichungen (a) bis (j) oder Daten; was keiner zuzuordnen ist, wird behoben oder als Fund gemeldet.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.
- [ ] README des Kontexts über `README_DELTA`, geprüft mit `npm run check:readme-delta -- --bc ledger`:
      **Buchungs-Detail** („‹ Übersicht“, zweiter Klick), **Fokuszeile** und **Kassenbuch am PC** (Tastenleiste kurz
      und „Alle Kürzel“ statt `keyboardHintItems`).

### Sichtprüfung durch Roman (Prüfliste nach dem Bau, Skizze und BB nebeneinander)
- [ ] (a) gewählte Zeile am PC mit BBs Akzent statt Fläche und 3-px-Kante der Skizze (1440 px). [human-eye]
- [ ] (b) Tastenleiste mit Tastenkästchen, fest unten, eingeklappt und aufgeklappt (1440 px und 1288 px). [human-eye]
- [ ] (h) Liste bei 1440 px ohne Memo-Spalte, die Skizze zeigt sie. [human-eye]
- [ ] (e) Abrufen am Handy als Symbol: steht als Punkt in ledger-rd7gb und wird im Gesamtvergleich mit gezeigt.

## Notes
- Skizze: Quelltext unter `/private/tmp/claude-501/s/444968196774/scratchpad/skizze-final/` (kann nach einem
  Neustart weg sein; der Conductor legt die Dateien vor dem work-Lauf neu ab, Artifact
  https://claude.ai/artifact/DTvgbWCXBrZ6ArsLUD1hQ5). Screenshots der Skizze besorgt der Conductor vor dem work-Lauf
  von Roman. Die Skizze kommt nicht ins Repo, sie enthält echte Buchungen: daraus nur Farben, Maße und Texte der
  Oberfläche.
- `Detail.backRow` kommt aus design-system-y63wj; diese Task baut ihn nicht. Fehlt er beim Bauen, geht die Task zurück.
- Läuft nach ledger-gssdy und ledger-rd7gb: alle drei fassen `src/Client/Components/Ledger/View.fs`, den Styleguide
  und den Zustand `kassenbuch` in `scripts/layout-states.mjs` an; mit rd7gb teilt sie `panelContentFor` und das Panel.
- Herkunft: ledger-dxxj7 war am 14.12.2026 die ganze Task „Kassenbuch führt das Auge“; nach dem Refine geteilt in
  ledger-gssdy, ledger-rd7gb und diesen Teil (Entscheidung Roman, abends).
- Nachtrag Conductor, 14.12.2026: Screenshots und Quelltext der Skizze liegen dauerhaft unter
  `~/my_apps/budgetbuddy-dev/skizzen/auge-fuehren/` (`Main.png`, `Handy.png`, `KassenbuchPc.png`,
  `KassenbuchPcDetail.png`, `KassenbuchHandy.png`, je 2x, dazu die `.dc.html`). Das ersetzt frühere Sätze, die
  Screenshots fehlten. Außerhalb des Repos, weil die Skizze echte Buchungen zeigt; nichts davon ins Repo kopieren.
