---
id: categorization-a008q
title: "Regeln auf dem Server: Vorrang je Paar statt Priorität, genauer Betrag als Bedingung, Treffer aus den Ereignissen, Umstieg der bestehenden Regeln; die Pfeile entfallen"
status: backlog
type: feature
context: categorization
created: 2027-01-02
completed:
depends_on: []
blocks: [categorization-k57rh, categorization-gkrpn]
tags: [regeln, abruf, betrag]
related_adrs: [0021, 0083, 0093, 0094, 0128]
related_research: []
prior_art: [categorization-sr0zs, categorization-m47g8, categorization-n3sxw]
---

## Why
Grundlage für die Seite „Regeln“ nach Kategorie (`categorization-k57rh`) und die Frage im Durchgehen (`categorization-gkrpn`). Entscheidung in ADR 0128.

## What
Engine, Speicherung und Schnittstelle nach ADR 0128. Im Client nur das Nötige: Pfeile, Nummer und der Satz zur Reihenfolge entfallen.

**Nicht einzeln deployen.** Bis `categorization-k57rh` gebaut ist, kann das Formular einen Konflikt nur melden und nicht beantworten.

## Acceptance criteria
Engine (`RulesEngine`, rein)
- [ ] GIVEN zwei aktive Regeln mit verschiedenen Kategorien passen auf einen Umsatz, ohne Vorrang WHEN der Abruf läuft THEN kommt die Buchung
      ohne Kategorie und ohne Regel-Ereignis ins Kassenbuch und zählt als „ohne Kategorie“.
- [ ] GIVEN dasselbe mit Vorrang für eine der beiden THEN bekommt die Buchung deren Kategorie, und das Ereignis nennt diese Regel. Umgekehrter
      Vorrang, umgekehrtes Ergebnis.
- [ ] GIVEN dasselbe Muster einmal mit Betrag 8,99 € und einmal ohne THEN gewinnt bei 8,99 € die mit Betrag ohne gespeicherten Vorrang, bei
      9,99 € die ohne.
- [ ] Der Betrag gilt auf den Cent und ohne Vorzeichen: 8,99 € trifft -8,99 € und +8,99 €, nicht 8,98 €.
- [ ] Drei passende Regeln: gewinnt eine gegen beide anderen, gewinnt sie. Schlagen sie sich im Kreis, ist es ein Konflikt mit allen dreien.
- [ ] Gleiche Kategorie ist nie ein Konflikt. Eine inaktive Regel nimmt nie teil.
- [ ] Intakt: Passt genau eine Regel, ist das Ergebnis wie heute, auch `PayeeOverride`, Amazon und PayPal (`NeedsAttention`).

Anlegen und Ändern
- [ ] GIVEN die neue Regel und eine bestehende passen gemeinsam auf gezählte Buchungen und haben verschiedene Kategorien WHEN angelegt wird
      ohne Antwort THEN speichert BB nichts und antwortet mit einem eigenen Fehlerfall, je Paar mit Name, Kategorie, Zahl der gemeinsamen
      Buchungen sowie Payee und Datum der jüngsten.
- [ ] WHEN die Antwort mitkommt THEN speichert BB Regel und Vorrang in einer Transaktion. Scheitert ein Schritt, steht beides nicht da.
- [ ] Ohne gemeinsame Buchung, bei gleicher Kategorie, bei inaktiver Regel oder mit schon gespeichertem Vorrang fragt BB nicht.
- [ ] Ändern (Muster, Art, Suchen in, Betrag, Kategorie, wieder aktiv) fragt nach denselben Regeln. Nur den Namen zu ändern fragt nie.
- [ ] Betrag 0, negativ oder mit mehr als zwei Nachkommastellen lehnt `Validation` ab, zusammen mit den anderen Fehlern.
- [ ] Eine Änderung sagt beim Betrag ausdrücklich behalten, setzen oder entfernen (wie `PayeeOverrideChange`).
- [ ] „Rückgängig“ nach dem Löschen bringt die Regel mit Betrag zurück, und ihr Vorrang gilt wieder.

Lesen und Vorrang setzen
- [ ] Ein Endpunkt liefert je Regel: Zahl der Treffer, letzter Treffer (Buchungsdatum), wie viele davon heute eine andere Kategorie tragen, und
      die letzten fünf Treffer mit Buchung, Datum, Payee, Betrag und, falls geändert, der heutigen Kategorie. Dazu das Datum, seit dem gezählt
      wird (ältestes `EntryCategorizedByRule`). Gelöschte Buchungen zählen nicht.
- [ ] Ein Endpunkt liefert alle gespeicherten Vorränge zwischen vorhandenen Regeln.
- [ ] Ein Endpunkt setzt für einen Gewinner den Vorrang gegen genannte Regeln und einer nimmt ihn zurück. Setzen dreht eine vorhandene
      Gegenrichtung um, es gibt nie beide.
- [ ] Ein Endpunkt liefert für die Buchungen ohne Kategorie in der Schlange zum Durchgehen, auf die Regeln mit verschiedenen Kategorien passen,
      je Buchung diese Regeln mit Name und Kategorie. Ein inzwischen gespeicherter Vorrang nimmt die Buchung nicht heraus, der Gewinner steht
      dann vorn. Entscheidet der Betrag, ist es kein Konflikt.
- [ ] `testRuleOnEntry` und das Urteil nach einer Kategorie-Änderung bekommen den Betrag der Buchung. Das zweite antwortet: Regel passt schon,
      neue Regel anbieten, oder Betrag anpassen (Regel, alter und neuer Betrag). Betrag anpassen nur, wenn genau eine aktive Regel auf Muster
      und gewählte Kategorie passt und nur der Betrag abweicht.
- [ ] Beim Erfassen ohne Betrag (`ruleCategoryForPayee`) zählen nur Regeln ohne Betrag. Ein Konflikt gibt keine Kategorie.

Umstieg
- [ ] GIVEN zwei bestehende Regeln mit verschiedenen Kategorien und einer gemeinsamen Buchung WHEN der Server zum ersten Mal mit diesem Stand
      startet THEN hat die bisher höhere Vorrang. Paare ohne gemeinsame Buchung bekommen keinen. Ein zweiter Start ändert nichts (Marke wie in
      `settings_migrations`).
- [ ] Die neue Spalte für den Betrag ist leer für jede bestehende Regel, `priority` bleibt unverändert stehen.

Rahmen
- [ ] `reorderRules`, `Priority` in `Rule` und `RuleChange`, `Position` in `RuleRestore`, die Pfeile und ihre Tests sind entfernt. Bis `categorization-k57rh`
      steht die Liste nach Name.
- [ ] Je neuem Endpunkt eine Zeile in `RemotingEndpointNegativeTests`. Fixtures in `scripts/*.mjs` mit `Rule` sind nachgezogen.
- [ ] Die READMEs von `categorization` und, wo berührt, `ledger` beschreiben den Stand.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`.

## Notes
- Die Fragen laufen gegen alle gezählten Buchungen ohne Überträge. Muster je Anfrage einmal übersetzen, nicht je Buchung.
- Dapper: Der Betrag steht in Milliunits. Ein `int64 option` braucht einen registrierten `OptionHandler` (`src/Server/Persistence.fs`).
- Das Regel-Ereignis trägt die Regel als Actor (`actor_kind = 'Rule'`, `actor_ref`), der Index `idx_events_context_type` liegt auf dem Typ.
- **Vor dem Deploy:** Datenbank sichern. Alte gegen neue Engine an einer Sicherung der Produktion vergleichen, lesend und nur nach Romans
  Zustimmung. Erwartung: dieselbe Regel je Buchung.
