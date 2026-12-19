---
id: ADR-0118
title: Übertragsziel ist die Kassenbuch-Konto-Id, alte Ereignisse per Upcaster beim Laden
scope: ledger
status: accepted
date: 2026-12-19
supersedes: []
superseded_by: []
amends: [0013, 0016, 0113, 0117]
related_tasks: [ledger-bvrw9, ledger-pjqs6, ledger-fb961, ledger-zhcmq]
related_adrs: [0013, 0016, 0112, 0113, 0117]
related_research: []
---
# ADR-0118: Übertragsziel ist die Kassenbuch-Konto-Id, alte Ereignisse per Upcaster beim Laden

## Context
- Ein Übertrag speichert sein Ziel heute als YNAB-Konto-Id: `Entry.TransferAccountId` (Spalte `transfer_account_id`),
  die Split-Zeile `ToTransfer of YnabAccountId * string` (JSON-Spalte `splits`, Tabelle
  `ledger_entry_split_transfers`) und Felder in rund zehn Ereignistypen (`EntryObservedInYnab`,
  `EntryTransferTargetSetInBb`, `TransferCounterpartAddedInBb.PartnerYnabAccountId`, … ; die Split-Zeile verschachtelt
  in weiteren Payloads). `TransferCounterpartMovedInBb` trägt schon die Kassenbuch-Id.
- BB-eigene Konten (Depot-Konten, ADR 0117) haben keine YNAB-Id und können deshalb kein Übertragsziel sein.
- Roman (2026-12-18): Zielschlüssel überall die Kassenbuch-Konto-Id, in Schritten; Kontenwahl aus den
  Kassenbuch-Konten. Roman (2026-12-19): der Schnitt in vier Schritte (unten) statt drei, weil `apply` rein ist und
  keine Abbildung kennt, Zustand und Ereignisse also nur gemeinsam umziehen. YNAB ist aus (Schalter „Ohne YNAB weiter“
  seit 14.12.), eine YNAB-Projektion für Überträge auf BB-eigene Konten braucht es nicht.
- ADR 0013 Punkt 7: gespeicherte Ereignisse werden nicht umgeschrieben.
- Zählung auf der Produktions-DB am 2026-12-19 (nur lesend, auf Romans Auftrag): 7 verschiedene Ziele in der Spalte,
  2 in der Split-Tabelle, keines ohne Eintrag in `ledger_accounts.ynab_account_id`. Payloads nicht gezählt.

## Decision
1. Jedes Übertragsziel in Ereignis, Zustand und Split-Zeile ist die `LedgerAccountId`. Die YNAB-Id gibt es nur noch an
   der YNAB-Grenze (Spiegel, Push).
2. Gespeicherte Ereignisse bleiben unverändert. Alte Schema-Versionen löst der Decoder beim Laden über eine Abbildung
   YNAB-Id zu Kassenbuch-Konto auf, die als Parameter hineinkommt (`resolveYnabAccount`), der Decoder bleibt rein.
   Neue Versionen schreiben die Kassenbuch-Id.
3. Die Abbildung wächst nur: kein Konto wird gelöscht, keine YNAB-Id ändert sich, jede YNAB-Id gehört höchstens einem
   Konto (eindeutiger Index).
4. Ein YNAB-Ziel ohne Konto bekommt einmalig ein geschlossenes gespiegeltes Platzhalter-Konto (Name aus dem Log, sonst
   „Unbekanntes YNAB-Konto“). Fehlt danach noch eine Abbildung, scheitert das Laden laut, ohne stillen Default.
5. Der Zustand wird einmalig nach denselben Regeln umgeschlüsselt (Spalte per Join, JSON-Spalten in F#, Split-Index
   neu gebaut). Der Replay-Test belegt die Gleichheit.
6. Die Split-Zeile wird über einen neuen Diskriminator (`ledgerTransfer`) versioniert, nicht über neue Versionen aller
   umschließenden Ereignisse.
7. Ein Übertrag auf ein BB-eigenes Konto geht nur ohne YNAB-Ziel; mit aktivem YNAB-Ziel lehnt BB ihn ab (Roman
   2026-12-19: YNAB ist aus). Ein BB-eigenes Konto wird nie gepusht (ADR 0016).
8. Schritte: `ledger-bvrw9` (Einzelübertrag), `ledger-pjqs6` (Split-Zeile), `ledger-fb961` (BB-eigenes Konto als Ziel,
   Befehle und Remoting), `ledger-zhcmq` (Kontenwahl zeigt offene BB-eigene Konten im Budget).

## Consequences
### Positive
- BB-eigene Konten werden Übertragsziele, Käufe und Glattziehen (ADR 0117) werden möglich.
- Der YNAB-Schlüssel verschwindet aus dem Kassenbuch-Inneren, passend zu „BB führt, YNAB läuft aus“.
### Negative
- Rund zehn Ereignistypen bekommen neue Versionen und Upcaster; viele Tests und Fixtures ziehen mit.
- Das Laden hängt an der Abbildung aus `ledger_accounts`.

## Alternatives considered
- Gespeicherte Ereignisse umschreiben: verbietet ADR 0013, nicht umkehrbar.
- Gemischter Schlüssel (YNAB-Id bei gespiegelten, Kassenbuch-Id bei BB-eigenen Konten): Roman wollte die Kassenbuch-Id
  überall; jeder Leser müsste auflösen.
- Roman's ursprüngliche Dreiteilung (Zustand und Migration getrennt von den Ereignissen): geht nicht, weil `apply` rein
  ist.

## References
- Orchestrator-Ergebnis 2026-12-19 (architect, tactical-modeler), Task `ledger-fb961` (Worker note, Entscheidung Roman).
- Nachträge mit den Schritten: ADR 0113 I4 (Partnerseite trägt die Kassenbuch-Id), ADR 0117 Punkt 8.
