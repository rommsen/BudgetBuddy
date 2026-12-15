---
id: budgeting-v7r2k
title: Zu verteilen wie YNAB, eine Überziehung im laufenden Monat geht erst im Folgemonat ab, dazu ein Hinweis unter „Zu verteilen“
status: todo
type: bug
context: budgeting
created: 2026-12-15
completed:
depends_on: []
blocks: []
tags: [budget, zu-verteilen, kette, ueberziehung, uncategorized, ohne-ynab]
related_adrs: [0107]
related_research: [ynab-zu-verteilen-ueber-monatsgrenzen-2026-12-05]
prior_art: [budgeting-mz7gg, budgeting-xq9zb, budgeting-me13q]
---

## Why
Am 15.12. stand „Zu verteilen“ im Dezember auf genau 0, obwohl Geld frei war. Nachgerechnet auf einer Kopie der
Produktion: C(Dez) = 78,70 €, die Überziehungen im Dezember zusammen −215,91 € (eine Buchung ohne Kategorie −152,91 €
und zwei überzogene Kategorien −58 € und −5 €). Der Januar hat keine Zuweisungen und steht bei C(Jan) = −137,21 €.
BB zeigt den Dezember als min(C(Dez), max(0, C(L))) mit L = Januar, also 0. Roman kann im laufenden Monat nichts mehr
zuweisen und sieht das freie Geld nicht, auch nicht, um die Überziehungen damit zu decken.

Ursache: `bbChainEnd` (`src/Server/Budgeting/Domain.fs`) legt das Kettenende auf den Monat nach max(laufender Monat,
letzter Monat mit Eingaben). C(L) enthält damit schon den Abzug der Überziehung des laufenden Monats, und die Deckelung
in `toBeBudgetedByBb` drückt den laufenden Monat auf 0. Das war bewusst so (ADR 0107, Nachtrag Stufe 2, Punkt 6
„Lesart bleibt“, 2026-12-10). YNAB zieht eine Überziehung erst im Folgemonat ab und lässt „Ready to Assign“ des
laufenden Monats stehen. Roman hat am 2026-12-15 entschieden: YNAB-Regel, dazu ein Hinweis (Option 2). Der Nachtrag in
ADR 0107 vom 2026-12-15 löst Punkt 6 ab.

## What
**Regel.** Für die Deckelung früherer Monate zählt der Abzug einer Überziehung aus dem laufenden Monat oder später nicht
mit. Gemeldet(M) = min(C(M), max(0, K)) mit K = C(L) minus die Summe der Überziehungen (inklusive „Uncategorized“) der
Monate ab dem laufenden Monat bis L−1, die C(L) über die Kette abzieht (Überziehungen sind negativ, K ist also größer
oder gleich C(L)). Die Kette C selbst bleibt unverändert: Startwerte, Kontrollsumme, Ein-Schritt- und Ketten-Rücktest
und C(M) jedes Monats rechnen wie heute.

Folgen, die so bleiben sollen:
- Ein Monat mit eigenem C(M) < 0 zeigt sein Minus, auch der Folgemonat (im Fall oben der Januar mit −137,21 €). Das ist
  der Abzug „geht im Januar ab“.
- Eine Zuweisung in einem späteren Monat senkt weiter den Wert früherer Monate (ADR 0107, Probe Punkt 3). Beispiel zum
  Fall oben: Januar weist 50 € zu, C(Jan) = −187,21 €, K = −187,21 + 215,91 = 28,70, der Dezember zeigt 28,70 €.
- Eine Überziehung eines abgeschlossenen Monats (vor dem laufenden) zieht wie heute im Folgemonat ab und deckelt mit.

**Stellen, die den Wert lesen**, alle über `toBeBudgetedByBb` und `monthOfChain`: Budget-Seite und Monatsübersicht
(Panel ohne Auswahl, „Braucht dich“), Block „Zu verteilen“ im Budget-Kopf mit dem Knopf „Verteilen“, Kategorie-Picker
(Zahlen über die Kette), die Befehle ohne YNAB-Ziel (`bbMonthOrStandWith`, `CommandHandlers.OnlyInBb`: Zuweisen,
Ausgleichen, Verschieben, Vorschau, Targets anwenden, Überzogene decken). Der Worker listet jede Aufrufstelle von
`toBeBudgetedByBb`, `monthOfChain` und `ChainEndToBeBudgeted` im Outcome und belegt, dass jede den neuen Wert bekommt.
Der Vergleich mit YNAB (`toBeBudgetedRow` in `Domain.fs`, Ein-Schritt-Rücktest gegen YNABs `to_be_budgeted`) bleibt
bei YNABs gemessener Lesart und wird nicht geändert; das Outcome nennt das.

**Hinweis.** Unter dem Betrag im Block „Zu verteilen“ des laufenden Monats steht eine Zeile, wenn die Summe der
Überziehungen des Monats (Verfügbar unter 0 je zählender Kategorie samt „Uncategorized“) ungleich 0 ist, etwa
„215,91 € überzogen, geht im Januar ab“ (Betrag ohne Vorzeichen, Folgemonat mit Namen). Ohne Überziehung keine Zeile.
Vom Conductor entschieden: nur im laufenden Monat, weil der Abzug eines abgeschlossenen Monats schon im Folgemonat steht
und ein künftiger Monat keine Aktivität hat. Die Summe wird bevorzugt im Client aus den Kategorien des Monats gerechnet
(reine Funktion, Test unter .NET); braucht es doch ein neues Feld in `src/Shared`, werden die Playwright-Fixtures in
`scripts/*.test.mjs` im selben Schritt mitgezogen. Schrift und Farbe aus dem DS (gedämpfter Text wie der heutige Hinweis
„YNAB: x“ an derselben Stelle), keine neue Farbe.

## Acceptance criteria
- [ ] Regressionstest auf der Domain-Ebene, vor dem Fix rot: Anker, laufender Monat mit C = 78,70 €, einer Buchung ohne
      Kategorie −152,91 €, zwei überzogenen Kategorien −58 € und −5 €, Folgemonat ohne Eingaben. Erwartet: der laufende
      Monat meldet 78,70 € (heute 0), der Folgemonat −137,21 €. Kommentar nennt den Bug. Testdaten ohne echte Namen
      (Repo öffentlich).
- [ ] Intakt-Szenario, grün vor und nach dem Fix: Zuweisung von 50 € im Folgemonat im selben Aufbau senkt den laufenden
      Monat auf 28,70 € (vor dem Fix 0, nach dem Fix 28,70; der Test prüft den Wert nach dem Fix und eine Variante ohne
      Überziehung, in der eine Zuweisung im Folgemonat den laufenden Monat schon heute senkt).
- [ ] Intakt-Szenario: Eine Überziehung im Vormonat des laufenden Monats deckelt den laufenden Monat wie heute.
- [ ] Intakt-Szenario: Ein Monat mit eigenem C(M) < 0 meldet weiter C(M).
- [ ] Handler-Test: `bbMonthWith` (oder die Abfrage der Budget-Seite) liefert für den Fall oben im laufenden Monat
      78,70 € als Zu verteilen.
- [ ] Ein Befehl ohne YNAB-Ziel (Zuweisen) nimmt im Fall oben 78,70 € als verfügbar an: eine Zuweisung von 70 € geht
      durch, eine von 80 € wird wie heute mit der bestehenden Meldung abgelehnt, falls BB Zuweisungen über Zu verteilen
      ablehnt; sonst nennt das Outcome, dass es keine solche Sperre gibt.
- [ ] Hinweis: reine Funktion für Text und Sichtbarkeit mit Tests unter .NET (Überziehung im laufenden Monat → Zeile mit
      Betrag und Folgemonat; keine Überziehung → keine Zeile; abgeschlossener oder künftiger Monat → keine Zeile;
      Dezember → „Januar“ über den Jahreswechsel).
- [ ] Die Zeile steht im Block „Zu verteilen“ am PC und am Handy (412 px) unter dem Betrag, ohne den Knopf „Verteilen“
      zu verschieben oder abzuschneiden; der Layout-Sweep (`npm run test:sweeps`) bleibt grün, der Zustand mit
      Budget-Kopf deckt den Fall mit Hinweis ab (bestehenden Zustand erweitern).
- [ ] Die Zeile wirkt ruhig genug neben dem grünen Block und fällt trotzdem auf. [human-eye]
- [ ] README budgeting: der Satz zu ADR 0107 Punkt 6 und jede Stelle, die „senkt Zu verteilen sofort“ beschreibt, sind
      nachgezogen (Gate `npm run check:readme-delta`).
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Nachgerechnet am 2026-12-15 mit BBs eigener `bbMonthWith` auf einer lesenden Kopie der Produktions-DB (Kopie danach
  gelöscht). Zahlen oben stammen daraus; im Repo stehen nur die Beträge, keine Payees.
- ADR 0107, Probe Punkt 5 war offen („ob YNAB eine Überziehung im letzten Monat L schon in C(L) einrechnet“). Romans
  Erfahrung aus dem Alltag mit YNAB beantwortet es für den laufenden Monat: Ready to Assign bleibt stehen, der Abzug
  kommt im Folgemonat.
- Nach dem work-Lauf ein Punkt in die Prüfliste: Hinweis-Zeile am Handy und am PC mit echter Überziehung ansehen.
