---
id: categorization-enp54
title: "Regel aus einer Buchung zeigt sofort, ob sie auf diese Buchung greift: eigene Zeile im Formular, geprüft gegen Payee und Memo wie die Regel-Engine, Speichern bleibt frei"
status: doing
type: bug
context: categorization
created: 2026-12-14
completed:
depends_on: [design-system-001-styleguide]
blocks: []
tags: [regeln, muster-test, frontend, regression]
related_adrs: []
related_research: []
prior_art: [categorization-f955d, categorization-n3sxw, categorization-m47g8]
---

## Why
Vor dem Design-Umbau prüfte das Regelformular beim Anlegen aus einer Buchung das Muster automatisch gegen
Payee und Memo dieser Buchung und zeigte das Ergebnis direkt an (Commit `ab6cdc4a`, InlineRuleForm im
SyncFlow). Mit dem Umbau auf den Tab „Regeln“ (categorization-n3sxw) und dem Formular aus der Buchung
(ledger-hg5m5) ging das verloren: das Formular wird mit Payee und Kategorie vorbelegt, das Feld „Muster
testen“ bleibt aber leer. Roman sieht erst beim nächsten Import, ob die Regel trifft.

## What
Steht das Regelformular aus einer Buchung offen (`PanelOrigin.FromEntry`), steht über dem Feld „Muster
testen“ eine eigene Zeile mit dem Urteil für genau diese Buchung. Sie prüft beim Öffnen und nach jeder
Änderung an Muster, „Wenn“ (`PatternType`) und „Suchen in“ (`TargetField`) neu, mit derselben Entprellung
und demselben Stand-Schutz wie der heutige Muster-Test (eine Antwort zählt nur, wenn sie noch zur Eingabe
passt).

Grundlage sind Payee und Memo der Buchung getrennt, so wie die Regel-Engine sie liest
(`src/Server/RulesEngine.fs`, Auswahl des Textes je `TargetField`: Payee, Memo, oder Payee + " " + Memo).
Das freie Feld „Muster testen“ bleibt leer und unverändert für eigene Versuche. Im Tab „Regeln“ (Formular
ohne Buchung) ändert sich nichts.

Speichern bleibt frei, auch wenn die Regel die Buchung nicht trifft (Entscheidung Roman 2026-12-14).

## Acceptance criteria
- [ ] Formular aus einer Buchung: beim Öffnen erscheint ohne weitere Eingabe eine Zeile mit „Greift auf
      diese Buchung“ oder „Greift nicht auf diese Buchung“.
- [ ] Die Zeile prüft nach jeder Änderung an Muster, „Wenn“ oder „Suchen in“ neu; eine veraltete Antwort
      überschreibt nie ein neueres Urteil (Test mit zwei Anfragen in umgekehrter Antwortreihenfolge).
- [ ] Das Urteil folgt dem Feld: ein Muster, das nur im Memo steht, ergibt bei „Suchen in: Payee“
      „greift nicht“ und bei „Memo“ sowie „Payee & Memo“ „greift“. Ein Muster mit „Wenn: Exakt“ über den
      ganzen Payee ergibt bei „Payee“ „greift“. Server-Test auf der echten Engine-Logik, keine Kopie der
      Textauswahl im Client.
- [ ] Ungültiges Muster und Netzfehler ergeben kein „greift nicht“, sondern dieselben eigenen Texte wie
      der heutige Muster-Test (README: drei getrennte Ausgänge).
- [ ] Hat die Buchung weder Payee noch Memo, entfällt die Zeile.
- [ ] Das Feld „Muster testen“ bleibt beim Öffnen aus der Buchung leer und funktioniert wie bisher.
- [ ] Im Tab „Regeln“ (Neue Regel, Regel bearbeiten) erscheint die Zeile nicht.
- [ ] Speichern ist unabhängig vom Urteil möglich.
- [ ] Farben und Text wie beim Muster-Test: „greift“ in `Colors.success`, „greift nicht“ neutral
      (`ListRoles.secondary`, Entscheidung Roman 2026-11-13), Fehler in `Colors.error`; Werte aus dem
      Styleguide, keine neuen.
- [ ] Regressionstest, der vor dem Fix rot ist (Test-Doktrin): Formular aus der Buchung zeigt ein Urteil.
- [ ] Browser-Test `[flow:<name>]` oder Erweiterung des bestehenden Flows „Regel aus Buchung“: Buchung
      öffnen, „Regel anlegen“, Zeile zeigt „Greift auf diese Buchung“, Muster ändern, Zeile zeigt „Greift
      nicht“.
- [ ] Am Handy (412 px, Sheet) und am PC (Panel) sichtbar und nicht abgeschnitten. [human-eye]

## Notes
- Heutiger Stand: `RuleDraft.fromEntry` (`src/Client/Components/Rules/Types.fs`) belegt Name, Muster,
  `TargetField = Payee` und Kategorie; `entryPanel` in `Rules/State.fs` setzt `Test = NothingToTest`.
  `ruleSeedFor` (`Ledger/Types.fs:1317`) gibt nur den Payee weiter, das Memo muss mit in
  `OpenRuleForEntry` / `EntryRuleRequested`.
- Falle: `testRule` setzt Payee und Memo des Test-Datensatzes beide auf denselben Text
  (`src/Server/Api.fs`, `testRule`). Den Buchungstext dort einfach hineinzugeben wäre bei „Suchen in:
  Payee“ falsch (Treffer im Memo zählt mit) und bei „Payee & Memo“ mit „Exakt“ falsch (Text doppelt). Der
  Worker braucht einen Aufruf, der Payee und Memo getrennt annimmt, etwa einen neuen Remoting-Endpunkt in
  `RulesApi` oder einen erweiterten. Ein neues Feld in einem Record aus `src/Shared/` bricht die
  Playwright-Fixtures erst zur Laufzeit (CLAUDE.md, Laufzeitfallen): `scripts/*.test.mjs` und
  `src/Client/RemotingProbe.fs` im selben Schritt nachziehen.
- Payee und Memo sind die der Buchung im Kassenbuch, wie beim Angebot „Regel anlegen“
  (`ruleCategoryFor (payee, memo)` in `RunCheckRuleOffer`). Weicht der Bank-Text beim Import davon ab,
  kann das Urteil anders ausfallen als beim nächsten Import; das ist bewusst so und gleich zum Angebot.
- Die alte Fassung (Commit `ab6cdc4a`) prüfte mit 300 ms Entprellung gegen „Payee + Memo“ als einen Text.
- README categorization, Eintrag „Muster-Test“, um die Zeile für die Buchung ergänzen.
