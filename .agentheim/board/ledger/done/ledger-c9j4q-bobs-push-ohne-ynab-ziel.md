---
id: ledger-c9j4q
title: "Bobs Commit bucht ohne YNAB-Ziel ohne Push und antwortet pushed_to_ynab false ohne push_error"
status: done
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
Sein Commit liest Token und Budget an `YnabTarget` vorbei (`ynabContext`) und pusht immer; ohne YNAB scheitert jeder
Push, das Kassenbuch bekommt `EntryPushToYnabFailed`, und Bob liest „YNAB-Token ungültig (HTTP 401)“.

## What
- `BotDeps` bekommt `Setting` (Einstellungen); `Push` nimmt das Ziel (`YnabTarget.YnabTarget`) statt eines Kontexts.
  `ynabContext` entfällt, `botPushOn http` pusht mit Token und Budget aus dem Ziel, weiter ohne `import_id` und ohne
  Flag.
- `bookPreview` liest das Ziel einmal je Versuch unter `bookingGate` (`YnabTarget.readWith deps.Setting`). Ohne Ziel
  geht `None` bis zum Kern: `addCashBookingWith`, Port-Typ `AddCashExpense` und `addCashExpense` nehmen
  `push … option`, `addCashExpense` reicht nur durch (Kern aus ledger-t8k2h). Kein Push, kein
  `EntryPushToYnabFailed`, kein Spiegel.
- Antwort über eine reine Abbildung in `BotApi.fs` (Ziel × Zustand, Tabelle in den Notes): frischer Commit ohne Ziel
  `pushed_to_ynab: false`, `push_error: null`; der wiederholte Commit nach einer Ausnahme ebenso.
  `getYnabPushState` bleibt unverändert.
- Mit Ziel unverändert. Grenzen aus ADR 0068, Kategorie- und Datumsprüfung und ihre Reihenfolge bleiben unberührt und
  nicht konfigurierbar; kein Flag, kein Lesezugriff, kein neues Antwortfeld (ADR 0066).
- Doku: `docs/bot-api.md`, README ledger, Nachtrag ADR 0066.

## Acceptance criteria
- [ ] GIVEN Einstellungen ohne Token und Budget, ein YNAB-Port und ein Spiegel-Auslöser, die beide werfen, WHEN
      Vorschau und Commit über den Giraffe-Handler laufen, THEN 200 `booked` mit `pushed_to_ynab: false` und
      `push_error: null`, genau eine Buchung, im Stream nur `CashExpenseAdded` mit Actor `Bob`, Push-Zähler 0.
      Ebenso mit Token und Budget nur aus Leerzeichen.
- [ ] GIVEN dieselbe Lage, WHEN derselbe Commit wiederholt wird, THEN dieselbe Antwort, keine zweite Buchung.
- [ ] GIVEN dieselbe Lage und ein Buchungs-Port, der nach dem Schreiben einmal wirft (`failingOnce AfterWrite`), WHEN
      der Commit 500 liefert und wiederholt wird, THEN 200 mit derselben `entry_id`, `pushed_to_ynab: false`,
      `push_error: null` (nicht `unknownPushStateText`), keine zweite Buchung, kein YNAB-Aufruf.
- [ ] Die Abbildung ist rein getestet für alle sechs Felder der Tabelle, auch „ohne Ziel + offener Fehlschlag“ ergibt
      `null` und „ohne Ziel + verknüpft“ ergibt `true`.
- [ ] GIVEN kein Ziel und heute schon 500 Euro bzw. 10 Bob-Commits ohne Ziel gebucht, WHEN eine weitere Vorschau oder
      ein weiterer Commit über der Grenze kommt, THEN 422 `daily_limit_reached` ohne Buchung (eine ohne Ziel gebuchte
      Buchung zählt in Tagessumme und Tageszahl wie jede andere).
- [ ] GIVEN ein YNAB-Ziel, THEN Antwort und Ereignisse wie vor der Task, auch bei gescheitertem Push: die bestehenden
      Tests in `BotApiTests` (um 618, 645, 664, 722, 742, 817) und `LedgerCashBookingTests` (um 656 bis 726: Konto,
      Request, ohne `import_id`, kein `flag_color`, Token und Budget jetzt aus `Setting`) grün; geändert ist nur der
      Aufbau (`Setting`, `Some push`).
- [ ] Die Bob-Grenzen-Tests (`BotApiTests` Drosselung, 401, Deckel, Betrag, Tagesgrenze, Datumsfenster;
      `BotValidationTests`, `BotDomainTests`, `ServerConfigTests`; kein Flag in `LedgerCashBookingTests` um 721) laufen
      ohne Änderung an ihren Prüfungen grün. `git diff` zeigt keine Änderung an `ServerConfig.fs`,
      `Ledger/Bot/Domain.fs`, `rateLimitPerWindow`, `rateLimitWindow`, `handler` und den Prüfzeilen in
      `bookWithinBotLimits`; im Outcome belegt.
- [ ] Live-Verdrahtung: `isBotPushWired` prüft `Setting = Persistence.Settings.getSetting` und `Push = botPushOn http`
      in `liveDepsOn` und `liveDeps … sharedHttpClient`, mit Gegenbeweis (fester Setting-Fake, ein Push-Fake, anderer
      Client, nur im Kommentar). `AddCashExpense` bleibt per Verhalten belegt (um 839). `grep -rn ynabContext src` ist
      leer.
- [ ] `docs/bot-api.md`: ein Satz, dass `pushed_to_ynab: false` ohne `push_error` heißt „ohne YNAB gebucht, nichts zu
      tun“. README ledger nachgezogen (**Bot-Commit** um 268, **YNAB-Ziel** um 323, *BuchungÜbernehmen* um 362,
      *addCashExpense* um 423), mit dem Satz, dass der Fall ohne YNAB-Ziel bis Etappe 4 Punkt 7 keinen Aufrufer hat;
      Nachtrag in ADR 0066. `npm run check:readme-delta` endet mit Exit 0.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Angelegt am 2026-12-06, verfeinert am 2026-12-07 am Code (Stand 5d5852a0).
- Heute ohne Ziel: `botPushOn` liefert ohne Token `Unauthorized`, der Kern schreibt `EntryPushToYnabFailed`, Bob
  bekommt 200 mit `pushed_to_ynab: false` und `push_error: "YNAB-Token ungültig (HTTP 401)"`.
- `Api.ynabPushWith` ist hier nicht nutzbar: `BotApi.fs` kompiliert vor `Api.fs`. `YnabTarget.readWith` kompiliert
  früher und ist die Entscheidungsstelle.
- Fundstellen `BotApi.fs`: `BotCommitResult` 48, `unknownPushStateText` 56, `BotDeps` 215 (Push 234, AddCashExpense
  238), `commitJson` 294, `bookedFromLedger` 459, `bookWithinBotLimits` 478 (Prüfungen 489 bis 499, Buchung 513,
  Antwort 523 bis 529), `bookPreview` 542, `commitHandler` 556, `handler` 629, `ynabContext` 664, `botPushOn` 677
  (686 ohne Flag), `liveDepsOn` 691 (Push 709, AddCashExpense 710), `liveDeps` 717.
- Fundstellen Kern: `CommandHandlers.fs` `addCashExpenseWith` 1105 (None 1147, Spiegel 1164), `addCashExpense` 1169,
  `AddCashExpense` 1230, `addCashBookingWith` 1246; `QueryHandlers.fs` `YnabPushState` 652, `getYnabPushState` 660,
  `resolveQuickAddAccountWith` 1083; `Ledger/Persistence.fs` `loadBobBookedAmountsBetweenOn` 1192; `YnabTarget.fs`
  `decide` 21, `readWith` 37.
- Tests: `BotApiTests` Env 83, `failingOnce` 194, Test um 285 (heißt „ohne YNAB-Token“, simuliert aber einen
  scheiternden Push mit einem Push-Aufruf; wird der Test ohne Ziel), 817 (verbietet `false`/`null` mit Ziel für den
  unbekannten Stand, bleibt), 839; `LedgerCashBookingTests` 656 bis 726; `StructureGuardTests` `isBotPushWired` 858
  bis 866, Fälle 1224 bis 1239. Neu: `Env(?ynabTarget: bool)` mit Standard `true` und einem `Setting`-Fake; ohne Ziel
  ein werfender Push-Port und ein werfendes `TriggerMirror`. `addCashExpense`-Aufrufer, die `Some` bekommen:
  `LedgerMirrorTests` um 1279, `LedgerBookingCaptureTests` um 670, 738, 1231, 1389, `LedgerPushFailureTests` um 326,
  355, `LedgerCashBookingTests` um 307, 319, 806, 828, 849, 872, 884, 894.
- Abbildung (`pushed_to_ynab` / `push_error`) beim wiederholten Commit über `bookedFromLedger`:
  - mit Ziel (unverändert): verknüpft `true` / `null`; offener Fehlschlag `false` / Grund aus
    `EntryPushToYnabFailed`; unbekannt `false` / `unknownPushStateText`.
  - ohne Ziel: verknüpft `true` / `null`; offener Fehlschlag `false` / `null`; unbekannt `false` / `null`.
  - Frischer Commit: mit Ziel wie bisher (`Ok` ergibt `true`, `Error` ergibt `false` mit `ynabErrorText`), ohne Ziel
    `false` / `null`.
- Annahmen (Conductor, aus ADR 0112 abgeleitet):
  - Das Ziel wird einmal je Versuch unter `bookingGate` gelesen, vor dem Kassenbuch-Blick. Es entscheidet keine
    Prüfung, die Reihenfolge Prüfung vor Buchung bleibt.
  - „Ohne Ziel + offener Fehlschlag“ ergibt `null`: ohne Ziel ist keine Buchung offen (ADR 0112 Punkt 4, wie
    `entriesNotInYnab` ohne Ziel).
  - „Ohne Ziel gebucht, mit Ziel wiederholt“ meldet `unknownPushStateText`: die Zeile „mit Ziel“ bleibt unverändert,
    erreichbar nur bei Umschalten zwischen zwei Versuchen derselben Vorschau.
  - `getYnabPushState` bekommt keinen Parameter; die Übergabe aus ledger-w3r9d ist damit erledigt (im Outcome nennen).
  - Ein Token oder Budget nur aus Leerzeichen gilt jetzt als kein Ziel (vorher Push mit 401 und Fehlschlag), wie seit
    ledger-p4n7c bei den anderen Schreibwegen.
- Abgrenzung: `resolveQuickAddAccount` liest nur `ynab_quickadd_account_id` und das gespiegelte Konto, weder Token
  noch Budget; die Vorschau geht ohne Ziel schon heute. Ein BB-eigenes Quick-Add-Konto gehört zum Rest von Punkt 2.
  Import-Push: banking-import-m7b3z. „Erneut senden“ und „Ist neu“ (`entryPushWith`): nicht hier.
- Überschneidung mit ledger-h5d2n (parallel gebaut): diese Task ändert `Api.fs` nicht und in `CommandHandlers.fs` nur
  1169 bis 1257 (dort `setEntryTransfer` 2634, `changeSplits` 3794, `setEntryAmount` 4917). Konfliktgefahr in
  `StructureGuardTests.fs` (h5d2n ändert die Muster der Split- und Übertrags-Werkzeuge direkt über `isBotPushWired`
  und Fälle um 1163; diese Task 858 bis 866 und 1224 bis 1239) und im README-Bullet **YNAB-Ziel**.
- Sicherheitsgrenze: Der Verifier prüft die Bob-Grenzen eigens (wie bei ledger-xeza9 und ledger-b3q6w), besonders,
  dass `botPushOn` weiter ohne Flag postet (`createTransactionOn http None None None …`).
- Prüfliste nach dem Bau: Wertet Bob `pushed_to_ynab: false` als Problem, sind seine Anweisungen vor dem Schalter zu
  ändern.

## Outcome

Bobs Commit fragt jetzt das YNAB-Ziel (ADR 0112 Punkt 7). Ohne Ziel bucht er nur `CashExpenseAdded` mit Actor `Bob`,
ohne Push, ohne `EntryPushToYnabFailed` und ohne Spiegel-Auslöser, und antwortet 200 `booked` mit
`pushed_to_ynab: false` und `push_error: null`, auch bei der Wiederholung. Mit Ziel bleibt alles wie vorher. In der
Produktion sind Token und Budget eingerichtet, der Fall ohne Ziel hat dort bis Etappe 4 Punkt 7 (Schalter „ohne YNAB“)
keinen Aufrufer.

Geändert:
- `src/Server/BotApi.fs`: `BotDeps.Setting` (live `Persistence.Settings.getSetting`), `BotDeps.Push` nimmt
  `YnabTarget.YnabTarget`. `ynabContext` entfällt, `botPushOn http` pusht mit Token und Budget des Ziels, weiter
  `createTransactionOn http None None None …` (ohne `import_id`, ohne Flag). `bookPreview` liest das Ziel einmal je
  Versuch unter `bookingGate` vor dem Blick ins Kassenbuch (`YnabTarget.readWith deps.Setting`) und gibt es an
  `bookedFromLedger` und `bookWithinBotLimits` weiter. Neue reine Abbildungen `botPushAnswerOf` (Wiederholung, Ziel ×
  Zustand, sechs Felder wie in den Notes) und `botFreshPushAnswerOf` (frischer Commit).
- `src/Server/Ledger/CommandHandlers.fs`: `addCashExpense`, Port-Typ `AddCashExpense` und `addCashBookingWith` nehmen
  `push … option`; `addCashExpense` reicht nur an den Kern aus ledger-t8k2h durch.
- `docs/bot-api.md`: neuer Unterpunkt „Ohne YNAB-Ziel“ mit dem Satz „`pushed_to_ynab: false` ohne `push_error` heißt:
  ohne YNAB gebucht, nichts zu tun.“
- Tests: `src/Tests/BotApiTests.fs` (Env mit `ynabTarget`, `blankYnabSettings`, `Setting`-Fake, werfendem Push und
  werfendem `TriggerMirror` ohne Ziel, Zähler `Mirrors`), `src/Tests/LedgerCashBookingTests.fs` (Bobs echter Push mit
  Token und Budget aus `Setting`), `src/Tests/StructureGuardTests.fs` (`isBotPushWired`), dazu `Some push` an allen
  Aufrufern von `addCashExpense` und `addCashBookingWith` in LedgerMirrorTests, LedgerBookingCaptureTests,
  LedgerPushFailureTests, LedgerCashBookingTests, LedgerEntryDeletionTests, LedgerTests.

Kriterien:
- Ohne Ziel über den Giraffe-Handler: Test „ohne YNAB-Ziel liefern Liste und Vorschau BBs Kategorien, der Commit bucht
  ohne Push …“ (der frühere Test um 285, jetzt ohne Ziel), für „ohne Token und Budget“ und „Token und Budget nur
  Leerzeichen“: 200 `booked`, `pushed_to_ynab: false`, `push_error: null`, genau eine Buchung, Stream nur
  `CashExpenseAdded`/`Bob`, Push 0, Spiegel 0; die Wiederholung liefert denselben JSON-Rumpf ohne zweite Buchung.
- `failingOnce AfterWrite` ohne Ziel: 500, dann 200 mit derselben `entry_id`, `pushed_to_ynab: false`,
  `push_error: null`, eine Buchung, Push 0.
- Abbildung rein: Liste „Bot-Schnittstelle (Antwort zum Push)“, sechs Felder der Tabelle plus frischer Commit mit und
  ohne Ziel.
- Tagesgrenze ohne Ziel: zwei neue Tests (500 Euro, 10 Commits), Vorschau und Commit 422 `daily_limit_reached`, ohne
  Buchung, Push 0.
- Mit Ziel: bestehende Tests in BotApiTests (Push-Fehlschlag, verlorene Antwort, 400, Ausnahme nach dem Buchen mit und
  ohne Push-Fehler, unbekannter Push-Zustand) und LedgerCashBookingTests unverändert in ihren Prüfungen grün; geändert
  sind nur Aufbau (`Setting`, `Push = fun target pushed -> …`, `Some push`) und zwei Meldetexte („aus den
  Einstellungen“ statt „aus dem Kontext“).
- `grep -rn ynabContext src` ist leer.
- `isBotPushWired` prüft `Setting = Persistence.Settings.getSetting` und `Push = botPushOn http` in `liveDepsOn` und
  `liveDeps … sharedHttpClient`. Gegenbeweise: fester Setting-Fake (`Setting = fun _ -> async.Return None`), Push-Fake,
  anderer Client in der Fabrik, anderer Client im Server, andere Zone, nur im Kommentar. `AddCashExpense` bleibt per
  Verhalten belegt („die echte Umgebung bucht über addCashExpense ins Kassenbuch“, jetzt mit `Some`).

Gegenprobe (je Mutant in `BotApi.fs` gebaut, Listen „Bot“ gelaufen, danach Original per `cmp` wiederhergestellt):
- M1 Push auch ohne Ziel (`Some (fun request -> deps.Push (… defaultValue …))`): 4 rot (Commit ohne Ziel, Ausnahme nach
  dem Buchen ohne Ziel, beide Tagesgrenzen ohne Ziel); der werfende Push macht den Commit zu 500.
- M2 Wiederholung mit festem `true` statt `ynabTarget.IsSome`: 1 rot (Ausnahme nach dem Buchen ohne Ziel).
- M3 frischer Commit ohne Ziel und `Ok` meldet `true`: 2 rot (reiner Test frischer Commit, Commit ohne Ziel).
- M4 Tabelle ohne Ziel wie mit Ziel: 3 rot (zwei reine Fälle, Ausnahme nach dem Buchen ohne Ziel).
- M5 Ziel fest statt aus `deps.Setting`: 5 rot.
Kein Überlebender in dieser Liste von fünf Mutanten.

Sicherheitsgrenze (ADR 0068, ADR 0066): `git diff --stat -- src/Server/ServerConfig.fs src/Server/Ledger/Bot/Domain.fs`
ist leer. `git diff -U0 src/Server/BotApi.fs` hat keine Zeile mit `rateLimitPerWindow`, `rateLimitWindow`,
`let handler`, `checkBot…`, `loadDailyUsage`, `Limiter`, `TryAcquire`, `tokenMatches`, `effectiveBotMaxAmountEur` oder
`flag`; die Hunks liegen bei `BotCommitResult`/`unknownPushStateText` (neue Abbildungen dahinter), `BotDeps`,
`bookedFromLedger`, dem Buchungsaufruf und der Antwort in `bookWithinBotLimits` (Prüfzeilen 489 bis 499 unverändert),
`bookPreview` (eine Zeile Ziel lesen, Ziel weitergeben) und `ynabContext`/`botPushOn`/`liveDepsOn` hinter `handler`
(der `handler`-Rumpf ist unverändert). Prüfung vor Buchung bleibt, das Ziel entscheidet keine Prüfung. `botPushOn`
postet weiter mit `createTransactionOn http None None None` (kein Flag); der Test „kein flag_color im gesendeten
Rumpf“ in LedgerCashBookingTests läuft unverändert grün. Kein neues Antwortfeld, kein Lesezugriff.

Annahmen aus den Notes umgesetzt: „ohne Ziel + offener Fehlschlag“ ergibt `null`; „ohne Ziel gebucht, mit Ziel
wiederholt“ meldet `unknownPushStateText` (Zeile „mit Ziel“ unverändert); ein Token oder Budget nur aus Leerzeichen gilt
jetzt als kein Ziel (vorher Push mit 401 und Fehlschlag). `getYnabPushState` bekommt keinen Parameter; die Übergabe
aus ledger-w3r9d ist damit erledigt.

Gate: `./verify.sh` im Worktree `VERIFY: PASS` (dotnet 6681 grün, node 465 grün, 17 opt-in-Integrationstests
übersprungen), ohne Wiederholung. `npm run check:readme-delta -- --bc ledger --delta …` Exit 0.

README ledger: Delta für **Bot-Commit** und **YNAB-Ziel** im README_DELTA. Liste „ganz nachlesen“ des Gates:
- `## Key commands` *BuchungÜbernehmen* (Zeile 362): nachgezogen, siehe unten.
- `## Key commands` *WartendeÜbernehmen* (Zeile 432): passt (betrifft `entryPushWith`, nicht Bob).

Bullets ohne fetten Kopf, von Hand nachzuziehen (voller neuer Wortlaut):
- *BuchungÜbernehmen* (Zeile 362 ff.): hinter dem Satz, der mit „der Fehlschlag steht danach als
  `EntryPushToYnabFailed` (Grund, Actor `QuickAdd` bzw. `Bob`) im Log und in `Entry.PushToYnabFailure`.“ endet, einfügen:
  „Bobs Commit übergibt den Push nur mit YNAB-Ziel (ledger-c9j4q, ADR 0112 Punkt 7); ohne Ziel (in der Produktion bis
  Etappe 4 Punkt 7 ohne Aufrufer) schreibt `addCashExpense` nur `CashExpenseAdded`, ohne Push, ohne Fehlschlag-Ereignis
  und ohne Spiegel-Auslöser.“
- *addCashExpense mit vorab festgelegter EntryId* (Zeile 423), neuer Wortlaut: „- *addCashExpense mit vorab
  festgelegter EntryId* (ledger-z71ka, ledger-c9j4q): Der Aufrufer reicht die `EntryId` hinein ("Neue Buchung" über den
  Port `NewEntryId`, Bot-Commit je Vorschau). Sie gilt auch bei gescheitertem Push, `Error` meldet dann nur den
  Push-Fehler. Den Push bekommt `addCashExpense` als Option (`push … option`, ebenso `addCashBookingWith` und der
  Port-Typ `AddCashExpense`): Bob übergibt ihn nur mit YNAB-Ziel, ohne Ziel (in der Produktion bis Etappe 4 Punkt 7 ohne
  Aufrufer) reicht `addCashExpense` `None` an den Kern durch, der dann nur `CashExpenseAdded` schreibt und `Ok entryId`
  liefert.“

ADR-Nachträge:

## Nachtrag 2026-12-07 (ledger-c9j4q, ADR 0112 Punkt 7)

Ohne YNAB-Ziel (`YnabTarget.readWith`: Token oder Standard-Budget fehlen oder bestehen nur aus Leerzeichen) bucht der
Commit nur ins Kassenbuch, ohne Push, ohne Fehlschlag-Ereignis und ohne Spiegel-Auslöser. Die Antwort ist 200 `booked`
mit `pushed_to_ynab: false` und `push_error: null`, auch bei einem erneuten Commit derselben `preview_id`;
`pushed_to_ynab: false` ohne `push_error` heißt „ohne YNAB gebucht, nichts zu tun“. Das Ziel liest jeder Versuch einmal
unter der Buchungssperre, vor dem Blick ins Kassenbuch; es entscheidet keine Prüfung. Mit Ziel bleibt die Antwort wie
bisher. Der Vertrag (Vorschau und Commit, Felder der Antwort, keine Lese-Route) und die Grenzen aus ADR 0068 sind
unverändert, eine ohne Ziel gebuchte Buchung zählt in Tagessumme und Tageszahl wie jede andere. In der Produktion sind
Token und Budget eingerichtet; der Fall tritt erst mit dem Schalter „ohne YNAB“ (Etappe 4 Punkt 7) auf.

Prüfliste (für den Conductor, Art d): Wertet Bob `pushed_to_ynab: false` als Problem, sind seine Anweisungen vor dem
Schalter „ohne YNAB“ zu ändern.

Kann-Zeilen: keine.
