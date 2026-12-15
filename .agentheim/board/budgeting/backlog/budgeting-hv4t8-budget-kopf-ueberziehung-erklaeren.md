---
id: budgeting-hv4t8
title: Budget-Kopf nach der Prüfliste vom 15.12., Überziehung mit Grund und nächstem Schritt statt grauer Zeilen, „Verteilen“ gedämpfter, Historie und Monatserster am PC beschriftet
status: backlog
type: feature
context: budgeting
created: 2026-12-15
completed:
depends_on: [design-system-001-styleguide]
blocks: []
tags: [budget, frontend, skizze, kopf, ueberziehung, zu-verteilen, monatserster]
related_adrs: [0087, 0107]
related_research: []
prior_art: [budgeting-v7r2k, budgeting-xq9zb, budgeting-px4n7, budgeting-me13q]
---

## Why
Roman hat am 2026-12-15 in der Prüfliste drei Punkte zum Kopf der Budget-Seite als Problem markiert:

1. **Zeilen zur Überziehung** (`v7r2k-zeilen`, budgeting-v7r2k): „ynab x gibt es nicht mehr. aber das sieht nicht schön
   aus und man versteht auch nicht warum überzogen und was die handlungsanweisung ist. das muss anders sein.“
2. **Beschriftung** (`t14b-kategorien-knopf`, budgeting-px4n7): „dann sollte auf dem PC auch bei historie und
   Monatserster daneben stehen, sonst sind nur die Kategorien ausgeschrieben“
3. **„Verteilen“** (`t14d-budget-kopf`, budgeting-xq9zb): „ich würde den button etwas dämpfen“

Alle drei betreffen dieselbe Zeile und teilen sich den Platz, deshalb eine Task und eine Skizze.

## What
**Überziehung.** Statt „215,91 € überzogen, geht im Januar ab“ sagt der Kopf, woher die Überziehung kommt und was zu
tun ist. Form und Wortlaut legt die Skizze fest, Roman gibt sie frei. Was sie lösen muss:
- Der Betrag hat zwei mögliche Ursachen mit verschiedenem nächsten Schritt: überzogene Kategorien (Geld hineingeben) und
  Buchungen ohne Kategorie (Kategorie setzen). Im Fall vom 15.12. waren es −63,00 € und −152,91 €.
- Ausgeblendete und gelöschte Kategorien zählen ebenfalls in die Summe, stehen aber nicht in der Liste.
- Im Folgemonat (und nach dem Ersten im laufenden) ist der Abzug aus dem Vormonat schon geschehen. Dort ist zu klären,
  ob es einen Schritt gibt oder nur eine Erklärung.
- Im Januar, vom Dezember aus gesehen, gelten dieselben Beträge wie heute. Die Rechnung aus budgeting-v7r2k bleibt.

**Beschriftung.** Am PC stehen Historie und Monatserster mit Symbol und Text wie „Kategorien“, am Handy bleibt es bei den
Symbolen.

**„Verteilen“.** Der Knopf im grünen Block wird gedämpfter als die heutige volle Füllung. Die Stufe zeigt die Skizze.

## Acceptance criteria
- [ ] Skizze für PC und Handy (412 px) von Roman freigegeben: laufender Monat mit beiden Ursachen, nur mit überzogenen
      Kategorien, nur mit Buchungen ohne Kategorie, Folgemonat mit Abzug aus dem Vormonat, ohne Überziehung. Danach wird
      jedes sichtbare Element der Skizze hier ein Kriterium.
- [ ] Die Anzeige im laufenden Monat nennt je Ursache den Betrag und führt mit einem Klick zum passenden Schritt
      (überzogene Kategorien, Buchungen ohne Kategorie). Reine Funktion mit Test je Fall unter .NET.
- [ ] Die Teilbeträge ergeben zusammen die Überziehung aus `MonthOverspent`, auch mit ausgeblendeten oder gelöschten
      Kategorien im Minus.
- [ ] „Historie“ und „Monatserster“ stehen ab `md` als Text neben dem Symbol, das `aria-label` enthält den sichtbaren
      Text. Am Handy bleiben es Symbolknöpfe mit 48 px.
- [ ] Bei 1024 px stehen Monat, Block mit fünfstelligem Betrag und die drei beschrifteten Knöpfe in einer Zeile, oder die
      Skizze legt fest, was bei dieser Breite weicht.
- [ ] „Verteilen“ ist gedämpfter als `Button.SuccessFill` heute, Kontrast der Schrift mindestens 4,5:1, Werte aus dem
      Token-Layer.
- [ ] Styleguide (Ausnahme „Verteilen“, Budget-Kopf) und README budgeting (**Offene Überziehung**) sind nachgezogen,
      `npm run check:readme-delta` endet mit Exit 0.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`, `npm run test:sweeps` ist grün.
- [ ] Man versteht ohne Vorwissen, warum etwas überzogen ist und was zu tun ist. [human-eye]

## Notes
**Noch nicht bereit:** Die Skizze wartet auf Romans Freigabe: https://claude.ai/artifact/DcQy5QPTvgFrDMFLyst8mk
(Boards PC und Handy mit Tweaks Fall, Monat, Form, Verteilen; dazu „BB heute“ zum Vergleich. Offene Fragen stehen auf
der orangen Notiz im Canvas.)

Stand im Code (2026-12-15):
- Zeilen: `toBeBudgetedNotes` in `src/Client/Components/Budget/Month.fs`, gezeigt von `assignFigure` in `MonthView.fs`.
- „YNAB: x“ (`ynabToBeBudgetedHint`) erscheint ohne YNAB-Ziel nicht mehr. Der Code dazu fällt mit dem Rückbau von YNAB
  weg, nicht hier.
- Der Server liefert nur die Summen `MonthOverspent` und `PreviousMonthOverspent`. Der Client kann sie nicht aufteilen,
  weil „Uncategorized“, ausgeblendete und gelöschte Kategorien im `BudgetMonth` fehlen. Es braucht also ein neues Feld
  in `src/Shared/Budgeting.fs`, optional, mit den Playwright-Fixtures im selben Schritt.
- Vorhandene Wege: „Überzogene decken“ in der Zeile Monatserster, die überzogenen Kategorien in „Braucht dich“
  (`PanelOverview.needsYou`, nur am PC ohne Auswahl) und der Chip „Ohne Kategorie“ im Kassenbuch. Die Skizze soll sie
  nutzen und keinen vierten Ort mit derselben Aufgabe schaffen.
- Beschriftung: `Button.ghostIconLabelFromMd` gibt es schon. `monthStartButton` braucht dazu `aria-expanded` und bleibt
  im vergangenen Monat unsichtbar statt weg.
- „Verteilen“: `Button.figureAction` nutzt `SuccessFill`.
- Die Höhe des festen Kopfs am PC hat Roman mit ok bestätigt (`v7r2k-sticky`).
