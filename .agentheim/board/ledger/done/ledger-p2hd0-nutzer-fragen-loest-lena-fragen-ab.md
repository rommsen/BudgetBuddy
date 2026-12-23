---
id: ledger-p2hd0
title: "„<Nutzer> fragen“ löst „Lena fragen“ ab"
status: done
type: feature
context: ledger
created: 2026-12-22
completed:
depends_on: [infrastructure-hndrc]
blocks: [ledger-g6jy5, ledger-g47hp]
tags: [backend, frontend, multi-user, kassenbuch, rueckfrage, migration]
related_adrs: [0056, 0061, 0064, 0083, 0087, 0122]
related_research: []
prior_art: [ledger-xfjcp, ledger-y54gr]
---

## Why
Heute hängt die Rückfrage an einem YNAB-Flag und kennt nur Lena.

## What
Ereignisse, Zustand und Migration nach dem Entwurf unten. `setLenaFlag`, `restoreFlag`, beide Stapelwege, `getLenaFlagSettings`, `saveLenaFlagColor` und die Einstellung `lena_flag_color` entfallen. Der Filter wird `QuestionFor: Guid option`, der Zähler eine Zahl je Nutzer.

### Entwurf: Rückfrage
**Empfehlung: Ereignisse im Stream der Buchung.** Streng nach ADR 0083 wäre sie Zustand, sie bewegt kein Geld. Die Lena-Fragen stehen aber schon im Log der Buchung, sonst zeigte die Historie alte Fragen und verschwiege neue. Das ADR der Task nennt die Ausnahme.

| Ereignis | Payload |
|---|---|
| `EntryQuestionAsked` | `questionId`, `askedUserId` |
| `EntryQuestionWithdrawn` | `questionId` |
| `EntryQuestionResolved` | `questionId` |
| `EntryQuestionReopened` (Rückgängig) | `questionId`, `askedUserId`, `askedByUserId`, `askedAt` |

- Der Fragende ist der Actor von `Asked`. `Reopened` trägt ihn, sonst würde Lena durch ihr eigenes Rückgängig zur Fragenden.
- `questionId` (neu gegenüber dem Vorschlag des tactical-modeler) hält eine wieder geöffnete Frage dieselbe. Eine gemeldete Frage wird so nach „Erledigt, Rückgängig“ nicht noch einmal gemeldet.
- Namen stehen nicht in der Payload, die Anzeige schlägt sie nach. Der tactical-modeler wollte Name und Id nach ADR 0083. Da nie gelöscht wird, reicht die Id wie bei `actor_ref`. Die Abweichung steht im ADR der Task.

**Zustand:** `Entry.OpenQuestion: { QuestionId; AskedUserId; AskedByUserId; AskedAt } option`, vier Spalten an `ledger_entries`. `FlagColor` und `FlagName` tragen nur noch „Markiert“.

**Regeln**
- Einen anderen fragen ersetzt die offene Frage in einem Ereignis. Denselben noch einmal: kein Ereignis.
- Sich selbst fragen: abgelehnt, die Auswahl zeigt den eigenen Namen nicht.
- „Erledigt“ nur durch den Gefragten, alle anderen haben „Zurücknehmen“. Das ist eine Fachregel, kein Schutz.
- „Erledigt“, „Zurücknehmen“ und „Rückgängig“ nennen die erwartete `questionId`. Hat inzwischen jemand umgefragt: Ablehnung. `restoreFlag` überschreibt heute ungeprüft (`CommandHandlers.fs:2236`). Rückgängig nennt nur die frühere Id, die Daten liest der Server aus dem Log.
- Gelöschte, verworfene, zusammengelegte und zurückgehaltene Buchungen: abgelehnt wie heute (`CommandHandlers.fs:2174-2176`). Eine offene Frage bleibt im Zustand, Liste und Zähler blenden sie aus.
- Der Prüfvermerk ist unabhängig. Bei einem Übertrag hängt die Frage an einer Seite.

**Migration: `apply` deutet alte Flags, keine neuen Ereignisse.** Gilt für `EntryObservedInYnab`, `EntryImportedFromComdirect`, `EntryFlagChangeObservedInYnab`, `EntryFlagChangedInBb`:
- Neuer Flag-Name deutet als „Lena“: Frage von Roman an Lena, `AskedAt` = Ereigniszeit, `questionId` = Id der Buchung. Ein vorher gesetztes fremdes Flag bleibt stehen.
- Jeder andere neue Stand: Flag = neuer Stand, eine Frage aus einem Lena-Flag endet.

**Ein reines SQL-UPDATE der Spalten bricht Replay = Zustand:**
1. Markiert, dann Lena: Die Spalten kennen nur „Lena“, das orange Flag steht nur im Log.
2. `isLenaFlagName` trimmt jeden Leerraum (`Ledger/Domain.fs:321`), die SQL-Klausel nur vier Zeichen (`Persistence.fs:2191`).
3. Gelöschte Buchungen, falls das UPDATE sie auslässt.

Deshalb beim Start einmal das Log falten und Flag- und Frage-Spalten schreiben, in einer Transaktion mit Marke in `ledger_migrations` (Muster `migrateSplitTransferTargetsOn`, `Persistence.fs:796` ff.). Danach diese Spalten gegen `replayAllOn` vergleichen, bei Abweichung Start abbrechen.

**Gegen neue Ereignisse beim Start:** Ein Ereignis nach dem Ersetzen einer Gegenbuchung sperrt dessen Rückgängig, weil es das jüngste am Import sein muss (`Ledger/Domain.fs:1718`). Dazu ein falsches Fragedatum und Meldungen für den Bestand.

**Rollback:** Alter Code kennt die neuen Ereignistypen nicht. Vor dem Deploy von ledger-p2hd0 („<Nutzer> fragen“) `scripts/backup-db.sh backup`. infrastructure-dt2ta (Nutzer und Urheber) und infrastructure-hndrc („Wer bist du?“) lassen sich zurückdrehen, denn der heutige Code liest `UserInBb` mit jeder Referenz (`Ledger/Events.fs:2613`).

## Acceptance criteria
- [ ] GIVEN eine offene Lena-Frage von vor der Umstellung THEN ist sie danach eine offene Frage von Roman an Lena, mit dem Datum des Flags.
- [ ] GIVEN Markiert, dann Lena im Log THEN ist die Frage offen und „Markiert“ steht wieder da.
- [ ] GIVEN ein Log mit allen vier Flag-Ereignissen, Rückgängig auf Lena, gelöschter Buchung, Flag-Name mit Leerraum und offenem Flag-Fehlschlag THEN ist der Zustand nach der Migration gleich dem Replay; ein zweiter Start ändert nichts; eine Abweichung bricht den Start ab. `events` bekommt keine Zeile.
- [ ] Höchstens eine offene Frage je Buchung: einen anderen fragen ersetzt, denselben fragen schreibt nichts, sich selbst fragen wird abgelehnt.
- [ ] Der Gefragte sieht „Erledigt“, alle anderen „Zurücknehmen“; beides mit Rückgängig. GIVEN jemand hat inzwischen umgefragt THEN wird der Befehl mit Grund abgelehnt, die neue Frage bleibt.
- [ ] GIVEN Rückgängig nach „Erledigt“ THEN gilt die Frage mit gleichem Fragenden, Zeitpunkt und gleicher `questionId`.
- [ ] Fragen und Zurücknehmen für eine Auswahl, mit gemeinsamem Rückgängig, je Buchung ein Ereignis.
- [ ] Fragen, Erledigen und Zurücknehmen lassen Prüfvermerk, Kategorie und fremde Flags unberührt.
- [ ] Alte Historien-Sätze („Lena gefragt“) bleiben lesbar, neue nennen den Namen.
- [ ] `lena_flag_color` ist einmal gelöscht (Muster `removeSettingsOnceOn`), kein Code liest sie.
- [ ] `npm run skizze:vergleich -- ledger-p2hd0` endet mit Exit 0, Abweichungen nur die genannten.
- [ ] Mit zwei Nutzern steht „<Name> fragen“ am Knopf, ab drei öffnet „Fragen“ eine Auswahl; Taste L und Sammelaktion folgen derselben Regel.
- [ ] Filter „An dich“ und „An <Name>“ am PC als Chips, am Handy im Filter-Sheet; die Zeilenmarke sagt, an wen die Frage geht.
- [ ] Das Symbol nutzt das Token `--color-question` aus der Skizze.
- [ ] Ein ADR (ledger) löst 0056, 0061 und 0064 ab.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`.

## Notes
Entscheidungen Roman, 2026-12-22: Nutzer ohne Login, Rechte und Passwort. Nur zuweisen, ohne Fragetext und Antwort. Nachricht 5 Minuten nach der letzten Frage, nur Name und Zahl. Skizzen vor dem Bau.

Skizze von Roman freigegeben am 2026-12-22. Skizzen: `design/skizzen/ledger-p2hd0/` (`kassenbuch-dich`, `kassenbuch-gefragt`, `kassenbuch-drei`). Vor dem Deploy: Sicherung der Datenbank und Zahl der offenen Lena-Flags auf einer Kopie prüfen.

Dateien: `Shared/{Domain,Api}.fs`, `Server/Ledger/{Events,Domain,CommandHandlers,Persistence,QueryHandlers}.fs`, `Server/{Api,Validation,Persistence,Program}.fs`, `Client/Components/Ledger/*`, `Client/Components/Settings/*`, `Client/Components/Overview/*` (Zähler, Marke), `Client/DesignSystem/{Badge,MultiSelect,Icons}.fs`, `Client/styles.css`, `LedgerLenaFlag*Tests.fs`, `scripts/ledger-lena.test.mjs`, `scripts/layout-states.mjs` und elf Stellen mit `getLenaFlagSettings` in `scripts/`. Größte Task der Reihe.

## Outcome

„<Name> fragen“ löst „Lena fragen“ ab. Je Buchung ist höchstens eine Frage offen (`Entry.OpenQuestion`), geschrieben als `EntryQuestionAsked`, `EntryQuestionWithdrawn`, `EntryQuestionResolved` und `EntryQuestionReopened` im Strom der Buchung. `setLenaFlag`, `restoreFlag`, beide Stapelwege, `getLenaFlagSettings`, `saveLenaFlagColor` und `lena_flag_color` sind weg.

**Wo**
- Server: `src/Server/Ledger/{Events,Domain,CommandHandlers,Persistence,QueryHandlers}.fs`, `src/Server/{Api,Persistence,Program}.fs`, Verträge in `src/Shared/{Domain,Api}.fs`.
- Client: `src/Client/Components/Ledger/{Types,State,View}.fs`, `Components/Overview`, `Components/Settings`, Bausteine `Detail.question`, `Detail.questionAsked`, `Detail.AskMenu`, `Badge.questionMark`, Token `--color-question`.
- Styleguide auf die Rückfrage umgestellt (`standards/frontend/styleguide.md`).

**Umstellung beim Start** (`migrateLenaFlagsToQuestionsOn`): faltet das Log, schreibt die Spalten für Flag und Frage, vergleicht mit dem Replay, eine Transaktion mit Marke. Belegt in `LedgerQuestionMigrationTests`: alle vier Flag-Ereignisse, Markiert dann Lena, Rückgängig auf Lena, gelöschte Buchung, Name mit Leerraum, offener Flag-Fehlschlag, zweiter Start ohne Änderung, Abbruch bei Abweichung in beide Richtungen, `events` unverändert. Nur mit künstlichen Daten geprüft, nie an der echten Datenbank.

**Gate:** `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-p2hd0.gate.log`, `VERIFY: PASS` (dotnet 7090 grün, 4 übersprungen mit „requires .env“, node 555 grün). Danach keine Datei im Worktree geändert. Sweeps nicht gelaufen (nach dem Review-Lauf fällig, sichtbare UI-Änderung). `npm run skizze:vergleich -- ledger-p2hd0`: Exit 0, keine Unterschiede.

**Zum Ablauf:** Der größte Teil stammt vom abgebrochenen ersten Lauf (Commit 192b0ade). In diesem Lauf nachgezogen: Test der Schreib-Sperre für den Stapel, Fehler in `scripts/remoting-roundtrip.test.mjs` (prüfte einen gültigen Wert als Ablehnung), Berliner Kalendertag in `scripts/ledger-question.test.mjs`, Styleguide, ADR, README-Deltas, Bilder. Für die Tests des ersten Laufs ist nicht belegt, dass jeder vor dem Code rot war.

**Gelöschte Tests mit Bugbezug** (`LedgerLenaFlag*Tests.fs`, `scripts/ledger-lena.test.mjs`)
- ledger-kfd5m (Schreib-Sperre), einzeln: `LedgerQuestionTests`, „Fragen während die Schreib-Sperre gehalten ist …“. Stapel: „Fragen für eine Auswahl während die Schreib-Sperre …“, neu. Gegenprobe nur für den Stapel gelaufen: ohne `WriteGuard.exclusive` in `changeQuestionBatch` rot, danach wieder grün. Für die Einzelbefehle ist die Gegenprobe offen.
- ledger-vq2g8 (Ladefehler der Lena-Farbe) und banking-import-vwhfm (Fehler beim Speichern der Farbe): die Funktion gibt es nicht mehr. Der ähnliche Fall „Nutzer nicht geladen“ steht in `LedgerQuestionClientTests`.
- ledger-p4n7c (Befehle schreiben nur das BB-Ereignis): die Prüfungen der Ereignistypen in `LedgerQuestionTests`.
- ledger-enjex (der Knopf ist die Bestätigung, kein Toast) und ledger-d9z3n („Filter löschen“ nimmt den Filter mit): `LedgerQuestionClientTests`.

**Entscheidungen, die Skizze und Task offenließen**
1. Wer gefragt ist, kann zurückfragen („Lena fragen“ neben „Erledigt“), das ersetzt die Frage. Grund: sonst müsste er erst erledigen.
2. Nach „fragen“ wechselt nur der Knopf und leuchtet. Hat die Frage eine andere ersetzt oder ist sie zu, steht der Satz mit „Rückgängig“ darunter. Grund: Muster aus ledger-enjex, und ein Zurücknehmen stellte die ersetzte Frage nicht wieder her.
3. Eine fehlende Antwort steht gelb, eine Ablehnung rot, beide lesen die Buchung neu.
4. Durchgehen: an dich als Textzeile „Lena fragt dich“ mit Link „Erledigt“ statt des Blocks aus dem Detail, damit „Passt, weiter“ die einzige Hauptaktion bleibt. Das Öffnen der Auswahl und „Frage zurücknehmen“ lassen die Karte stehen, nach der Wahl eines Nutzers geht es weiter.
5. Taste L nimmt in der Liste keine Frage zurück (im Durchgehen schon, wie vorher), ab drei Nutzern öffnet sie die Auswahl. In der Auswahl wandern ↑ und ↓, Esc schließt.
6. Auswahl-Leiste am PC: die Nutzer stehen in einem Popover über dem Knopf. Am Handy klappen sie unter den Knöpfen auf.
7. „Frage zurücknehmen“ für eine Auswahl lässt Fragen an den Nutzer selbst offen, sie zählen als „ohne Änderung“.
8. „An dich“ und „An <Name>“ schließen sich aus, es gilt höchstens ein solcher Filter.
9. Übersicht: je Gefragtem ein Eintrag, der eigene zuerst („2 Fragen an dich offen“). Er führt zum Filter; die eigentliche Ansicht „Fragen an dich“ bleibt bei ledger-g6jy5.
10. Solange die Liste der Nutzer fehlt, ist „fragen“ gesperrt und nennt den Grund.

**Werkzeug geändert:** `scripts/skizze-vergleich.mjs` vergleicht nur die sichtbaren Elemente, wenn die Skizze eine Kennung sichtbar und unsichtbar trägt (PC- und Handy-Fassung in einer Datei), und eine nirgends sichtbare darf in BB fehlen. Das lockert den Vergleich, der Exit 0 oben beruht darauf. Bitte im Verifier mit ansehen, Tests in `scripts/skizze-vergleich.test.mjs`. In `vergleich.mjs` verliert die Umgebung in BB ihre Kennungen, und am Knopf „Erledigt“ fallen die Klassen für gesperrt vor dem Messen weg.

**Bilder** (erfundene Daten, 412 und 1440 px): `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-p2hd0-shots/`, darunter `kassenbuch-dich-historie-*` mit offener Historie.

**Für den Conductor**
- ADR 0056, 0061 und 0064: `status: superseded`, `superseded_by: [0122]` (0061 und 0064 haben das Feld noch nicht). ADR 0087 Punkt 8 (Flag-Farbe aus `lena_flag_color`) bekommt einen Nachtrag mit Verweis auf 0122, ADR 0083 einen Hinweis auf die Ausnahme.
- `CLAUDE.md` Zeile 16 („Lena fragen: setzt an der Buchung ein Flag …“) und `.claude/rules/semantic-messaging.md` Zeile 9 (`restoreFlagBatch` als Beispiel) sind überholt. Beide habe ich nicht geändert, das entscheidet Roman.
- Vor dem Deploy `scripts/backup-db.sh backup` und die Zahl der offenen Lena-Flags auf einer Kopie prüfen. Älterer Code kennt die neuen Ereignistypen nicht.
- Weitere README-Deltas, alle Exit 0: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-p2hd0.delta-infrastructure.iter-1.json`, `…delta-design-system.iter-1.json`, `…delta-banking-import.iter-1.json`, `…delta-ynab-sync.iter-1.json`.
- Das ledger-Delta braucht `--hand` mit den Paaren unten, geprüft mit Exit 0.

**Ganz nachlesen (Prüfung 7, ledger):** nachgezogen: RückfrageStellen, RückfrageFürAuswahl, Lesen für eine Auswahl, `EntryFlagChangeObservedInYnab`, `EntryImportedFromComdirect`, `EntryFlagChangedInBb`. Passt (nennt weder Lena noch Rückfrage): PrüfvermerkFürAuswahlSetzen, SplitSetzen, KategorieFürAuswahlSetzen, BuchungLöschen, WartendeVerwerfen, EntryHeldAsPossibleDuplicate, `EntryDetailsChangeObservedInYnab`, `ValuationRecorded`.

**Handänderungen ledger-README**
- ALT: Die beiden anderen (Zurückschreiben nach YNAB gescheitert mit Grund, Baseline-Farbe und Baseline-Name, bzw. angekommen) schrieb BB bis ledger-cmd1j, seitdem nur lesbar (ADR 0119).
  NEU: Geschrieben bis ledger-p2hd0, seitdem nur lesbar. Die beiden anderen (Zurückschreiben nach YNAB gescheitert mit Grund, Baseline-Farbe und Baseline-Name, bzw. angekommen) schrieb BB bis ledger-cmd1j, seitdem nur lesbar (ADR 0119).
- ALT: - *LenaFragen*: `Ledger.CommandHandlers.setLenaFlag` (`AssignLena` oder `WithdrawLena`, Farbe aus `lena_flag_color`) und `restoreFlag` (Vorzustand), API `setLenaFlag`, `restoreFlag` (ADR 0056, `ledger-xfjcp`). Unter der Schreib-Sperre `EntryFlagChangedInBb`; bis ledger-cmd1j folgte der PUT nach YNAB, „Erneut senden“ lief über `retryFlagWriteBack` (entfallen, ADR 0119). Die Einstellung liegt in `SettingsApi.getLenaFlagSettings` und `saveLenaFlagColor` (Vorschlag: Farbe der jüngsten Buchung mit Flag-Name "Lena", aus den bis ledger-wy10y gespiegelten).
  NEU: - *RückfrageStellen* (`askUser`), *RückfrageErledigen* (`resolveQuestion`), *RückfrageZurücknehmen* (`withdrawQuestion`), *RückfrageRückgängig* (`undoQuestion`): `Ledger.CommandHandlers`, API unter denselben Namen (ledger-p2hd0, ADR 0122). Der Nutzer der Anfrage ist der Actor. `resolveQuestion` und `withdrawQuestion` nennen die erwartete Frage, `undoQuestion` erwartete und frühere Id (`QuestionUndo`); die frühere Frage liest der Server aus dem Log der Buchung (`questionInLog`). Ablehnungen: sich selbst, ein unbekannter Nutzer, eine unbekannte, gelöschte oder wartende Buchung, eine inzwischen andere Frage, „Erledigt“ durch einen anderen als den Gefragten, „Zurücknehmen“ durch den Gefragten. Unter der Schreib-Sperre höchstens ein Ereignis; Antwort `QuestionOutcome` (offene Frage und Weg zurück, ohne Änderung kein Weg zurück).
- ALT: - *LenaFragenFürAuswahl*: `Ledger.CommandHandlers.setLenaFlagBatch` (Auswahl wie `setReviewMarkBatch`, Ziel `AssignLena` oder `WithdrawLena`, Farbe aus `lena_flag_color`; ohne gültige Farbe wird `AssignLena` für den ganzen Stapel abgelehnt) und `restoreFlagBatch` (Vorzustand je Buchung), API `setLenaFlagBatch`, `restoreFlagBatch` (ledger-y54gr, ADR 0050/0056). Ein `EntryFlagChangedInBb` je geänderter Buchung, alle in einem Schreiben unter der Schreib-Sperre; bis ledger-cmd1j folgte EIN PATCH an YNAB (entfallen, ADR 0119). Antwort `FlagBatchOutcome` (`Changed` mit dem Vorzustand je Buchung, `UnchangedCount`, `FailedCount` für gelöschte oder unbekannte Buchungen).
  NEU: - *RückfrageFürAuswahl*: `Ledger.CommandHandlers.askUserBatch` und `withdrawQuestionBatch` (Auswahl wie `setReviewMarkBatch`) sowie `undoQuestionBatch` (je Buchung ein `QuestionUndo`), API unter denselben Namen (ledger-p2hd0, ADR 0122). Ein Ereignis je geänderter Buchung, alle in einem Schreiben unter der Schreib-Sperre. Sich selbst oder einen unbekannten Nutzer zu fragen lehnt den ganzen Stapel ab. Antwort `QuestionBatchOutcome` (`Changed` mit neuer Frage und Weg zurück je Buchung, `UnchangedCount`, `HeldCount` für wartende, `FailedCount` für gelöschte, unbekannte oder beim „Rückgängig“ inzwischen umgefragte).
- ALT: `setEntryCategoryBatch`, `setLenaFlagBatch`, `restoreFlagBatch`) laden die Buchungen der Auswahl einmal (`Ledger.Persistence.loadEntries`), nicht je Buchung;
  NEU: `setEntryCategoryBatch`, `askUserBatch`, `withdrawQuestionBatch`, `undoQuestionBatch`) laden die Buchungen der Auswahl einmal (`Ledger.Persistence.loadEntries`), `undoQuestionBatch` ebenso die Historien (`loadEventsForEntries`), nicht je Buchung;
- ALT:   roh. Die Deutung (*Rückfrage Lena*, *Markiert*, kein Flag) sitzt im Lesepfad, nicht im
  NEU:   roh. Den Namen „Lena“ deutet `apply` als Rückfrage (ledger-p2hd0), *Markiert* oder kein Flag der Lesepfad, nicht das
- ALT:   optional `flagColor` und `flagName` (Schema-Version 2, Schlüssel nur bei Rückfrage Lena
  NEU:   optional `flagColor` und `flagName` (Schema-Version 2, Schlüssel nur bei „Lena fragen“
- ALT:   beim Import, Name "Lena"): die Buchung entsteht sofort als *Rückfrage Lena*, ohne
  NEU:   beim Import, Name "Lena", seit ADR 0093 nicht mehr geschrieben): `apply` liest das als Frage von Roman an Lena, ohne
- ALT:   (ADR 0064). Historie: "Lena gefragt beim Import".
  NEU:   (ADR 0122). Historie: "Lena gefragt beim Import".
- ALT: - `EntryFlagChangedInBb`: das Flag wurde in BB geändert (ADR 0056 Punkt 2). Payload `OldFlagColor`,
  NEU: - `EntryFlagChangedInBb`: das Flag wurde in BB geändert, geschrieben bis ledger-p2hd0, seitdem nur lesbar. Payload `OldFlagColor`,
- ALT:   `OldFlagName`, `NewFlagColor`, `NewFlagName` (roh). Ein Typ für "Lena fragen", "Rückfrage
  NEU:   `OldFlagName`, `NewFlagColor`, `NewFlagName` (roh). Ein Typ für das damalige „Lena fragen“, sein
- ALT:   zurücknehmen" und "Rückgängig". Schema-Version 1, Actor `UserInBb`. Setzt `Entry.FlagColor/FlagName`
  NEU:   Zurücknehmen und sein Rückgängig. Schema-Version 1, Actor `UserInBb`. Setzt `Entry.FlagColor/FlagName`, beim Namen „Lena“ stattdessen `Entry.OpenQuestion`,
- ALT: Import-Prüfung, Memo, Knopf „Geprüft“ bzw. „Als ungeprüft markieren“, „Lena fragen“, Herkunft und die
  NEU: Import-Prüfung, Memo, Knopf „Geprüft“ bzw. „Als ungeprüft markieren“, die offene Frage und „<Name> fragen“, Herkunft und die
- ALT: **Rückfrage an Lena** heißt in der Oberfläche "Lena fragen", nicht "Flag setzen": fachlich
  NEU: **Die Rückfrage** heißt in der Oberfläche „Lena fragen“ (mit dem Namen des Nutzers, ab drei Nutzern „Fragen“): fachlich
- ALT: weist Roman die Buchung einer Person zu, das Flag an der Buchung ist die Umsetzung dahinter (bis ADR 0119 das Flag in YNAB). Weiter
  NEU: weist ein Nutzer die Buchung einem anderen zu; bis ledger-p2hd0 stand dahinter ein Flag, seitdem eigene Ereignisse (ADR 0122). Weiter
- ALT: gedachte Formen (Benachrichtigung, eine Sicht "Für mich" für Lena) liegen in
  NEU: gedachte Formen kommen später: „Fragen an dich“ in der Übersicht mit ledger-g6jy5, die Nachricht über ntfy mit
- ALT: `ledger-xfjcp`.
  NEU: `ledger-g47hp`.
- ALT:   steht: Chip "Zu prüfen (n)", Punkt am linken Zeilenrand, Kennzeichen *Rückfrage Lena*
  NEU:   steht: Chip "Zu prüfen (n)", Punkt am linken Zeilenrand, Kennzeichen der Rückfrage
- ALT:   sonst "Flag in BB geändert".
  NEU:   sonst "Flag in BB geändert". Seit ledger-p2hd0 schreiben Fragen `EntryQuestionAsked` und die drei Geschwister, Payload unter „Key events“.
- ALT: Ebenso trägt das Laden der Lena-Farbe im Kassenbuch eine Lade-Nummer (`LenaFlagGeneration`, `startLenaFlagLoad`). `syncNavAccounts` reicht
  NEU: `syncNavAccounts` reicht
- ALT: Start über `startAccounts`), die Lena-Farbe an die Nummer der Zu-tun-Quellen (`TodoSourcesRequest`, gleicher Ladezug wie Abruf-Historie und ING-Einstellungen). Übernimmt
  NEU: Start über `startAccounts`). Übernimmt
- ALT: ein gescheiterter Befehl zu Prüfvermerk, Kategorie, Flag, Memo oder Betrag
  NEU: ein gescheiterter Befehl zu Prüfvermerk, Kategorie, Rückfrage, Memo oder Betrag
- ALT: Alle Einzelwege (Kategorie, Übertrag, Split, Split mit Betrag, Flag, Memo,
  NEU: Alle Einzelwege (Kategorie, Übertrag, Split, Split mit Betrag, Rückfrage, Memo,
- ALT: außer eine Lena-Marke oder ein Zustandswort
  NEU: außer die Marke der Rückfrage oder ein Zustandswort

### Nach dem Review-Lauf (2026-12-23)

- Abweichung von der Skizze: Der Zeitpunkt im Block „<Name> fragt dich“ steht in `text-secondary` statt `text-muted`. Auf der getönten Fläche hatte `text-muted` nur 4,00:1. `npm run skizze:vergleich` meldet das nicht, der Zeitpunkt trägt keine `data-testid`.
- Ab drei Nutzern trägt jeder Knopf „Fragen“ den Pfeil und den Menü-Zustand, nicht nur der im Detail.
- Vor dem Deploy: Sicherung, dann den ganzen Serverstart auf einer Kopie der Datenbank laufen lassen. Er meldet die Zahl der geänderten Buchungen und offenen Fragen und bricht ab, wenn Log und Zustand nicht zusammenpassen.
