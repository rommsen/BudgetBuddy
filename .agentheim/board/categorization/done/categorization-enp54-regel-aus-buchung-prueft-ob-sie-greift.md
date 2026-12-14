---
id: categorization-enp54
title: "Regel aus einer Buchung zeigt sofort, ob sie auf diese Buchung greift: eigene Zeile im Formular, geprüft gegen Payee und Memo wie die Regel-Engine, Speichern bleibt frei"
status: done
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

## Outcome

`./verify.sh`: `VERIFY: PASS` (dotnet 7304 grün, node 465 grün). README-Delta mit `npm run check:readme-delta -- --bc categorization` geprüft (Exit 0, „Ganz nachlesen: keine Einträge“).

**Server.** Neuer lesender Endpunkt `RulesApi.testRuleOnEntry (pattern, patternType, targetField, payee, memo)` (`src/Shared/Api.fs`, `src/Server/Api.fs`). Er ruft die reine Funktion `RulesEngine.patternMatchesEntry` (`src/Server/RulesEngine.fs`): eine Regel aus genau diesem Muster, geprüft mit `classify` auf einer Buchung mit getrenntem Payee und Memo. Die Textauswahl je `TargetField` ist damit die des Imports, im Client gibt es keine Kopie. Memo `null` gilt als leer. Ein ungültiges Muster kommt als `RulesError.InvalidPattern`. `testRule` bleibt unverändert.

**Client.** `EntryRuleRequested` und `OpenRuleForEntry` tragen jetzt auch das Memo der Buchung (`Ledger/State.fs` nimmt es aus `entry.Memo`, wie `ruleOfferCheckFor`). `Panel` hat zwei neue Felder: `Entry: EntryText option` (Payee getrimmt, Memo) und `EntryCheck` (`NoEntryCheck | CheckingEntry | EntryChecked`) (`src/Client/Components/Rules/Types.fs`). `recheckEntry` in `Rules/State.fs` läuft beim Öffnen und mit `retest` nach Muster, Wenn und Suchen in. Der Stand-Schutz ist derselbe wie beim Muster-Test: eine Antwort zählt nur, wenn ihre Anfrage noch gilt; ein Urteil über dieselbe Eingabe bleibt stehen; nach einem Netz- oder Serverfehler prüft dieselbe Eingabe neu. Eine Entprellung hat der heutige Muster-Test im Tab nicht (die 300 ms gab es im alten SyncFlow-Formular), deshalb auch die neue Zeile nicht. `verdictOf` ist für beide Prüfungen gemeinsam. Der Aufruf geht über `Retry.reading` (Inventar in `RetryTests` nachgezogen). In der View steht `entryCheckLine` als reine Funktion (`Rules/View.fs`): „Wird geprüft…“ muted, „Greift auf diese Buchung“ in `Colors.success`, „Greift nicht auf diese Buchung“ in `ListRoles.secondary`, Fehler in `Colors.error` mit denselben Texten wie der Muster-Test (gemeinsames `verdictLine`). Die Zeile (`data-testid="rule-entry-check"`, `aria-live="polite"`) steht als eigene Zeile im Formular direkt über „Muster testen“. Es gibt keine neuen Werte.

**Entscheidungen, die die Task offen ließ:**
- Ohne Muster (Feld geleert) entfällt die Zeile. Es gibt keinen Hinweistext, weil Speichern ohne Muster ohnehin gesperrt ist.
- Während der Prüfung zeigt die Zeile „Wird geprüft…“, wie die Zeile unter „Muster testen“.
- „Weder Payee noch Memo“ ist heute nicht erreichbar, weil es „Regel anlegen“ ohne Payee nicht gibt (`ruleSeedFor`). Die Regel ist trotzdem in `entryPanel` umgesetzt und getestet.

**Tests.**
- `src/Tests/RuleCommandHandlerTests.fs`, „Regel an einer Buchung testen“ (5 Fälle): Muster nur im Memo bei Payee, Memo und Payee & Memo; Exakt über den ganzen Payee; ungültiger Regex; Memo null; Gleichstand mit `classify` über 7 Muster × 3 Arten × 3 Felder. Vor der Umsetzung rot (Stub `Ok false`: 4 von 5 rot).
- `src/Tests/RulesListTests.fs`, „Regeln: Greift auf diese Buchung“ (8 Fälle): Öffnen prüft ohne Eingabe, Texte; „Muster testen“ bleibt leer und eigenständig; Neuprüfung nach Muster, Wenn und Suchen in, der Name prüft nicht; zwei Anfragen mit umgekehrter Antwortreihenfolge; Fehlertexte; keine Zeile ohne Muster oder ohne Payee und Memo; keine Zeile im Tab; Speichern bei „greift nicht“.
- Regressionsbeleg: mit `EntryRuleRequested` ohne `recheckEntry` (Stand vor dem Fix) sind 3 der 8 Fälle rot, darunter „Beim Öffnen aus einer Buchung läuft die Prüfung …“. Danach wiederhergestellt.
- `src/Tests/ClientCommandTests.fs`: `testEntryCmd` gibt die fünf Argumente weiter, ein Netzfehler wird `EntryTestLost`.
- `RemotingEndpointNegativeTests`: neue Zeile für `testRuleOnEntry`.
- `scripts/remoting-roundtrip.test.mjs`, `src/Client/RemotingProbe.fs`: das Fünfer-Tupel gegen den echten Server.
- `[flow:regel-aus-buchung]` (`scripts/regel-aus-buchung.test.mjs`) erweitert: die Zeile zeigt „Greift auf diese Buchung“, „Muster testen“ ist leer, Muster „Obi“ ergibt „Greift nicht auf diese Buchung“, die Anfrage trägt den Payee. Name und Satz des Flows sind unverändert.
- `scripts/layout-states.mjs`: `mockApp` beantwortet `testRuleOnEntry` mit `Ok true`, damit der Sweep im Zustand `durchgehen-regel` die Zeile mitmisst. Der Sweep selbst ist von mir nicht gelaufen.

**Sicht [human-eye].** Screenshots des Zustands `durchgehen-regel` bei 412 px (Sheet) und 1440 px (Dialog): `/private/tmp/claude-501/s/853000120643/scratchpad/enp54/form-412.png`, `form-1440.png` (ganze Seite: `page-412.png`, `page-1440.png`). Die Zeile ist in beiden Breiten sichtbar und nicht abgeschnitten. Am echten Gerät hat das niemand geprüft.

**Ledger-README** (Bullet **Regel aus der Buchung**, ledger-hg5m5): kein Satz ist falsch geworden. Die Vorbelegung bleibt `ruleSeedFor`, das Memo geht zusätzlich in `OpenRuleForEntry` mit. Ich melde kein ALT/NEU-Paar.

Verifier: PASS (Iteration 1), eigener Lauf `./verify.sh` `VERIFY: PASS` (dotnet 7304, node 465) und `npm run test:sweeps` grün (57). [human-eye]-Kriterium offen: Sichtprüfung durch Roman.
