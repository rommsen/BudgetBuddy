---
id: ledger-j9a13
title: "„Zählt ab“: eine früh gekommene Einnahme wie das Gehalt prüfen und erst ab dem Ersten des nächsten Monats im Budget zählen lassen"
status: backlog
type: feature
context: ledger
created: 2027-01-01
completed:
depends_on: [design-system-001-styleguide]
blocks: []
tags: [kassenbuch, durchgehen, budget, gehalt, zaehlt-ab]
related_adrs: [0013, 0083, 0107]
related_research: []
prior_art: [ledger-at63w]
---

## Why
Romans Gehalt kommt etwa eine Woche vor dem Monatsende und ist für den nächsten Monat gedacht. Damit Zu verteilen im alten Monat
nicht steigt, lässt er die Buchung bis zum Ersten ohne Kategorie und ungeprüft liegen. So steht jeden Monat tagelang eine
Buchung in der Schlange „zu prüfen“. Ordnet er sie am Ersten zu, zählt BB sie nach ihrem Buchungsdatum im alten Monat, der
damit nachträglich nicht mehr so aussieht, wie er ihn abgeschlossen hat.

## What
An einer Buchung auf Zu verteilen gibt es „Zählt ab 1. <nächster Monat>“. Die Buchung ist damit kategorisiert und geprüft.
Buchungsdatum, Kontostand und Abgleich mit der Bank bleiben, nur das Budget rechnet sie im gewählten Monat. Es lässt sich
zurücknehmen und steht in der Historie der Buchung.

## Acceptance criteria
- [ ] Eine Einnahme auf Zu verteilen lässt sich mit einer Handlung auf „zählt ab dem 1. des Folgemonats“ setzen, im Detail und beim
      Durchgehen. Sie ist danach geprüft und steht nicht mehr in „zu prüfen“.
- [ ] Zu verteilen des Monats ihres Buchungsdatums enthält sie nicht, das des Folgemonats enthält sie.
- [ ] Buchungsdatum, Kontostand, Monatssummen des Kontos und die Duplikatprüfung sind unverändert.
- [ ] Setzen und Zurücknehmen stehen in der Historie der Buchung mit Zeitpunkt und Urheber. Nach dem Zurücknehmen zählt sie wieder
      nach Buchungsdatum.
- [ ] Im Kassenbuch ist an der Buchung zu sehen, ab wann sie zählt.
- [ ] Eine Buchung ohne diese Angabe zählt wie bisher, auch jede ältere.

## Notes
**Beim Verfeinern klären**
- Nur Einnahmen auf Zu verteilen oder auch Ausgaben? Gebraucht wird heute das Gehalt.
- Welcher Monat gilt im Report „Einnahmen und Ausgaben“? Heute ist es der Monat des Buchungsdatums. Vorschlag: der Monat, ab dem
  sie zählt, damit Report und Budget dasselbe sagen.
- Nach dem Setzen ist das Geld auf dem Konto, aber in keiner Budget-Zahl des alten Monats. Braucht die Budget-Seite einen Hinweis
  („<Betrag> zählt ab 1. Februar“)?
- Soll BB es beim Gehalt von selbst vorschlagen oder setzen (Regel je Empfänger)?
- Name des Ereignisses und ob Setzen zugleich kategorisiert und prüft oder das drei Ereignisse sind.

**Fundstellen (Stand a9b9ca23)**
- Aktivität je Monat nach Buchungsdatum: `getMonthlyActivityByCategory` und `getPayeeSharesByMonth` in
  `src/Server/Ledger/QueryHandlers.fs`, der Zufluss in `inputsOfBbMonthFor` (`src/Server/Budgeting/Domain.fs`).
- Alle Leser der Aktivität müssen denselben Monat nehmen: Kette, Kategorie-Detail, Reports.
- Berührt die READMEs von `ledger` und `budgeting`.

Herkunft: Brainstorm vom 2027-01-01 mit budgeting-wht0m (erwartete Einnahme). Dort zählt Geld, bevor es da ist, hier ist es da und
zählt noch nicht.
