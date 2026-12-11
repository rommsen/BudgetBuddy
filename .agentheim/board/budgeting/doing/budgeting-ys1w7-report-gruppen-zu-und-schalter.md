---
id: budgeting-ys1w7
title: Report „Einnahmen und Ausgaben“ startet am PC wie am Handy (Einnahmen und Gruppen zu), dazu ein Schalter im Kopf, der alle Gruppen auf- oder zuklappt
status: doing
type: feature
context: budgeting
created: 2026-12-11
completed:
depends_on: []
blocks: []
tags: [report, klappen, etappe-4]
related_adrs: []
related_research: []
prior_art: [budgeting-jjy6p, budgeting-rp097]
---

## Why
Roman (2026-12-11): Am PC ist beim Start des Reports alles offen, die Tabelle wird lang und die Gruppen (Alltag und
Wohnen, Lebensqualität usw.) verdecken den Überblick. Am Handy gefällt ihm der Start mit zugeklappten Gruppen. Er will
das auf beiden Geräten, dazu einen Schalter, der alle Gruppen auf einmal auf- oder zuklappt. Die zwei Abschnitte
(Einnahmen, Ausgaben) klappt er selbst, das sind nur zwei Tipps.

## What
Heute (`src/Client/Components/Reports/Types.fs`, `openByDefault`): am PC alles offen, am Handy nur der Abschnitt
„Ausgaben“. Neu gilt der Stand des Handys auf beiden Geräten. Dazu kommt im Kopf des Reports ein Schalter für alle
Gruppen unter „Ausgaben“, am PC und am Handy.

Entschieden mit Roman (2026-12-11):
- Am PC wie am Handy: „Einnahmen“ zu, „Ausgaben“ offen, jede Gruppe zu (eine Zeile mit Summe).
- Der Schalter steht auf PC und Handy und wirkt nur auf die Gruppen, nicht auf die Abschnitte.

Vom Conductor festgelegt (Punkt für die Prüfliste nach (b)):
- Form: leiser Textknopf im Kopf (`Button.quietText`, am Handy 48 px Trefferfläche), Text nach Stand:
  „Alle Gruppen aufklappen“, solange mindestens eine Gruppe zu ist, sonst „Alle Gruppen zuklappen“. Lage im Kopf neben
  oder unter Zeitraum und Kategorienfilter, so dass er am Handy bei 412 px nicht umbricht. Passt keine bestehende
  DS-Form, wird es eine Variante in `DesignSystem/Report.fs` mit Eintrag im Styleguide.
- „Aufklappen“ bei zugeklapptem Abschnitt „Ausgaben“ öffnet auch den Abschnitt, sonst hätte der Knopf keine sichtbare
  Wirkung. „Zuklappen“ lässt den Abschnitt offen.
- Der Stand des Schalters gilt für jede Gruppe, auch für Gruppen, die erst nach einem Wechsel von Zeitraum oder Filter
  erscheinen. Ein Tipp auf eine einzelne Gruppe danach kehrt nur diese um. Wie heute gilt das Klappen, solange die
  Seite offen ist (nichts wird gespeichert).

## Acceptance criteria
- [ ] Beim Betreten der Seite ist am PC (ab `md`) und am Handy „Einnahmen“ zu (Kopfzeile mit Summe), „Ausgaben“ offen
      und jede Gruppe zu (Zeile mit Summe, keine Kategoriezeilen darunter). Unit-Test auf `openByDefault`/`tableRows`
      für beide Werte von `desktop`.
- [ ] Im Kopf steht auf PC und Handy der Knopf „Alle Gruppen aufklappen“; ein Druck öffnet jede Gruppe (und den
      Abschnitt „Ausgaben“, falls er zu war), danach heißt er „Alle Gruppen zuklappen“ und ein Druck schließt jede
      Gruppe, der Abschnitt bleibt offen. Browser-Test `[flow:report-gruppen]`.
- [ ] Sind alle Gruppen einzeln aufgeklappt, heißt der Knopf „Alle Gruppen zuklappen“; ist danach eine einzeln
      zugeklappt, wieder „Alle Gruppen aufklappen“. Unit-Test.
- [ ] Nach „Alle Gruppen aufklappen“ und einem Wechsel des Zeitraums, der eine weitere Gruppe bringt, ist auch diese
      offen. Unit-Test.
- [ ] Der Knopf ist per Tastatur erreichbar, trägt `aria-expanded` passend zum Stand (oder einen Namen, der den Stand
      sagt) und hat am Handy 48 px Trefferfläche. Browser-Test `[tastatur]` oder im Flow-Test.
- [ ] Bestehende Tests und Zustände, die am PC offene Gruppen annehmen, sind nachgezogen: `scripts/reports.test.mjs`,
      der Zustand „reports“ in `scripts/layout-states.mjs` (klickt heute „Freizeit“), `scripts/key-invariants.test.mjs`
      falls betroffen. Gate `VERIFY: PASS`, `npm run test:sweeps` grün.
- [ ] README budgeting: der Satz „Am PC sind beim Start alle Abschnitte und Gruppen offen, am Handy nur „Ausgaben“ …“
      beschreibt den neuen Start und den Schalter. Styleguide-Zeile **Report** nennt den Schalter.
- [ ] Bei 412 px und am PC bricht der Kopf mit dem Knopf nicht unschön um und der Knopf wirkt neben Zeitraum und
      Kategorien nicht laut. [human-eye]

## Notes
- Keine Skizze; Form des Knopfs vom Conductor gesetzt, deshalb Punkt (b) in der Prüfliste nach dem Lauf.
- Heutiges Modell: `Toggled: Set<Fold>` kehrt den Startstand um. Für den Schalter braucht es einen Stand „alle Gruppen
  auf/zu“ plus Abweichungen je Gruppe; wie, entscheidet der Worker. Kein Server, kein Shared-Typ betroffen.
- Kein Pflichtfeld in `src/Shared/`, also keine Fixture-Falle mit Fable.Remoting.
