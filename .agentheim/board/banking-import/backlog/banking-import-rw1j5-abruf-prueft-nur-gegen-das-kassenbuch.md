---
id: banking-import-rw1j5
title: "Abruf prüft Duplikate und Order-ID nur gegen das Kassenbuch und bucht auch, wenn YNAB nicht erreichbar ist"
status: backlog
type: feature
context: banking-import
created: 2026-12-05
completed:
depends_on: [banking-import-sw1zc]
blocks: []
tags: [etappe-4, ohne-ynab, duplikate, kassenbuch, server]
related_adrs: ["0093", "0106", "0021", "0110"]
related_research: []
prior_art: [banking-import-d0fey, banking-import-qyasr, banking-import-pknvp]
---

## Why
Etappe 4 Punkt 3. Mit dem Ende von YNAB am 2. Februar 2027 bucht der Abruf nach ADR 0093 Punkt 8 nichts mehr. Die
Schattenprüfung aus banking-import-sw1zc zeigt, wo das Kassenbuch anders urteilt. Nach der Durchsicht mit Roman (Ziel erste
Januarhälfte 2027) entscheidet das Kassenbuch allein (ADR 0110 Punkt 3).

## What
- `bookFetched`: zuerst `Resolve`, dann die Kandidaten aus dem Kassenbuch (Abfrage aus banking-import-sw1zc), `detectDuplicateInLedger`
  entscheidet. `LoadYnabTransactions`, `ynabUnavailableMessage` und `FetchFailure.YnabUnavailable` entfallen.
  `possibleMatchOf` und `holdOf` arbeiten auf der EntryId: `MatchEntryId` ist immer gesetzt,
  `MatchYnabTransactionId` trägt die `ynab`-Verknüpfung des Treffers oder ist leer.
- Der Order-ID-Vorschlag kommt aus den Kandidaten (Kategorie und Order-ID in Payee oder Memo), mit derselben Regel
  „die jüngste gewinnt“.
- Neuer Grund der Wartemarke, Vorschlag: „Im Kassenbuch steht schon eine Buchung mit gleichem Betrag am {dd.MM.yyyy}
  bei {Payee}.“, bei einem Übertrag „Im Kassenbuch steht ein Übertrag mit gleichem Betrag am {dd.MM.yyyy}.“ Offen für
  Roman, beim Verfeinern klären.
- Kein Spiegel-Lauf vor der Prüfung (ADR 0110 Punkt 4). Zeigt die Schattenprüfung viele Zeilen „Spiegel zurück“, wird
  das beim Verfeinern neu entschieden.
- Der Schattenvergleich aus banking-import-sw1zc entfällt. Was mit der Tabelle `import_duplicate_comparisons` geschieht, klärt das
  Verfeinern.
- Ohne YNAB scheitert der Push wie heute (`EntryPushToYnabFailed`, „Buchung nicht in YNAB“), der nächste Abruf sendet
  erneut (`SendImportAgain`, ADR 0093 Punkt 7). Daran ändert diese Task nichts (Etappe 4 Punkt 4).

## Acceptance criteria
- [ ] To be defined during refinement. Entwurf des Orchestrators vom 2026-12-05 als Ausgangspunkt:
      Abruf ohne YNAB bucht und zählt „nicht in YNAB“; sicheres Duplikat über die Reference im Memo einer
      Kassenbuch-Buchung; unscharfer Treffer gegen eine nicht verknüpfte Buchung wartet mit `MatchEntryId`; Übertrag
      nur mit `TransferEntryId` wartet; `changedAtIng` behält den Vorrang; Order-ID-Vorschlag aus dem Kassenbuch;
      fehlendes Kassenbuch-Konto endet mit dem Satz aus `Resolve`; kein Aufruf von `getAccountTransactions` mehr im
      Abruf.

## Notes
- Nicht promoten, bevor die Vergleichsliste aus banking-import-sw1zc mit Roman durchgegangen und jede Abweichung erklärt ist.
- Entschieden (Roman, 2026-12-05, ADR 0110): Umstieg nach Durchsicht im Januar, vor dem Probelauf aus Etappe 4
  Punkt 7. Auf den Importkonten wird nichts mehr direkt in der YNAB-App erfasst.
- Sichtbar ist nur der neue Grund der Wartemarke in der Historie einer wartenden Buchung. Er steht am Element, kein
  Toast (Styleguide). Nach dem Bau ein Punkt in der Prüfliste: Kassenbuch, Handy 412 px und PC, eine wartende Buchung
  öffnen.
- `Resolve` braucht weiter die YNAB-Einstellungen (Etappe 4 Punkt 7). Die Reihenfolge `Resolve` vor der Prüfung ändert,
  welche Meldung kommt, wenn YNAB und das Ziel zugleich fehlen; im README nachziehen.
- `OrderIdMatcher` liegt fachlich nah an `categorization`, bleibt aber in dieser Task, weil nur der Abruf ihn ruft.

## Durchsicht der Schattenprüfung (Conductor mit Roman, 2026-12-11)
- `import_duplicate_comparisons` in der Produktion ist leer: seit dem Deploy von banking-import-sw1zc (06.12.) hat bei
  keinem neuen Umsatz eine Seite ein Duplikat gesehen (rund 80 Comdirect-Umsätze im Dezember). Das Log reicht nur bis
  zum Neustart des Containers am 11.12. 05:22 UTC; die drei Läufe danach hatten keine neuen Umsätze („0 geprüft“).
- Der Fall „echtes Duplikat“ kam nicht vor. Prüflisten-Punkt d11-duplikat-schatten: Roman erfasst eine Kartenzahlung
  vorab in BB und wartet auf den Abruf. Erwartet: beide Urteile unsicher, Klasse „gleich“, Log „1 geprüft, 1 gleich“.
- Am 11.12. neu gefasst: Erfassen auf dem Comdirect-Konto ist gesperrt (ledger-at63w, ADR 0110 Punkt 4). d11 ist jetzt
  ein echter Übertrag ING-Girokonto nach Comdirect, vorher in BB auf dem ING-Konto erfasst. Erwartet je Abruf (ING und
  Comdirect) beide Urteile unsicher, Klasse „gleich“ (Übertrag mit Betrag und Tag ±1).
- d11 erledigt am 11.12. (Übertrag 5 € ING nach Comdirect): Log „Schattenprüfung ING Girokonto: 1 geprüft, 1 gleich“
  (15:48 UTC) und „Schattenprüfung Comdirect: 1 geprüft, 1 gleich“ (16:06 UTC). Zwei Tabellenzeilen, beide Urteile
  „unsicheres Duplikat“, Klasse „gleich“; die Treffer im Kassenbuch sind die beiden Seiten des Übertrags, jede mit
  genau der YNAB-Id verknüpft, die YNAB getroffen hat. Vom Conductor gelesen.
- Erst danach verfeinern und promoten.

