---
id: design-system-y63wj
title: Gedämpftes Grün als Token und Bausteine für Budget und Kassenbuch (Pille Verfügbar, Knopf in Grün, Rückweg im Panel, Summen-Kachel)
status: backlog
type: feature
context: design-system
created: 2026-12-14
completed:
depends_on: [design-system-001-styleguide]
blocks: [budgeting-c9z7h, budgeting-xq9zb, budgeting-me13q]
tags: [design-system, token, farbe, kontrast, panel, skizze]
related_adrs: [0087, 0049, 0075]
related_research: []
prior_art: [budgeting-jjy6p, budgeting-q8m4z, budgeting-px4n7]
---

## Why
Roman hat am 14.12.2026 eine Skizze freigegeben, nach der Budget-Liste und Kassenbuch das Auge besser führen
(Vergleich mit YNAB). Budget (budgeting-c9z7h, budgeting-xq9zb, budgeting-me13q) und Kassenbuch (ledger-dxxj7)
brauchen dafür dieselben neuen Bausteine: ein gedämpftes Grün für „Geld da“ und Eingänge, die Pille Verfügbar,
einen gefüllten grünen Knopf, die Zeile „Rückweg“ oben im Panel und eine Summen-Kachel für das Panel ohne
Auswahl. Diese Task legt sie einmal im Design-System an, damit die Seiten-Tasks sie nur noch einsetzen.

## What
Vorlage ist die Skizze https://claude.ai/artifact/DTvgbWCXBrZ6ArsLUD1hQ5 (Stufe „gedämpft“), Ansichten „Budget am
PC, nichts gewählt“ (`Main.dc.html`), „Budget am Handy“ (`Handy.dc.html`) und für den Rückweg „Kassenbuch am PC,
Buchung gewählt“ (`KassenbuchPcDetail.dc.html`).

Von Roman entschieden (14.12.2026): Pille „gedämpft“ mit Grün `#78dc90`, getönter Fläche und 1 px Kante; Grau bei 0;
Rot bei Minus. Das Grün ist ein neuer Token neben `success` (Vorbild `attention-soft` neben `attention`). „getönt“
(volles `success`) war zu intensiv, `#9fd8ad` ohne Kante zu verwaschen. Der Knopf „Verteilen“ im Budget ist grün
gefüllt (Ausnahme zur Hauptaktion im Akzent, die Ausnahme schreibt budgeting-xq9zb in §7.14).

Diese Task baut nur Bausteine, Styleguide und `/styleguide`. Keine Seite setzt sie hier ein.

### Stand im Code
- Farbrollen in `@theme` von `src/Client/styles.css`, Klassen in `src/Client/DesignSystem/Tokens.fs`
  (`Colors`, `Backgrounds`, `Borders`). `attention-soft` steht als Vorbild dort, mit Fläche
  `surface-report-outlier` als Hex und eigener Wächter-Klasse `flaecheAusreisser` in
  `scripts/contrast-guard.test.mjs`.
- `Money.available` (Picker, Inspektor, Verschieben) färbt nur Minus rot, positiv `text-primary`; bleibt unverändert.
- `Button` kennt `Primary` (Akzent mit Glow), `Secondary`, `Ghost`, `Danger`, `DangerOutline`, `Outline`,
  `OutlineSelected`. Kein gefülltes Grün.
- `Detail.titleHead`, `sheetHead`, `formHead` haben einen privaten `closeButton` (44 px am PC, 48 px am Handy). Einen
  Rückweg-Knopf gibt es nicht.
- `Stats.view` zeigt die Bezeichnung in Großbuchstaben und springt beim Überfahren (`hover:-translate-y-0.5`); sieht
  anders aus als die Kacheln der Skizze.

## Acceptance criteria
- [ ] **Token:** `--color-success-soft: #78dc90` in `@theme` direkt unter `--color-success`, Kommentar „Grün gedämpft:
      Geld da in der Spalte Verfügbar des Budgets, Eingänge im Kassenbuch (design-system-y63wj)“. Klasse
      `Colors.successSoft` (`text-success-soft`). In `scripts/contrast-guard.test.mjs` in `textRolle` mit Grund; der
      Wächter belegt 4,5:1 gegen jede Fläche.
- [ ] **Pillen-Flächen:** zwei deckende Hex-Tokens, gemischt wie die Skizze auf `bg-card` (Vorbild
      `surface-report-running`): Geld da 11 % `success` auf `bg-card` (nachgerechnet `#192831`), Minus 12 % `error`
      auf `bg-card` (`#2d1831`). Namen etwa `--color-pill-success-fill` und `--color-pill-error-fill`, nicht unter dem
      Präfix `--color-surface-`, weil `text-muted` auf `#192831` unter 4,5:1 fällt. Je eine eigene Klasse im Wächter
      nach dem Vorbild `flaecheAusreisser` („Fläche nur für success-soft“, „Fläche nur für error“) mit je einem Test
      4,5:1 für ihre eine Schriftfarbe (erwartet rund 9:1 und rund 5:1). Der Worker rechnet die Mischwerte nach und
      nennt sie im Outcome.
- [ ] **`Money.availablePill`** (Name frei, im Outcome): Betrag in Mono 600, `tabular-nums`, ohne „+“, mit €, nie
      gekürzt (`whitespace-nowrap`). Größen: PC (ab `md`) 14 px, Innenabstand 3 px oben und unten, 10 px seitlich,
      Radius 12 px; Handy 14 px, 4 px und 10 px, Radius 13 px. Drei Töne aus einer reinen Funktion (etwa
      `availableTone : decimal -> AvailableTone`, über 0, genau 0, unter 0):
      Geld da: Fläche Pillen-Token Grün, Schrift `success-soft`, Kante innen 1 px `success` mit 32 % Deckkraft;
      0: Fläche `surface-elevated`, Schrift `text-muted`, ohne Kante;
      Minus: Fläche Pillen-Token Rot, Schrift `error`, Kante innen 1 px `error` mit 40 % Deckkraft.
      Test unter .NET für `availableTone` an den Grenzen (0,01, 0, -0,01).
- [ ] **Button in Grün:** neue Variante (etwa `Button.Success`): Fläche `success`, Schrift `on-accent` (`bg-app`),
      halbfett, ohne Glow, Hover heller wie `Primary`, Fokusring wie alle. Wächter-Test „Text auf dem Grün
      (on-accent) hat mindestens 4,5:1“ nach dem Vorbild des Akzent-Tests. Doc-Kommentar: einziger Einsatz ist
      „Verteilen“ im Budget.
- [ ] **`Detail.backRow`** (Name frei): `backRow (label: string) (closeLabel: string) (onBack: unit -> unit)`. Eine
      Zeile, Inhalt an den Enden: links ein Knopf mit dem Text „‹ <label>“, 36 px hoch, Innenabstand links 8 px,
      rechts 12 px, Radius 8 px, Rand 1 px `border` (`Borders.default'`), Schrift 13 px (`FontSizes.compact`) im
      Akzent (Navigation, §2), Hover `bg-surface-hover`; rechts ein Knopf mit `Icons.x` in `text-secondary`,
      36 × 36 px, `aria-label` = `closeLabel`, `title` „Schließen“. Beide rufen `onBack`. Am Handy wird der Baustein
      nicht eingesetzt (dort schließt das Sheet), Mindestmaß trotzdem 48 px unter `md` wie die anderen Knöpfe.
- [ ] **`Stats.panelFigure`** (Name frei): `panelFigure (label: string) (value: ReactElement)`. Fläche
      `surface-card`, Rand 1 px `border-subtle`, Radius 10 px, Innenabstand 12 px oben und unten, 14 px seitlich,
      kein Hover. Oben die Bezeichnung 12 px `text-secondary`, normaler Satz (keine Großbuchstaben); 4 px darunter der
      Wert in Mono 600, 17 px (`FontSizes.sheetTitle` oder eine neue Rolle mit Kommentar). Die Farbe des Werts setzt
      der Aufrufer (Budget: Verfügbar nach Vorzeichen).
- [ ] **Styleguide** `standards/frontend/styleguide.md`: §2 Tabelle, Zeile **Grün**: Bedeutung „gelungen:
      Rückmeldung, alles erledigt; Geld da (Pille Verfügbar im Budget, Eingänge im Kassenbuch) in `success-soft` auf
      getönter Fläche; der Knopf „Verteilen“ im Budget gefüllt“, Token-Spalte um `--color-success-soft`,
      `Colors.successSoft` und die Pillen-Flächen ergänzt. Der Absatz **Kontrast** nennt die beiden Pillen-Flächen
      mit ihrer einen Schriftfarbe und den Test für Text auf dem Grün. §5: Zeile **Money** um `availablePill`, **Button**
      um die Variante Grün, **Detail** um `backRow`, **Stats** um `panelFigure`, je mit „wann“ und „wann nicht“
      (Pille nur in der Spalte Verfügbar der Budget-Liste; Picker und Inspektor behalten `Money.available`).
- [ ] **`/styleguide`**: die Pille in allen drei Tönen nebeneinander (PC- und Handy-Größe), der grüne Knopf, `backRow`
      mit „Dezember 2026“ und mit „Übersicht“, `panelFigure` mit neutralem und grünem Wert.
- [ ] **ADR:** der Worker meldet im RESULT einen Nachtrag zu ADR 0087 Punkt 1 (der Conductor schreibt ihn):
      „## Nachtrag 2026-12-14: gedämpftes Grün (design-system-y63wj). Grün heißt zusätzlich „Geld da“: Verfügbar in
      der Budget-Liste und Eingänge im Kassenbuch, in `success-soft` (`#78dc90`) auf getönter Fläche, damit es neben
      Rot und Gelb ruhig bleibt (Skizze vom 14.12.2026, Stufe „gedämpft“). Gefüllt in `success` steht nur der Knopf
      „Verteilen“ im Budget. Eine Farbe, eine Bedeutung gilt weiter: Grün bleibt positiv (gelungen, Geld da), nie
      Warnung oder Deko.“ Den Nachtrag zu ADR 0049 schreiben budgeting-c9z7h (Verfügbar im Budget) und ledger-dxxj7
      (Eingänge).
- [ ] Tests nach der Doktrin: nur `availableTone` unter .NET und die Wächter-Tests in `contrast-guard` (mit der dort
      üblichen Gegenprobe). Keine Browser-Tests, keine Tests für Klassenstrings.
- [ ] Layout-Sweep: kein neuer Zustand. Die Bausteine haben noch keinen Seiten-Einsatz; die Route `/styleguide` ist
      nicht im Sweep. `npm run test:sweeps` muss nicht laufen, wenn kein sichtbarer Seiten-Pfad geändert ist.
- [ ] **Vergleich mit der Skizze für die Bausteine:** der Worker legt einen Screenshot der Bausteine auf
      `/styleguide` neben die Skizzen-Screenshots, die der Conductor bereitstellt (Pille, Knopf „Verteilen“,
      Rückweg aus der Kassenbuch-Ansicht, Kachel im Panel), und nennt im Outcome Pfade und Abweichungen. Erlaubt sind
      nur die unten genannten.
- [ ] `./verify.sh` mit `VERIFY: PASS`.

## Gilt weiter
- `Money.available` mit seiner Farblogik für alle anderen Stellen.
- `success` (`#5be479`) für Rückmeldungen und „✓ erledigt“; `Glows.success` nur an Rückmeldungen.
- Die privaten Schließen-Knöpfe von `titleHead`, `sheetHead`, `formHead` (44 px) bleiben; `backRow` ist ein
  zusätzlicher Baustein.

## Abweichungen von der Skizze (mit Grund)
1. Pillen-Flächen deckend statt durchscheinend (`rgba` der Skizze). Grund: der Kontrast-Wächter prüft nur Hex; auf
   `bg-card` sieht es gleich aus, auf einer überfahrenen oder gewählten Zeile ist die Pille minimal dunkler als die
   Tönung der Skizze.
2. Schließen im Rückweg mit `Icons.x` statt Zeichen „✕“. Grund: gleiche Symbole wie die übrigen Schließen-Knöpfe.

## Notes
- Werte aus der Skizze (Stufe „gedämpft“): Pille Geld da `rgba(91,228,121,.11)`, Schrift `#78dc90`, Kante
  `rgba(91,228,121,.32)`; 0 Fläche `#1a1a36` (`bg-elevated`), Schrift `#8787a5` (`text-muted`); Minus Fläche
  `rgba(253,79,117,.12)`, Schrift `#fd4f75`, Kante `rgba(253,79,117,.4)`. Knopf „Verteilen“ Fläche `#5be479`, Schrift
  `#08081a`. Rückweg: 36 px, Rand `#2a2a4a`, Schrift `#28d6df`, 13 px, ✕ in `#a3a3bd`. Kachel: Fläche `#111128`, Rand
  `#1c1c38`, Radius 10 px, Bezeichnung 12 px `#a3a3bd`, Wert Mono 17 px 600.
- Skizze: Quelltext unter `/private/tmp/claude-501/s/444968196774/scratchpad/skizze-final/` (kann nach einem
  Neustart fehlen; der Conductor legt die Dateien vor dem work-Lauf neu ab). Screenshots gibt es noch nicht, der
  Conductor besorgt sie vor dem work-Lauf. Die Skizze kommt nicht ins Repo, sie enthält echte Buchungen. Keine
  Beträge oder Payees daraus in Code, Tests oder Doku.
- Herkunft: budgeting-me13q (vor der Teilung am 14.12.2026), Schwester ledger-dxxj7.
- Nachtrag Conductor, 14.12.2026: Screenshots und Quelltext der Skizze liegen dauerhaft unter
  `~/my_apps/budgetbuddy-dev/skizzen/auge-fuehren/` (`Main.png`, `Handy.png`, `KassenbuchPc.png`,
  `KassenbuchPcDetail.png`, `KassenbuchHandy.png`, je 2x, dazu die `.dc.html`). Das ersetzt frühere Sätze, die
  Screenshots fehlten. Außerhalb des Repos, weil die Skizze echte Buchungen zeigt; nichts davon ins Repo kopieren.
