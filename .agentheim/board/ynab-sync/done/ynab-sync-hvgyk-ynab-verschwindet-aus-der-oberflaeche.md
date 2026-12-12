---
id: ynab-sync-hvgyk
title: "Ohne YNAB verschwindet YNAB aus der Oberfläche: Client kennt den Schalter, rund 35 sichtbare Stellen werden ausgeblendet oder ohne YNAB formuliert, Karte „Konten“ statt „YNAB Verbindung“, Vergangenes bleibt (Etappe 4 Punkt 7)"
status: done
type: feature
context: ynab-sync
created: 2026-12-10
completed:
depends_on: [ynab-sync-t62zr, ynab-sync-f21nv, ledger-k2p9w]
blocks: []
tags: [etappe-4, ohne-ynab, client, server, microcopy, einstellungen]
related_adrs: [0106, 0112]
related_research: []
prior_art: [ynab-sync-t62zr, ynab-sync-f21nv]
---

## Why
Roman (2026-12-10): mit dem Schalter `ynab-sync-t62zr` verschwinden alle sichtbaren YNAB-Texte sofort, der Code
erst danach. Roman drückt „Ohne YNAB weiter“ erst, wenn diese Task gebaut ist (Fahrplan, Stand 2026-12-12).

## What
Bestandsaufnahme am Code vom 2026-12-12 (Stand 7336f0b9, Suche nach „YNAB“ in String-Literalen von `src/Client`,
`src/Server`, `src/Shared`). Drei Gruppen:

1. **Kommt ohne YNAB nicht vor** (etwa 60 % der Treffer): Texte nach einem gescheiterten Zurückschreiben („… nicht in
   YNAB“, „Noch nicht in YNAB“, „Erneut senden“), `ynabErrorText`, YNAB-Antworten aus `YnabClient.fs`, Budget-Werte
   „YNAB: x“, „Vortrag BB: x, YNAB: y“, „Kassenbuch: x, YNAB: y“, Target-Lücken „In YNAB …“. Sie hängen an Daten, die
   der Server ohne YNAB-Ziel nicht liefert (`AwaitsYnab`, `*InYnab`-Felder, Fehlschlag-Ereignisse). **Bleiben**, bis
   der Rückbau sie entfernt.
2. **Vergangenes**: Historie im Kassenbuch-Detail (`Ledger/QueryHandlers.fs` 252-503, etwa „Kategorie in YNAB
   geändert“), Budget-Historie („In YNAB zugewiesen“, „Aus YNAB übernommen“, `Shared/Budgeting.fs` 1092, 1093, 1297,
   1301), Herkunft „YNAB-Spiegel“ (`Shared/Domain.fs` 1050), Kürzel YNAB (`Ledger/View.fs` 999,
   `Budget/Inspector.fs` 368). **Bleiben stehen** (Entscheidung Roman, 2026-12-12): sie stimmen, die Herkunft zählt
   beim Nachvollziehen, neue entstehen nicht mehr.
3. **Ohne YNAB sichtbar und falsch**: werden mit gesetztem Schalter ausgeblendet oder ohne YNAB formuliert, Liste
   unten.

**Client kennt den Schalter.** Heute liest nur die Karte in den Einstellungen `AppSettingsView.WithoutYnabSince`. Der
Root-State lädt die Einstellungen schon (`src/Client/State.fs`, `quickAddAccountFrom`); von dort bekommen Kassenbuch,
Budget (samt Kategorien-Sheet), Abruf-Karte und Übersicht einen Wert „ohne YNAB“ (ein Feld oder Parameter, kein
eigener Abruf je Seite). Solange die Einstellungen laden oder nicht geladen sind, gilt „mit YNAB“ (heutiges
Verhalten).

**Stellen der Gruppe 3** (mit Schalter; ohne Schalter bleibt alles wie heute, außer wo „immer“ steht):

Einstellungen (Entscheidung Roman: Karte „Konten“):
- Karte „YNAB Verbindung“ (`Settings/View.fs` 221) heißt „Konten“ und zeigt nur Import-Konto und Quick-Add-Konto
  (Beschriftung ohne YNAB, etwa „Konto für den Import“, „Konto für Neue Buchung“; 264, 265) und „Ohne YNAB seit
  TT.MM.JJJJ“. Token, Budget, „Bearbeiten“, „Verbindung testen“, Platzhalter „YNAB-Token eingeben“ (359) und der Link
  „YNAB Entwicklereinstellungen“ (379) entfallen. Das Ändern der beiden Konten bleibt möglich.
- Karte ING, Feld „YNAB-Konto“ je Importkonto (955, 958, 962, 963, 964, 1010; `Settings/Types.fs` 778, 779): heißt
  „Konto“, die Texte drumherum ohne YNAB („Konten werden geladen…“, „Konto wählen“ usw.). Die Kontowahl am Handy als
  Sheet bleibt banking-import-q3v8k (Entscheidung Roman).
- Karte ING, „Buchungen vor dem Stichtag holt BB nicht. Bis dahin kommen sie über YNAB.“ (1025): der zweite Satz
  entfällt.
- Karte Lena, „Die YNAB-Flag-Farbe, die Sie in YNAB Lena genannt haben“ (1259): ohne YNAB, etwa „Die Flag-Farbe für
  Lena fragen“.

Kassenbuch:
- Sheet „Betrag“, `amountYnabNote` (`Ledger/Types.fs` 1056, View.fs 2198): „Geht auch an YNAB.“ entfällt, der Satz zur
  Bank-Referenz bleibt.
- Toast „Verworfen, nicht nach YNAB gegangen“ (`Ledger/Types.fs` 1812, State.fs 5626): „Verworfen“.
- Knopf „Jetzt spiegeln“ (`Ledger/View.fs` 3119, 5181, 5193): ausgeblendet.
- `replacementPendingWithoutYnabReason` (`Ledger/CommandHandlers.fs` 3049, „… Das geht erst wieder mit YNAB.“) und der
  Client-Satz `Ledger/Types.fs` 624: Satz ohne YNAB, Inhalt „die Aufteilung ist nicht abgeschlossen, Verwerfen, Löschen
  und Wiederherstellen gehen nicht“ (Wortlaut der Worker, Styleguide §8).

Abruf-Karte:
- „unsicheres wartet auf dich und geht erst danach nach YNAB“ / „unsichere warten … nach YNAB“ (`Fetch/Types.fs`
  284, 285): „… wartet auf dich“ ohne den YNAB-Teil.

Budget und Kategorien:
- Menüpunkt und Dialog „Targets nach YNAB schreiben“ (`Budget/View.fs` 125-169, `TargetsView.fs` 302): ausgeblendet.
- Leerzustand „YNAB liefert für diesen Monat keine sichtbaren Kategorien.“ (`Budget/MonthView.fs` 494): „Für diesen
  Monat gibt es keine sichtbaren Kategorien.“
- Budget-Historie: Leertext „… und Änderungen aus YNAB erscheinen hier.“ (`Budget/History.fs` 56) ohne den YNAB-Teil.
  Die Filter „In YNAB zugewiesen“ und „Aus YNAB übernommen“ (31, 33) und ihre Leertexte (58, 59) stehen nur, wenn die
  geladene Historie Einträge dieser Art hat.
- Kategorien-Sheet: „Name und Gruppe werden nach YNAB übertragen.“ und „Der Name wird nach YNAB übertragen.“
  (`CategoriesView.fs` 339, 355) ausgeblendet; in `ActiveSwitchText` (25) und `GroupActiveSwitchText`
  (`Categories.fs` 224) entfällt „Nur in BB, YNAB bleibt unverändert.“; `DeactivatedNotice` „In YNAB noch sichtbar,
  dort ausblenden.“ (`Categories.fs` 212) ausgeblendet.

Server-Sätze, **immer** (auch mit YNAB richtig):
- „Kein Import-Konto eingerichtet. Wähle es in den Settings unter YNAB aus.“ und „Das Import-Konto ist ungültig … unter
  YNAB neu aus.“ (`Api.fs` 535, 536), dasselbe für das Quick-Add-Konto (`Ledger/QueryHandlers.fs` 1124, 1125): „… in
  den Einstellungen …“ ohne „unter YNAB“.
- `NoBbMonthText` (`Budgeting/QueryHandlers.fs` 315, „… und keinen YNAB-Stand.“): der YNAB-Teil entfällt (der Satz
  kommt nur ohne YNAB-Ziel).

Server-Sätze mit Schalter:
- Rundung „… liegt nicht auf 10 Milliunits (0,01 €). YNAB würde ihn runden, …“ (`Budgeting/Domain.fs` 292, 360):
  „Der Betrag für <Kategorie> hat mehr als zwei Nachkommastellen, deshalb wird nichts verschoben/geändert.“ Die
  Prüfung selbst bleibt.
- `bookingAccountNotInYnabText` „Das Konto ist nicht mit YNAB verbunden.“ (`Validation.fs` 748): Satz ohne YNAB, der
  sagt, warum auf dem Konto nicht gebucht werden kann.
- ING-Validierung (`Validation.fs` 124, 127, 129, 133): „YNAB-Konto“ wird „Konto“; 133 („… Einmal „Jetzt spiegeln“
  ausführen.“) ohne den Spiegel-Hinweis.

**Nicht in dieser Task:** Gruppe 1 und 2; die Styleguide-Route (Demo-Inhalt, 43 Treffer); Logzeilen; der Rückbau des
Codes; ob „Lena fragen“ ohne YNAB-App noch Sinn ergibt (eigene Frage, siehe Notes).

## Acceptance criteria
- [ ] Kassenbuch, Budget (samt Kategorien-Sheet), Abruf-Karte und Übersicht bekommen „ohne YNAB“ aus den Einstellungen
      des Root-State; vor dem Laden und bei einem Ladefehler gilt „mit YNAB“. Client-Test in `src/Tests`.
- [ ] Jede Stelle der Gruppe 3 verhält sich mit Schalter wie oben beschrieben, ohne Schalter wie heute. Je Stelle ein
      Test auf der Ebene, auf der sie entschieden wird (Client-Funktion oder Server-Satz), für beide Schalterstände; die
      „immer“-Sätze mit einem Test für den neuen Wortlaut.
- [ ] Einstellungen mit Schalter: Karte „Konten“ mit Import-Konto, Quick-Add-Konto und „Ohne YNAB seit TT.MM.JJJJ“;
      Token, Budget, Bearbeiten, Verbindung testen und der YNAB-Link fehlen; die beiden Konten lassen sich ändern.
- [ ] Budget-Historie: die beiden YNAB-Filter stehen mit Schalter nur bei Einträgen dieser Art in der geladenen
      Historie.
- [ ] Neuer Browser-Test `[flow:nach-ohne-ynab]` (Eintrag in `FLOWS` in `scripts/browser-usage.mjs`): mit gesetztem
      `WithoutYnabSince` und Fixtures ohne Historie Übersicht, Kassenbuch (Liste, Detail, Sheet Betrag), Budget (Monat,
      Menü, Historie, Kategorien-Sheet), Abruf-Karte und Einstellungen öffnen; `document.body.innerText` enthält auf
      keiner davon „YNAB“, außer „Ohne YNAB seit“. Fixtures in `scripts/*.mjs` ziehen mit, falls Shared-Records ein
      Feld bekommen.
- [ ] Kein neuer YNAB-Aufruf: mit Schalter ruft keine der geänderten Stellen YNAB (die Entscheidung bleibt
      `YnabTarget.explain`).
- [ ] Ohne Schalter bleiben alle Texte und Knöpfe wie heute; bestehende Tests und Sweeps grün, `./verify.sh` endet mit
      `VERIFY: PASS`.
- [ ] Einstellungen, Kassenbuch und Budget bei 412 px und am PC mit Schalter: nirgends fehlt etwas, das Roman ohne
      YNAB braucht, und keine Karte wirkt leer. [human-eye]

## Notes
- Die Zeilenangaben sind vom Stand 7336f0b9; ledger-k2p9w (Löschung nach Ursache) läuft vorher und verschiebt
  Zeilen im Kassenbuch. „in YNAB gelöscht“ nennt nach k2p9w mit Schalter schon „gelöscht“, hier nichts mehr zu tun.
- Offen für später, nicht hier: „Lena fragen“ setzt ein Flag in YNAB, das Lena in der YNAB-App sieht (ADR 0056). Ohne
  YNAB bleibt das Flag nur in BB. Ob und wie Lena dann fragt, ist eine eigene Produktfrage (Kandidat für die
  Prüfliste oder eine Task in ledger).
- Import- und Quick-Add-Konto bleiben über die YNAB-Konto-Id verschlüsselt (ADR 0112 Nachtrag ledger-n2c7d); nur die
  Beschriftung ändert sich.
- Prüfliste nach dem Bau: Einstellungen „Konten“ bei 412 px und am PC, Budget-Menü und Kategorien-Sheet mit
  Schalter (lokal per gesetzter Einstellung, nicht in der Produktion).

## Verifier note (iteration 1)

REASONS:
- Kriterium 2 („die „immer“-Sätze mit einem Test für den neuen Wortlaut“) für vier der fünf Sätze nicht erfüllt. Nur `importAccountMissingText` wird als Literal geprüft (`src/Tests/LedgerCashBookingTests.fs:532/536`). `importAccountInvalidText` (`src/Server/Api.fs:536`), `quickAddAccountMissingText` und `quickAddAccountInvalidText` (`src/Server/Ledger/QueryHandlers.fs:1146-1147`) und `NoBbMonthText` (`src/Server/Budgeting/QueryHandlers.fs:315`) werden nur gegen ihre eigene Konstante verglichen; der alte Wortlaut „… in den Settings unter YNAB …“ ließe alle Tests grün.
- Kriterium 2 („Je Stelle ein Test … für beide Schalterstände“) für den Knopf „Jetzt spiegeln“ im leeren Zustand des Kassenbuchs nicht erfüllt (`src/Client/Components/Ledger/View.fs:3122`, inline `if model.WithoutYnab then None else Some (...)`). Keine reine Funktion, kein Test für einen der beiden Stände; `headerActionsFor` deckt nur die Kopfzeile ab, die Browser-Fixtures haben Konten, der leere Zustand erscheint nie. Test-Doktrin Punkt 1: Sichtbarkeitslogik in eine reine Funktion.
- Nicht blockierend: `./verify.sh` PASS; `npm run test:sweeps` lief nicht (Prüfung brach bei Check 1 ab) und muss in der nächsten Iteration einmal laufen. Mit Schalter zeigt ein offener Ersatz noch den Titel „In YNAB gelöscht, Neuanlage offen“ und „Erneut senden“ (liest sich als Gruppe 1, Kandidat für die Prüfliste).

SUGGESTED_FIX: Den neuen Wortlaut für `importAccountInvalidText`, `quickAddAccountMissingText`, `quickAddAccountInvalidText` und `NoBbMonthText` als Literal prüfen, in einem Handler- oder Adapter-Test wie `LedgerCashBookingTests.fs:532`. Die Entscheidung „Jetzt spiegeln“ im leeren Zustand des Kassenbuchs in eine reine Funktion ziehen und für beide Schalterstände testen. Danach `./verify.sh` und `npm run test:sweeps` erneut.

ITERATION_HINT: likely-fixable

## Outcome

Mit gesetztem `WithoutYnabSince` steht auf keiner Seite mehr „YNAB“ außer „Ohne YNAB seit …“ (Gruppe 3 der Task). Gruppe 1 und 2 (Fehlschläge, „noch nicht in YNAB“, Herkunft in Historien) bleiben wie entschieden. Ohne Schalter bleiben alle Texte und Knöpfe wie vorher (alle bestehenden Tests grün).

**Client kennt den Schalter**
- `Components.Settings.Types.withoutYnabOf` (nur geladene Einstellungen mit `WithoutYnabSince` heißen „ohne YNAB“; `NotAsked`, `Loading`, `Failure` gelten als „mit YNAB“).
- `State.withWithoutYnabFromSettings` setzt nach jeder `SettingsMsg` das neue Feld `WithoutYnab` in `Ledger.Types.Model` und `Budget.Types.Model`. Die Abruf-Karte bekommt den Wert als Parameter in `Fetch.View.view` (aus `View.fs`), Historie und Kategorien über `HistoryView.view` und `CategoriesView.view` (`model.Budget.WithoutYnab`). Die Übersicht hat keine eigene Stelle; ihr „Neue Buchung“ ist das Sheet des Kassenbuchs und liest `model.Ledger.WithoutYnab`.

**Stellen** (je reine Funktion oder Server-Satz, beide Schalterstände getestet)
- Einstellungen: `topCardOf` wählt `AccountsCard` („Konten“, `Settings/View.fs` `accountsCard`): „Konto für den Import“ und „Konto für Neue Buchung“ als Auswahlfelder, die beim Ändern speichern (`SetDefaultAccount`, `SetQuickAddAccount`, Konten aus `getBudgetAccounts` ohne YNAB-Aufruf; die Einstellungen laden sie mit gesetztem Schalter beim Laden), darunter `switchedBlock` („Ohne YNAB seit …“, direkt nach dem Umschalten mit „Aktiv geblieben:“). Token, Budget, Bearbeiten, Verbindung testen und YNAB-Link fehlen. `withAccountChoice` zieht eine gespeicherte Wahl auch ohne Token in den Stand. Karte ING: `ingTargetWords`, `ingTargetName withoutYnab`, `ingStartDateNote`; Karte Lena: `lenaFlagColorDescription`.
- Kassenbuch: `headerActionsFor withoutYnab` (ohne `MirrorIcon`/`MirrorButton`), leerer Zustand ohne Knopf „Jetzt spiegeln“ (`emptyStateOffersMirror`), `amountNoteFor`, `reviewDiscardedTextFor` (Toast „Verworfen“), `categoryHintFor withoutYnab` mit `replacementPendingAfterYnabText` (durchgereicht über `detailNoticeWith*`). Dazu, weil es sonst sichtbar „Spiegeln gescheitert: BB läuft ohne YNAB.“ meldete: `MirrorStatusLoaded` startet ohne YNAB keinen Lauf im Hintergrund, `lastRunSubtitle withoutYnab` zeigt keinen Spiegel-Stand in der Kopfzeile (nicht in der Liste der Task, gleicher Grund wie „Jetzt spiegeln“; Prüfliste).
- Abruf-Karte: `resultSentence withoutYnab` („1 unsicheres wartet auf dich“).
- Budget: `budgetMenuEntries` (ohne „Targets nach YNAB schreiben“, der Dialog wird ohne YNAB nicht gerendert), `applyingText` („Wird angewendet ...“ statt „Schreibe nach YNAB ...“, TargetsView 302), `noCategoriesText`, `History.emptyText withoutYnab`, `History.runFiltersFor` (YNAB-Filter nur bei Einträgen dieser Art in der geladenen Historie), `CategoriesView.categoryTransferNote`, `groupTransferNote`, `deactivatedNoteFor`, `activeSwitchTextFor`, `groupActiveSwitchTextFor`.
- Server immer: `importAccountMissingText`, `importAccountInvalidText` (`Api.fs`), `quickAddAccountMissingText`, `quickAddAccountInvalidText` (`Ledger/QueryHandlers.fs`): „… in den Einstellungen …“; `NoBbMonthText`: „… Es gibt keinen Anker vor ihm.“.
- Server mit Schalter: `replacementPendingReasonFor` und `refuseReplacementPending` (`Ledger/CommandHandlers.fs`, liest `YnabTarget.withoutYnabNow` je Befehl, auch in `groupMemberLockReason`/`groupRemovalRefusal`); ING-Validierung `validateIngImportAccounts withoutYnab` (Schalter über `YnabTarget.withoutYnabWith ports.GetSetting` in `saveIngImportAccountsWith`).
- Server ohne YNAB-Ziel: `Budgeting.Domain.offGridText` (Rundung, `planMove`/`planAssignMany` mit `isOnlyInBb destination`) und `Validation.bookingAccountBbOwnedText` (`resolveLedgerBookingAccounts withoutYnab`, aus `tools.Push.IsNone`). Entschieden über das YNAB-Ziel statt den Schalter: beide Stellen hatten den Zielzustand schon in der Hand, und ohne Ziel rundet YNAB nichts; in der Produktion fällt das Ziel nur mit dem Schalter weg. Die Entscheidung bleibt `YnabTarget.explain`. Kein neuer YNAB-Aufruf an irgendeiner Stelle.

**Tests**: neu `src/Tests/WithoutYnabSurfaceTests.fs` (25: Root über das echte `State.update` mit `SettingsLoaded` Ok/Error und Ladezustand, `withoutYnabOf` je RemoteData, Kassenbuch samt Toast über `Ledger.State.update`, Spiegel im Hintergrund, Kopfzeile, Abruf-Karte, Budget, Historie, Kategorien, Einstellungen samt `SettingsLoaded` lädt die Konten und `QuickAddAccountSet`/`DefaultAccountSet` ohne Token). Server: `MoveMoneyTests`, `AssignManyTests` (Rundungssatz ohne Ziel), `LedgerBookingCaptureTests` (rein und Handler ohne Push, auch Übertrag), `IngSettingsTests` (rein und `saveIngImportAccountsWith` mit gesetztem Schalter), `LedgerTransferPairWithoutYnabTests` (Wiederherstellen mit offenem Ersatz nach dem Umschalten, In-Memory-DB), `LedgerCashBookingTests` (neuer Wortlaut). Browser: `[flow:nach-ohne-ynab]` in `scripts/nach-ohne-ynab.test.mjs` (neue Zeile in `FLOWS`): Übersicht, Abruf-Karte, Kassenbuch-Liste, Detail, Dialog „Betrag“, Budget, Menü, Historie mit Auswahl „Historie zeigen“, Kategorien-Formular und Einstellungen ohne „YNAB“ außer „Ohne YNAB seit“, kein `mirrorYnabBudget`-Aufruf, jeder Aufruf gemockt, Konto für Neue Buchung geändert (Fable.Remoting schickt die Id). `[flow:ohne-ynab]` in `scripts/settings-secrets.test.mjs` liest den Stand nach dem Umschalten jetzt in der Karte „Konten“ (FLOWS-Text nachgezogen). Bestehende Tests nur um den neuen Parameter ergänzt (`false` = heutiges Verhalten). Kein neues Pflichtfeld in `src/Shared`, keine Fixture betroffen. Keine Mutantenliste gelaufen.

**Iteration 2** (Verifier-FAIL in Iteration 1, likely-fixable): der neue Wortlaut steht jetzt als Literal in Adapter- und Handler-Tests: `quickAddAccountMissingText` und `quickAddAccountInvalidText` über `resolveQuickAddAccountWith`, `importAccountInvalidText` über `Server.Api.importTargetWith` (alle in `src/Tests/LedgerCashBookingTests.fs`), `NoBbMonthText` über das Lesen des Monats ohne Token (`src/Tests/BudgetingTests.fs`). Der Knopf „Jetzt spiegeln“ im leeren Zustand „Noch kein Konto“ hängt an der reinen Funktion `Ledger.View.emptyStateOffersMirror`, getestet für beide Schalterstände in `WithoutYnabSurfaceTests.fs`. Der Titel „In YNAB gelöscht, Neuanlage offen“ beim offenen Ersatz bleibt als Gruppe 1 (Hinweis Conductor). README-Sätze unverändert, die Delta- und Hand-Dateien aus Iteration 1 gelten weiter.

**Gate** (Iteration 2): `./verify.sh` endet mit `VERIFY: PASS (dotnet 7139 grün, node 465 grün, dotnet build, npm run build, guard:classes, guard:tokens grün)`. `npm run test:sweeps`: 57 grün, 0 rot.

**Nicht gebaut / offen**
- Die Rundungs-Verdrahtung `isOnlyInBb destination` in `moveMoneyIn`/`assignManyIn` hat keinen eigenen Handler-Test (ein Zugewiesen neben dem Raster lässt sich über die Befehle nicht herstellen); geprüft ist die reine Planung. Zeile für die Kann-Sammlung ynab-sync.
- [human-eye] Prüfliste: Einstellungen mit Schalter bei 412 px und am PC (Karte „Konten“ mit zwei Auswahlfeldern und „Ohne YNAB seit …“; wirkt die Karte vollständig?), Kassenbuch ohne „Jetzt spiegeln“ und ohne Spiegel-Stand in der Kopfzeile (vom Worker entschieden, nicht in der Liste der Task), Budget-Menü mit nur „Kategorien verwalten“ und Kategorien-Formular ohne Hinweise. Lokal per gesetzter Einstellung `without_ynab_since`, nicht in der Produktion.

**README-Deltas** (Dateien auch unter `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ynab-sync-hvgyk.*.iter-1.*`)
- ynab-sync: README_DELTA oben, neuer Bullet **Oberfläche ohne YNAB**, dazu eine Handänderung (unten). `npm run check:readme-delta -- --bc ynab-sync --delta ynab-sync-hvgyk.delta-ynab-sync.iter-1.json --hand ynab-sync-hvgyk.hand-ynab-sync.iter-1.md`: Exit 0, 1 Paar angewendet, „Ganz nachlesen: keine Einträge“.
- ledger: Delta `[]`, Handänderungen `ynab-sync-hvgyk.hand-ledger.iter-1.md` (8 Paare). Check mit `--hand`: Exit 0, „Ganz nachlesen: keine Einträge“.
- banking-import: Delta `[]`, Handänderungen `ynab-sync-hvgyk.hand-banking-import.iter-1.md` (1 Paar). Check mit `--hand`: Exit 0.
- budgeting: Delta `[]`, Handänderungen `ynab-sync-hvgyk.hand-budgeting.iter-1.md` (4 Paare). Check mit `--hand`: Exit 0, „Ganz nachlesen: keine Einträge“.

Handänderungen ynab-sync:
- ALT: Die Karte zeigt danach als Status (`role="status"`) „Ohne YNAB seit <Tag>“
  NEU: Danach steht dort die Karte „Konten“ (**Oberfläche ohne YNAB**, ynab-sync-hvgyk) und zeigt als Status (`role="status"`) „Ohne YNAB seit <Tag>“

Handänderungen ledger:
- ALT: einen offenen Ersatz mit „Der Ersatz ist in YNAB noch nicht bestätigt. Das geht erst wieder mit YNAB.“, und abgeglichen
  NEU: einen offenen Ersatz mit „Der Ersatz ist in YNAB noch nicht bestätigt. Das geht erst wieder mit YNAB.“ (nach dem Umschalten auf „ohne YNAB“ mit dem Satz aus `replacementPendingReasonFor`, ynab-sync-hvgyk), und abgeglichen
- ALT: dazu ein offener Ersatz („Der Ersatz ist in YNAB noch nicht bestätigt. Das geht erst wieder mit YNAB.“, `replacementPendingWithoutYnabReason`)
  NEU: dazu ein offener Ersatz („Der Ersatz ist in YNAB noch nicht bestätigt. Das geht erst wieder mit YNAB.“, `replacementPendingWithoutYnabReason`; nach dem Umschalten auf „ohne YNAB“ „Die Aufteilung ist nicht abgeschlossen. Verwerfen, Löschen und Wiederherstellen gehen deshalb nicht.“, `replacementPendingAfterYnabReason`, ynab-sync-hvgyk)
- ALT: Wiederherstellen mit „Der Ersatz ist in YNAB noch nicht bestätigt. Das geht erst wieder mit YNAB.“, `replacementPendingWithoutYnabReason`;
  NEU: Wiederherstellen mit „Der Ersatz ist in YNAB noch nicht bestätigt. Das geht erst wieder mit YNAB.“, `replacementPendingWithoutYnabReason`, nach dem Umschalten auf „ohne YNAB“ mit dem Satz aus `replacementPendingReasonFor`;
- ALT: ein offener Ersatz mit „Der Ersatz ist in YNAB noch nicht bestätigt. Das geht erst wieder mit YNAB.“, ledger-h5d2n;
  NEU: ein offener Ersatz mit „Der Ersatz ist in YNAB noch nicht bestätigt. Das geht erst wieder mit YNAB.“ (nach dem Umschalten auf „ohne YNAB“ mit dem Satz aus `replacementPendingReasonFor`, ynab-sync-hvgyk), ledger-h5d2n;
- ALT: darunter "Geht auch an YNAB. Bei einer importierten Buchung bleibt die Bank-Referenz erhalten."
  NEU: darunter "Geht auch an YNAB. Bei einer importierten Buchung bleibt die Bank-Referenz erhalten." (nach dem Umschalten auf „ohne YNAB“ nur der zweite Satz, ynab-sync-hvgyk)
- ALT: „Der Ersatz ist in YNAB noch nicht bestätigt. Erneut senden oder den Spiegel abwarten.“ und „Erneut senden“ (`categoryHintFor`)
  NEU: „Der Ersatz ist in YNAB noch nicht bestätigt. Erneut senden oder den Spiegel abwarten.“ und „Erneut senden“ (`categoryHintFor`; nach dem Umschalten auf „ohne YNAB“ mit dem Grund „Die Aufteilung ist nicht abgeschlossen. Verwerfen, Löschen und Wiederherstellen gehen deshalb nicht.“, ynab-sync-hvgyk)
- ALT: **Auslöser** (ADR 0014, `ledger-h4p6c`): manuell ("Jetzt spiegeln"), Frische-Kriterium
  NEU: **Auslöser** (ADR 0014, `ledger-h4p6c`; nach dem Umschalten auf „ohne YNAB“ keiner: kein Knopf, kein Lauf beim Seitenaufruf, ynab-sync-hvgyk): manuell ("Jetzt spiegeln"), Frische-Kriterium
- ALT: rechts „Jetzt spiegeln“, „Abrufen“
  NEU: rechts „Jetzt spiegeln“ (nach dem Umschalten auf „ohne YNAB“ fehlen der Knopf und der Stand des Spiegels, ynab-sync-hvgyk), „Abrufen“

Handänderungen banking-import:
- ALT: „Kein Import-Konto eingerichtet. Wähle es in den Settings unter YNAB aus.“
  NEU: „Kein Import-Konto eingerichtet. Wähle es in den Einstellungen aus.“ (seit ynab-sync-hvgyk ohne „unter YNAB“)

Handänderungen budgeting:
- ALT: Targets, In YNAB zugewiesen, Aus YNAB übernommen, die gewählte mit Haken
  NEU: Targets, In YNAB zugewiesen, Aus YNAB übernommen (nach dem Umschalten auf „ohne YNAB“ die beiden letzten nur, wenn die geladene Historie Einträge dieser Art hat, ynab-sync-hvgyk), die gewählte mit Haken
- ALT: trägt darunter den Satz "In YNAB noch sichtbar, dort ausblenden." (`DeactivatedNotice`).
  NEU: trägt darunter den Satz "In YNAB noch sichtbar, dort ausblenden." (`DeactivatedNotice`). Nach dem Umschalten auf „ohne YNAB“ (ynab-sync-hvgyk) fehlen dieser Satz und die beiden Hinweise zur Übertragung nach YNAB, und die Schalter „Aktiv“ enden ohne „Nur in BB, YNAB bleibt unverändert.“.
- ALT: der einmalige Lauf im Menü ⋮ der Budget-Seite, mit Bestätigung.
  NEU: der einmalige Lauf im Menü ⋮ der Budget-Seite, mit Bestätigung; nach dem Umschalten auf „ohne YNAB“ fehlen Menüpunkt und Dialog (`budgetMenuEntries`, ynab-sync-hvgyk).
- ALT: „Für diesen Monat hat BB keine Zahlen: Es gibt keinen Anker vor ihm und keinen YNAB-Stand.“
  NEU: „Für diesen Monat hat BB keine Zahlen: Es gibt keinen Anker vor ihm.“
