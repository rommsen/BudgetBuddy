---
id: ledger-p2hd0
title: "„<Nutzer> fragen“ löst „Lena fragen“ ab"
status: backlog
type: feature
context: ledger
created: 2026-12-22
completed:
depends_on: [infrastructure-hndrc]
blocks: [ledger-g6jy5, ledger-g47hp]
tags: [backend, frontend, multi-user, kassenbuch, rueckfrage, migration]
related_adrs: [0056, 0061, 0064, 0083, 0087]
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
