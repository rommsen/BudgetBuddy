---
id: budgeting-wht0m
title: "Erwartete Einnahme: Kindergeld einmal hinterlegen, ein davon gedecktes Minus in Zu verteilen ist gelb statt rot"
status: backlog
type: feature
context: budgeting
created: 2027-01-01
completed:
depends_on: [design-system-001-styleguide]
blocks: []
tags: [budget, zu-verteilen, uebersicht, buddy, erwartete-einnahme]
related_adrs: [0063, 0075, 0083, 0087, 0107]
related_research: [ynab-funktionen-katalog-2026-12-11]
prior_art: [budgeting-q8m4z, budgeting-xzcnk, design-system-de2yr]
---

## Why
Am Ersten verteilt Roman bewusst mehr, als da ist, weil das Kindergeld sicher Mitte des Monats kommt. BB zeigt das wie einen
echten Fehlbetrag: Buddy ist rot, „Zu tun“ meldet „Zu verteilen ist im Minus“ und bietet „Ausgleichen“ an. Ein Rot, das keines
ist, nimmt dem echten Rot die Bedeutung. Geplante Buchungen wie in YNAB will Roman nicht: Die echte Buchung kommt über den
Abruf und wäre dann doppelt da.

## What
Roman hinterlegt einmal: Name, Betrag, „kommt bis zum <Tag>“ und den Zahlungsempfänger, an dem BB die Buchung erkennt. Das gilt
jeden Monat, bis er es beendet. Es ist eine Ankündigung und keine Buchung.

- **Zu verteilen bleibt, wie es ist.** Betrag, Vortrag, Kette und Historie ändern sich nicht, nur das Urteil über das Minus.
- **Offen** ist die Einnahme im laufenden Monat, solange ihr Tag nicht vorbei ist und keine Buchung des Empfängers in diesem
  Monat da ist.
- **Eingelöst** ist sie mit der Buchung, auch wenn deren Betrag abweicht. Im nächsten Monat ist sie wieder offen.
- **Verstrichen** ist sie nach ihrem Tag ohne Buchung. Dann zählt sie nicht mehr, und alles ist wieder rot.

Stand des Gesprächs vom 2027-01-01: Roman hat nur diese eine Einnahme, das Kindergeld. Das Gehalt ist für den nächsten Monat
gedacht und gehört nie hierher, es würde jedes Minus decken (dafür ledger-j9a13, „Zählt ab“). Auslagen gehören auch nicht
hierher, weil ihr Termin offen ist.

## Acceptance criteria
- [ ] Eine erwartete Einnahme lässt sich anlegen, ändern und beenden: Name, Betrag über 0, Tag 1 bis 31 (im kürzeren Monat gilt der
      letzte Tag), Zahlungsempfänger. Die API-Grenze meldet alle Fehler zugleich.
- [ ] Zu verteilen, Vortrag und Historie sind mit und ohne erwartete Einnahme gleich.
- [ ] Deckt die offene Einnahme das Minus (Zu verteilen plus Überziehung plus offene Einnahme mindestens 0), ist der Budgetstatus des
      laufenden Monats gelb, Buddy also auch.
- [ ] Deckt sie es nur zum Teil, bleibt der Status rot, und „Zu tun“ nennt den Rest, der nach der Einnahme noch fehlt.
- [ ] Solange sie das Minus deckt, steht in „Zu tun“ statt des roten Eintrags ein gelber mit Name und Tag („Kindergeld kommt bis zum
      20.“), ohne den Knopf „Ausgleichen“.
- [ ] Ist der Tag ohne Buchung vorbei (Europe/Berlin), sind Status und „Zu tun“ wie ohne erwartete Einnahme. Am Tag selbst zählt
      sie noch.
- [ ] Die Buchung löst sie beim Abruf ein, auch bei abweichendem Betrag. Danach zählt die Einnahme in diesem Monat nicht mehr zusätzlich.
- [ ] Ist die Buchung da, aber noch ohne Kategorie, wird ein bis dahin gedecktes Minus nicht kurz rot (sie zählt erst mit „Zu
      verteilen“ als Kategorie als Zufluss).
- [ ] Andere Monate als der laufende bleiben unverändert.

## Notes
**Beim Verfeinern klären**
- Ereignis oder Zustand (ADR 0083)? Die Hinterlegung ist eine Einstellung, das Einlösen folgt aus dem Kassenbuch und muss
  vielleicht gar nicht gespeichert werden.
- Wo wird sie gepflegt: Einstellungen oder Budget-Seite am Block Zu verteilen? Braucht eine Skizze.
- Was zeigt der Block Zu verteilen im Kopf der Budget-Seite, heute rot mit „Ausgleichen ›“? Vorschlag: gelb mit demselben Satz,
  der Weg zu „Minus ausgleichen“ bleibt dort erreichbar.
- Erkennung: Empfänger genau oder als Teil des Namens? Die Regeln aus `categorization` haben schon ein Muster dafür.
- Eine einzige Einnahme oder eine Liste? Gebraucht wird heute eine.

**Fundstellen (Stand a9b9ca23)**
- Status: `budgetStatus` in `src/Client/Components/Budget/Status.fs`, Gesicht in `src/Client/BudgetFace.fs`.
- „Zu tun“: `todos` und `TodoBalance` in `src/Client/Components/Overview/Types.fs`.
- Kopf der Budget-Seite: `src/Client/Components/Budget/MonthView.fs`.
- Zufluss im Monat: `inputsOfBbMonthFor` und `stepMonth` in `src/Server/Budgeting/Domain.fs`.

Das Repo ist öffentlich: keine echten Beträge in Tests, Skizze und Doku.
