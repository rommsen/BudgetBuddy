---
id: ledger-c9j4q
title: "Bobs Commit bucht ohne YNAB-Ziel ohne Push und antwortet pushed_to_ynab false ohne push_error"
status: backlog
type: feature
context: ledger
created: 2026-12-06
completed:
depends_on: [ledger-t8k2h]
blocks: []
tags: [etappe-4, ohne-ynab, bob, sicherheitsgrenze, server]
related_adrs: ["0112", "0066", "0068", "0097"]
related_research: []
prior_art: [ledger-b3q6w, ledger-xeza9]
---

## Why
Etappe 4 Punkt 4 (ADR 0112 Punkt 7, Roman 2026-12-06). Bobs Lesen kommt seit ledger-b3q6w aus BBs Kategorienliste.
Sein Commit pusht die Buchung weiter zu YNAB (`botPushOn`); ohne YNAB meldet jede Buchung einen Push-Fehler.

## What
- Ohne YNAB-Ziel (Entscheidung aus ledger-p4n7c) bucht der Commit über den Kern aus ledger-t8k2h: kein Push, kein
  `EntryPushToYnabFailed`, kein Spiegel-Auslöser. `botPushOn` und `ynabContext` (`BotApi.fs` um 664 bis 687) werden
  zur Option.
- Antwort ohne Ziel: `pushed_to_ynab: false`, `push_error: null`. Dieselbe Abbildung beim wiederholten Commit einer
  schon gebuchten Vorschau (`bookedFromLedger`, um 459 bis 472), nicht der Satz für einen unbekannten Push-Stand.
- Mit YNAB-Ziel unverändert. Die Bob-Grenzen aus ADR 0068, Kategorie- und Datumsprüfung bleiben unberührt und nicht
  konfigurierbar. Bob bekommt weiter kein Flag und keinen Lesezugriff aufs Kassenbuch.
- `docs/bot-api.md`: ein Satz, was `pushed_to_ynab: false` ohne `push_error` heißt.

## Acceptance criteria
- [ ] GIVEN kein YNAB-Ziel und ein YNAB-Port, der wirft, WHEN Vorschau und Commit laufen, THEN 200 mit
      `pushed_to_ynab: false` und `push_error: null`, eine Buchung im Kassenbuch, kein Fehlschlag-Ereignis, kein
      YNAB-Aufruf (Test über die Giraffe-Pipeline).
- [ ] GIVEN dieselbe Lage, WHEN derselbe Commit wiederholt wird, THEN dieselbe Antwort und keine zweite Buchung.
- [ ] GIVEN ein YNAB-Ziel, THEN sind Antwort und Ereignisse wie vor der Task, auch bei gescheitertem Push.
- [ ] Die bestehenden Tests zu den Bob-Grenzen (500 € je Buchung, 500 € und 10 Commits je Berliner Tag, 31 Tage,
      10 Anfragen je Minute, kein Flag) laufen unverändert grün; der Diff ändert keine dieser Grenzen.
- [ ] Die Live-Verdrahtung in `liveDepsOn` ist per Verhalten oder Strukturwächter mit Gegenbeweis belegt.
- [ ] `docs/bot-api.md` und README ledger sind nachgezogen, Nachtrag in ADR 0066.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Angelegt am 2026-12-06. Klein, ändert nur `BotApi.fs` und Tests; nach ledger-t8k2h neben ledger-w3r9d und
  ledger-g6x1m baubar.
- Sicherheitsgrenze: Der Verifier prüft die Bob-Grenzen eigens, wie bei ledger-xeza9 und ledger-b3q6w.
- `resolveQuickAddAccount` liest weiter die YNAB-Konto-Id aus den Einstellungen. Das genügt, solange jedes Konto
  gespiegelt ist; ein BB-eigenes Quick-Add-Konto gehört zum Rest von Punkt 2 (Konto anlegen).
- Prüfliste nach dem Bau: Wertet Bob `pushed_to_ynab: false` als Problem, sind seine Anweisungen vor dem Schalter zu
  ändern.
