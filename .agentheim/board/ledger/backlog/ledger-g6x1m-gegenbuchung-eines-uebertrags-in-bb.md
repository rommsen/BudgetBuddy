---
id: ledger-g6x1m
title: "BB legt die Gegenbuchung eines Übertrags selbst an und führt sie nach, auch mit YNAB-Ziel; der Spiegel verknüpft YNABs Gegenbuchung statt eine zweite anzulegen"
status: backlog
type: feature
context: ledger
created: 2026-12-06
completed:
depends_on: [ledger-h5d2n]
blocks: []
tags: [etappe-4, ohne-ynab, uebertrag, gegenbuchung, spiegel, server]
related_adrs: ["0112", "0016", "0021", "0106"]
related_research: []
prior_art: [ledger-a7k4t]
---

## Why
Etappe 4 Punkt 4 (ADR 0112 Punkt 5, Roman 2026-12-06: ab sofort immer). Setzt BB einen Übertrag, entsteht nur die
Quelle. Die zweite Seite legt YNAB an, der Spiegel bringt sie als neue Buchung ins Zielkonto. Ohne YNAB fehlt sie, der
Saldo des Zielkontos stimmt nicht.

## What
- **Anlegen:** Beim Setzen eines Übertrags (im Detail und über „Neue Buchung“) schreibt BB ein Entscheidungs-Ereignis,
  das die Gegenbuchung als eigene Buchung im Zielkonto anlegt: Datum der Quelle, Betrag mit umgekehrtem Vorzeichen,
  Verweis auf die Quelle. Mit und ohne YNAB-Ziel gleich. Die Gegenbuchung wird nie selbst gepusht.
- **Nachführen:** Betrag der Quelle ändern zieht sie sofort nach; Ziel wechseln verwirft die alte und legt eine neue
  an; Übertrag aufheben und Löschen der Quelle markieren sie als gelöscht; Wiederherstellen legt sie wieder an.
- **Spiegel mit YNAB-Ziel:** YNAB legt weiter seine eigene Gegenbuchung an. Eine Beobachtung mit
  `transfer_transaction_id`, die auf eine Quelle mit einer in BB angelegten, nicht verknüpften Gegenbuchung zeigt,
  wird mit dieser verknüpft (`EntryLinkedToYnab`), statt eine neue Buchung anzulegen. Liegt die Quelle im selben Lauf
  noch unverknüpft, greift ein Nachlauf.
- Übertragszeilen in einem Split: nicht hier (ledger-s2f8v).

## Acceptance criteria
- [ ] GIVEN ein Übertrag von Konto A nach B wird gesetzt (mit und ohne YNAB-Ziel), THEN steht in B sofort eine Buchung
      mit dem Gegenbetrag und demselben Datum, beide Seiten sind verknüpft, die Salden von A und B stimmen.
- [ ] GIVEN ein YNAB-Ziel und danach ein Spiegel-Lauf mit YNABs Gegenbuchung, THEN gibt es in B genau eine Buchung,
      sie ist mit YNAB verknüpft (Handler-Test über beide Schritte; auch für die Reihenfolge „Quelle erst im selben
      Lauf verknüpft“).
- [ ] GIVEN Betrag ändern, Ziel wechseln, Aufheben, Löschen, Wiederherstellen der Quelle, THEN folgt die Gegenbuchung
      wie in „What“; mit YNAB-Ziel entsteht nach dem nächsten Spiegel-Lauf keine Dublette und keine verwaiste Buchung.
- [ ] GIVEN ein vor dieser Task gesetzter Übertrag (Gegenbuchung vom Spiegel), THEN verhält er sich unverändert.
- [ ] Die Historie beider Buchungen nennt das Anlegen und jede Folgeänderung.
- [ ] ADR-Nachtrag in ADR 0016 (Kontenmodell) oder ein eigener ADR beschreibt Ereignis, Verknüpfung und die neue
      Stufe im Spiegel; README ledger und ynab-sync sind nachgezogen.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Angelegt am 2026-12-06, braucht Verfeinern mit taktischem Modell vor dem Bau. Offen:
  - Name und Form des Ereignisses (etwa `TransferCounterpartCreatedInBb`, Actor `UserInBb`), ein Ereignis oder
    `CashExpenseAdded` mit Verweis.
  - Aussehen der Gegenbuchung im Zielkonto: Payee („Transfer : <Quellkonto>“ wie YNAB?), Memo übernehmen, geprüft oder
    ungeprüft. Vorschlag: so, wie der Spiegel YNABs Gegenbuchung heute bringt, damit die Verknüpfung nichts ändert. Am
    Code und an echten Daten prüfen, sonst Rückfrage an Roman.
  - Was der Spiegel tut, wenn YNABs Gegenbuchung von BBs abweicht (Betrag, Datum).
  - Ob YNAB eine nachträglich gepushte Quelle mit Übertrags-Payee immer mit `transfer_transaction_id` liefert (heute
    vorausgesetzt, `linkTransferCounterpart` um `CommandHandlers.fs:465`); bei Zweifel ein Integrationstest hinter
    `RUN_INTEGRATION_TESTS`.
- Heute: `EntryTransferTargetSetInBb` mit leerem `TransferEntryId`, `resolveEntry` (`CommandHandlers.fs` 422 bis 437),
  Betrag der Gegenbuchung erst nach dem YNAB-Update (4673, 4784).
- Risiko (ADR 0112): ein Fehler in der Verknüpfung zeigt sich als doppelte Buchung im Zielkonto mit echten Daten.
  Prüfliste nach dem Bau: einen Übertrag setzen, spiegeln, beide Konten ansehen.
- Aus dem Review-Lauf über ledger-p4n7c (2026-12-06): `setEntryAmount` lehnt den Betrag eines ganzen Übertrags ohne
  YNAB-Ziel ausdrücklich ab, weil `followTransferCounterpart` nur bei `AmountSent` läuft. Kriterium für diese Task: Ohne
  Ziel zieht der Betrag die Gegenbuchung in BB nach, die Ablehnung entfällt.
