---
id: banking-import-zm271
title: "Ergebnis von „Abrufen“: kein „Nichts Neues“ bei nicht abgerufener Bank, einheitliche Wörter und feste deutsche Sätze"
status: backlog
type: bug
context: banking-import
created: 2026-12-12
completed:
depends_on: []
blocks: []
tags: [bestandsreview, abrufen, rueckmeldung, comdirect, ing, client, server, handy, pc]
related_adrs: ["0071", "0087", "0093", "0102"]
related_research: []
prior_art: [banking-import-kxjj1, banking-import-t7adz, banking-import-m7b3z]
---

## Why
Bestandsreview banking-import vom 2026-12-12, Gruppe G4 (`.agentheim/knowledge/reviews/2026-12-12-banking-import.md`).
Bei 0 neuen Buchungen steht im Ergebnis von „Abrufen“ „Nichts Neues“ und „Seit dem letzten Abruf gibt es keine neuen
Umsätze.“, auch wenn eine Bank gar nicht abgerufen wurde (`Fetch/Types.fs:253`, `:266`; Styleguide §8 „Direkt &
ehrlich“). Das unsichere Duplikat heißt an vier Stellen vier Wörter (§8 Konsistente Begriffe). Comdirect-Fehler gehen als
englische Sätze an Sitzung, Sheet und Einstellungen (standards/backend/overview.md: konkrete Meldungen auf Deutsch), und
ein gescheitertes Kassenbuch-Schreiben gibt `ex.Message` nach außen (README banking-import, **Invariante Fehlertexte**).
Scheitert der ganze Abruf, bietet das Sheet nur „Schließen“ (§7.13).

## What
**Kopf und Satz des Ergebnisses (Entscheidung Roman, 2026-12-12)**
- `resultTitle` und `resultSentence` bekommen die Banken des Laufs (`SyncSession.Banks`) mit.
- Ohne Bank mit Problem bleibt alles wie heute.
- Hat eine Bank ein Problem (`BankLineFailed`) und es gibt 0 neue Buchungen: Kopf „Nichts Neues“, der Satz nennt nur die
  gelaufenen Banken: „Von Comdirect gibt es keine neuen Umsätze.“, bei zwei gelaufenen „Von ING und Comdirect gibt es
  keine neuen Umsätze.“ Ein Satz zu Umsätzen mit Datum in der Zukunft geht weiter vor.
- Lief keine Bank (alle `BankLineFailed` oder übersprungen): Kopf „Nichts abgerufen“, kein Satz; die Zeilen je Bank
  darunter nennen die Gründe wie heute.
- Die kurze Meldung bei geschlossenem Sheet (`resultMessage`, „ING nicht abgerufen · …“) ändert sich nicht; den Satz der
  Bank dort regelt banking-import-h6m2w.

**Sperre der ING im Ergebnis (Entscheidung Roman, 2026-12-12)**
- Bleibt rot „nicht abgerufen“. `standards/frontend/styleguide.md` §2 bekommt eine Zeile: im Ergebnis eines Laufs ist
  „nicht abgerufen“ ein Fehlschlag dieses Laufs (rot), die Karte ING zeigt den dauerhaften Zustand „Gesperrt“ (gelb,
  braucht dich). Kein neuer DS-Ton.

**Ein Wort für das unsichere Duplikat (Entscheidung Roman, 2026-12-12)**
- Kurzform „doppelt?“ in der Zeile (`rowPossibleDuplicateText`, bleibt).
- Sonst überall „Vielleicht doppelt“: Detail (`possibleDuplicateNoticeBadge`, heute „Vielleicht doppelt.“, ohne Punkt
  wie die Plakette sonst), Karte im Durchgehen (`reviewDuplicateMetaText` „Vielleicht doppelt · noch nicht in YNAB“,
  ohne YNAB-Ziel „Vielleicht doppelt“; heute „Möglicherweise doppelt …“, ledger-Texte aus banking-import-m7b3z),
  Kommentar in `DesignSystem/ReviewCard.fs:75`, Styleguide-Seite (`Styleguide/View.fs:3568`).
- Im Abruf-Satz: „1 vielleicht doppelt, wartet auf dich“ bzw. „<n> vielleicht doppelt, warten auf dich“, mit YNAB-Ziel
  weiter mit „… und geht/gehen erst danach nach YNAB“.

**„Erneut abrufen“ im Fehlerzustand (Entscheidung Roman, 2026-12-12)**
- `ErrorScreen` zeigt „Erneut abrufen“ als Hauptaktion (gefüllt) und „Schließen“ als `Button.Outline`. „Erneut abrufen“
  startet einen neuen Lauf wie „Abrufen“ (Sitzung lesen, starten nur ohne laufende). Verlangt der neue Lauf eine TAN,
  zeigt das Sheet den TAN-Schritt wie sonst. Hängt der Fehler selbst an einer TAN und lässt sich das an der Sitzung
  erkennen, steht nur „Schließen“ (Entscheidung Roman); lässt es sich nicht sicher erkennen, steht der Knopf immer da,
  weil ein neuer Lauf dann ohnehin zur TAN führt (Grund im OUTCOME nennen).

**Feste deutsche Sätze für Comdirect-Fehler**
- `BankPort.knownComdirectCodeMessage` und `comdirectErrorToString` (`src/Server/BankPort.fs:43` bis `64`) liefern feste
  deutsche Sätze; Form wie der vorhandene 429-Satz (was passiert ist, was zu tun ist). Ebenso „Only Push-TAN
  (P_TAN_PUSH) is supported“ und „Missing %s header“ (`ComdirectClient.fs:450`, `453`), „No challenge received“ und „No
  active session“ (`ComdirectAuthSession.fs:191`, `223`). Status und Code bleiben nur im Log (`bankErrorLogDetail`),
  sichere Codes (`isSafeErrorCode`) dürfen im Satz stehen wie heute.
- `syncErrorToString` und `combineErrors` (`src/Server/Api.fs:37`, `41`) haben keinen Aufrufer und werden gelöscht. Die
  Zeilen dazu in der Kann-Sammlung banking-import-asr13 (englische Comdirect-Texte, `syncErrorToString`) werden beim
  Integrieren gestrichen.

**Kassenbuch-Schreiben ohne Ausnahmetext**
- `BankImport.describeFailure` (`src/Server/BankImport.fs:670`) gibt bei `BookingFailed` nur Anzahl und „Grund im
  Server-Log.“ nach außen, wie `IngImport.ingAccountFailureText`; der Grund geht ins Log. Danach ist der Sonderfall in
  `ingAccountFailureText` überflüssig und fällt weg, wenn beide denselben Satz bilden.

**Sprache „Abruf“**
- `BankConnectionBadge`: „Nächster Abruf ohne TAN“ und „Nächster Abruf braucht eine TAN“ statt „… Sync …“; Kommentar
  in Zeile 9 („SyncFlow“) auf Einstellungen und Sheet „Abrufen“.
- Kommentar `Fetch/Types.fs:6`: „bucht … ins Kassenbuch und mit YNAB-Ziel nach YNAB“.

## Acceptance criteria
- [ ] Kaputt (reine Funktionen, .NET): GIVEN Banken ING mit `BankLineFailed` und Comdirect gelaufen mit 0 neu, THEN Kopf
      „Nichts Neues“ und Satz „Von Comdirect gibt es keine neuen Umsätze.“. Rot vor dem Fix.
- [ ] GIVEN alle Banken ohne Lauf (gescheitert oder übersprungen), THEN Kopf „Nichts abgerufen“ und leerer Satz; GIVEN
      keine Bank mit Problem, THEN Kopf und Satz wie heute (bestehende Tests unverändert grün); GIVEN Umsätze mit Datum
      in der Zukunft, THEN deren Satz geht vor.
- [ ] Die Texte des unsicheren Duplikats: Zeile „doppelt?“, Detail und Karte „Vielleicht doppelt“ (mit und ohne
      YNAB-Ziel), Abruf-Satz „1 vielleicht doppelt, wartet auf dich“ / „2 vielleicht doppelt, warten auf dich“ (mit
      YNAB-Ziel samt „… nach YNAB“). Test über die vorhandenen reinen Funktionen (`heldDuplicateTextsFor`,
      `resultSentence`), keine Konstantentests.
- [ ] Client-`update` unter .NET: GIVEN `ErrorScreen`, WHEN „Erneut abrufen“, THEN startet ein neuer Lauf wie bei
      `Opened` (Port-Zähler); die Wahl der Knöpfe ist eine reine Funktion mit Test.
- [ ] Server: jeder Fall von `comdirectErrorToString` und jeder bekannte Code liefert einen deutschen Satz ohne
      Antwortrumpf (Aufzählung aller Fälle, Prüfung: kein englisches Schlüsselwort wie „error“, „failed“, „Please“ im
      Satz); die vier Sätze aus `ComdirectClient.fs` und `ComdirectAuthSession.fs` sind deutsch.
- [ ] Server: GIVEN `BookingFailed (2, "SQLite Error 19: …")`, THEN enthält der Satz aus `describeFailure` weder den
      Grund noch „SQLite“, nennt „2 Buchungen“ und „Grund im Server-Log“; der Grund steht im Log.
- [ ] `syncErrorToString` und `combineErrors` sind weg, `dotnet build` ohne Warnung dazu.
- [ ] Playwright-Fixtures und Tests mit Satzvergleich (`scripts/*.test.mjs`, `src/Tests`) sind nachgezogen.
- [ ] `standards/frontend/styleguide.md` §2 nennt die Ausnahme „nicht abgerufen“ im Ergebnis eines Laufs mit Grund.
- [ ] README banking-import (Ergebnis von „Abrufen“, **Invariante Fehlertexte**, DuplicateStatus-Wörter) und README
      ledger (Texte der wartenden Buchung) beschreiben den neuen Stand; `npm run check:readme-delta` endet für beide BCs
      mit Exit 0.
- [ ] `npm run test:sweeps` läuft einmal im Verifier (sichtbare UI-Änderung); der Zustand des Fehler-Sheets bleibt
      grün mit zwei Knöpfen.
- [ ] Sheet „Abrufen“, Handy 412 px und PC: Ergebnis mit gescheiterter ING und Comdirect ohne Neues zeigt „Nichts
      Neues“ und „Von Comdirect gibt es keine neuen Umsätze.“; Fehlerzustand zeigt „Erneut abrufen“ und „Schließen“.
      [human-eye]
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Verfeinert am 2026-12-12. Quelle: Bestandsreview `.agentheim/knowledge/reviews/2026-12-12-banking-import.md`, G4.
- Keine Skizze: Texte und Knopfwahl in vorhandenen Bausteinen (`Card.sheetResult`, `footerButtons`, `Button.Outline`).
  Die Wörter sind Entscheidungen Roman vom 2026-12-12; sie ersetzen „Möglicherweise doppelt“ aus banking-import-m7b3z
  ausdrücklich.
- Die deutschen Comdirect-Sätze schreibt der Worker; sie stehen als Liste im OUTCOME, damit Roman sie in der Prüfliste
  lesen kann.
- Berührt banking-import-fw53m (TAN-Fehler in drei Fälle): fw53m ordnet zu, diese Task übersetzt. Keine Abhängigkeit;
  wer zweit kommt, zieht Satzvergleiche nach.
- Berührt banking-import-h6m2w (Satz der Bank in der Meldung bei geschlossenem Sheet), dort keine Änderung.
- Prüfliste nach dem Bau: Punkt (a) für Ergebnis und Fehlerzustand, Punkt mit der Liste der deutschen Comdirect-Sätze.
