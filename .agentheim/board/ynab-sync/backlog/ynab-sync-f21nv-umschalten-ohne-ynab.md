---
id: ynab-sync-f21nv
title: "Umschalten auf „ohne YNAB“ in den Einstellungen: Rückfrage wie „Bank trennen?“, letzter Spiegel-Lauf, in YNAB ausgeblendete Kategorien deaktivieren und danach sichtbar, bei Fehlschlag Ausweg ohne letzten Abruf (Etappe 4 Punkt 7, Teil 2)"
status: backlog
type: feature
context: ynab-sync
created: 2026-12-11
completed:
depends_on: [ynab-sync-t62zr]
blocks: [ynab-sync-hvgyk]
tags: [etappe-4, ohne-ynab, schalter, client, server]
related_adrs: [0106, 0112, 0083, 0088]
related_research: []
prior_art: [ynab-sync-t62zr]
---

## Why
Etappe 4 Punkt 7. `ynab-sync-t62zr` hat die Entscheidung „ohne YNAB“ gebaut (Einstellung `without_ynab_since`,
`YnabTarget.WithoutYnabSettingKey`) und jede YNAB-Stelle daran gehängt, setzt sie aber nirgends. Diese Task gibt Roman
den einen Knopf dafür. Es gibt keinen Rückweg (Roman, 2026-12-10).

Entscheidungen Roman (2026-12-11):
- Ort: Einstellungen, in der Karte „YNAB Verbindung“, mit Rückfrage, die sagt, dass es keinen Rückweg gibt.
- Scheitert der letzte Spiegel-Lauf, wird nicht umgeschaltet; BB zeigt den Grund und bietet „Ohne letzten Abruf
  umschalten“ an (nach dem 2. Februar ist YNAB sicher nicht mehr erreichbar).
- In YNAB ausgeblendete Kategorien werden beim Umschalten in BB deaktiviert (Fahrplan Etappe 4 Punkt 2).
- Der Token bleibt gespeichert, bis der Rückbau ihn entfernt.

Entscheidungen Roman (2026-12-12, beim Verfeinern):
- Mit dem Umschalten filtert „in YNAB ausgeblendet“ nichts mehr. Heute blendet BB diese Kategorien auf der Seite
  Kategorien (`CategoryList.categoryPageGroups`), im Picker (Abschnitt „ausgeblendet“), auf der Budget-Seite und bei
  Bob (`Ledger/Bot/Domain.fs`) aus. Danach stehen sie als in BB deaktiviert da und lassen sich wieder aktivieren; eine
  mit Geld bleibt aktiv und ist sichtbar. Sonst blieben sie unsichtbar, auch mit Geld, und Roman käme nie wieder an sie.
- Die Rückfrage läuft wie „Bank trennen?“ der Karte Comdirect: Bestätigen schließt sie, der auslösende Knopf trägt den
  Lauf. Keine neue DS-Variante (`BottomSheet.confirmDanger` hat weder `IsBusy` noch einen Platz für einen Fehler).

## What
### Server
- Befehl `leaveYnab` (Weg nach `rules/semantic-messaging.md`) mit einem Schalter `withLastMirror: bool`:
  1. Ist „ohne YNAB“ schon gesetzt: nichts tun, Ergebnis „schon ohne YNAB seit <Datum>“ mit dem ersten Zeitpunkt.
  2. Nur mit `withLastMirror`: ein letzter Spiegel-Lauf über `mirrorYnabBudgetWith` (der Weg von „Jetzt spiegeln“,
     mit Einzel-Flug-Schutz `runMirrorGuarded`). Scheitert er, wird nichts gesetzt, nichts deaktiviert, kein Merkmal
     geändert; das Ergebnis trägt den Grund.
  3. Jede Kategorie und Gruppe der Kategorienliste mit `HiddenInYnab` (nicht `DeletedInYnab`, nicht intern, nicht
     „Credit Card Payments“), die in BB noch aktiv ist, wird deaktiviert, mit denselben Prüfungen und Schreibzugriffen
     wie auf der Seite Kategorien (`deactivationCheck` mit Verfügbar aus dem Stand des laufenden Monats und BBs Soll
     der künftigen Monate; für Gruppen der Weg von `setCategoryGroupActiveWith`). Lehnt die Prüfung ab (Geld, kein Stand
     des laufenden Monats, künftige Monate nicht lesbar), bleibt die Kategorie aktiv und steht mit Name und Grund im
     Ergebnis. `setCategoryActiveWith` selbst passt nicht: es sucht in `categoryPageGroups`, die ausgeblendete
     Kategorien gerade herausfiltert, und fände keine.
  4. In einem Schritt (eine Transaktion): `hidden_in_ynab` in der Kategorienliste für alle Gruppen und Kategorien auf 0
     und „ohne YNAB“ mit dem Zeitpunkt der injizierten Uhr setzen. Weil der Spiegel mit dem Schalter nicht mehr läuft,
     schreibt niemand das Merkmal wieder; jede Stelle, die heute nach ihm filtert, zeigt die Kategorien dann von selbst,
     als deaktiviert (BBs Zustand `Deactivated`) oder, bei Geld, als aktiv.
- Ohne letzten Abruf (`withLastMirror = false`) laufen Schritt 1, 3 und 4: deaktiviert wird nach den Merkmalen aus dem
  letzten gelungenen Spiegel-Lauf, denn das braucht YNAB nicht. (Bisher stand hier „überspringt Schritt 3“. Mit dem
  wegfallenden Filter stünden die ausgeblendeten Kategorien dann aktiv in jeder Liste.) Der Client bietet diesen Weg nur
  nach einem gescheiterten Lauf an; der Server prüft das nicht.
- Sperre: eine eigene Sperre für `leaveYnab`, so gebaut wie `CategoryCommandGuard`, aber eine andere Instanz. Zwei
  Aufrufe gleichzeitig ergeben einen Lauf, der zweite sieht danach Schritt 1. `CategoryCommandGuard` ist ein
  `SemaphoreSlim(1,1)` und nicht wiedereintrittsfähig: wer die Deaktivierung innerhalb von `CategoryCommandGuard.exclusive`
  aufruft, darf nicht selbst schon darin stehen. Das Deaktivieren in Schritt 3 hält `CategoryCommandGuard`, damit es nicht
  mit einem Befehl der Seite Kategorien kollidiert.
- Shared: Endpoint `leaveYnab: bool -> Async<Result<LeaveYnabResult, string>>` in der Settings-API (oder wo der Worker es
  nach `src/Shared/Api.fs` passender findet). `LeaveYnabResult` trägt den Zeitpunkt, ob es schon vorher gesetzt war, und
  die aktiv gebliebenen Kategorien und Gruppen mit Name und Grund. Neues Feld `WithoutYnabSince: DateTime option` in
  `AppSettingsView`. Pipeline-Test, Negativtabelle (`RemotingEndpointNegativeTests`) und Playwright-Fixtures in
  `scripts/*.test.mjs` im selben Schritt (CLAUDE.md, Laufzeitfallen). Live-Anschluss im Strukturwächter (`apiWirings`)
  mit Mutante (Test-Doktrin Punkt 3).

### Client (Einstellungen, Karte „YNAB Verbindung“)
- Unten in der Karte ein Knopf „Ohne YNAB weiter“ (`Button.DangerOutline`), im Lesemodus der Karte, so platziert und
  verdrahtet wie „Bank trennen“ in der Karte Comdirect (`src/Client/Components/Settings/View.fs` um 596 bis 630).
- Klick öffnet im Fluss der Karte `BottomSheet.confirmDanger` in einem `pt-3`-Block, am Handy und am PC:
  - Titel „Ohne YNAB weiter?“, Text: „BB holt ein letztes Mal alles aus YNAB, deaktiviert die in YNAB ausgeblendeten
    Kategorien und schreibt danach nichts mehr nach YNAB. Das lässt sich nicht zurücknehmen.“
  - Bestätigen-Text „Ohne YNAB weiter“, `ReturnFocus` auf den Knopf der Karte.
- Bestätigen schließt die Rückfrage; der Knopf „Ohne YNAB weiter“ bleibt stehen und trägt den Lauf (`IsBusy`,
  fokussierbar), ein zweiter Klick schickt nichts.
- Scheitert der Lauf: der Grund steht in der Karte als `ErrorDisplay.cardCompact` (wie `bankDisconnectNote` mit
  `SettingsNote.Failed`, kein Toast, `rules/task-ui-vorgaben.md`). Der Knopf heißt jetzt „Ohne letzten Abruf umschalten“
  und öffnet eine zweite Rückfrage `confirmDanger`: Titel „Ohne letzten Abruf umschalten?“, Text: „BB konnte YNAB nicht
  erreichen. BB schaltet ohne letzten Abruf um, deaktiviert die in YNAB ausgeblendeten Kategorien nach dem letzten
  Stand und schreibt danach nichts mehr nach YNAB. Das lässt sich nicht zurücknehmen.“, Bestätigen-Text „Umschalten“.
  Danach derselbe Ablauf mit `withLastMirror = false`. Scheitert auch dieser Aufruf (Server oder Netz), steht der Grund
  wieder als `cardCompact`, der Knopf bleibt „Ohne letzten Abruf umschalten“.
- Gelingt es: Die Einstellungen werden neu geladen. Die Karte zeigt „Ohne YNAB seit <Datum>“ (Datum nach Berliner
  Kalender, deutsches Format) und, falls Kategorien aktiv blieben, darunter „Aktiv geblieben:“ mit je einer Zeile
  „<Name>: <Grund>“. Diese Liste steht nur direkt nach dem Umschalten in der Karte, sie wird nicht gespeichert.
- Ist „ohne YNAB“ gesetzt (`WithoutYnabSince` in `AppSettingsView`), zeigt die Karte diesen Stand ohne Knopf. Alles andere
  an YNAB-Texten der Seite räumt `ynab-sync-hvgyk` ab.

## Acceptance criteria
- [ ] GIVEN ein YNAB-Ziel, ein Spiegel-Port, der gelingt, und in der Kategorienliste zwei in YNAB ausgeblendete
      Kategorien (eine leer, eine mit Geld im Stand des laufenden Monats) und eine ausgeblendete leere Gruppe, WHEN
      `leaveYnab true` läuft, THEN ist der Spiegel genau einmal gelaufen, die leere Kategorie und die Gruppe sind in BB
      deaktiviert, die mit Geld nicht und steht mit Name und Grund im Ergebnis, `hidden_in_ynab` ist überall 0 und „ohne
      YNAB“ ist mit dem Zeitpunkt der injizierten Uhr gesetzt.
- [ ] GIVEN derselbe Stand nach dem Umschalten, WHEN die Seite Kategorien (`categoryPageGroups`), der Picker und Bobs
      Kategorienliste gelesen werden, THEN steht die leere Kategorie als deaktiviert auf der Seite Kategorien, die mit Geld
      als aktiv in Seite, Picker und Bobs Liste, und keine Kategorie trägt mehr `Hidden = true`.
- [ ] GIVEN eine in YNAB gelöschte Kategorie (`DeletedInYnab`), WHEN `leaveYnab` läuft, THEN bleibt sie, wie sie war,
      und taucht auf der Seite Kategorien nicht auf.
- [ ] GIVEN ein Spiegel-Port, der scheitert, WHEN `leaveYnab true` läuft, THEN ist nichts gesetzt, nichts deaktiviert,
      `hidden_in_ynab` unverändert, und das Ergebnis trägt den Grund.
- [ ] GIVEN ein Spiegel-Port, der wirft, und eine ausgeblendete leere Kategorie, WHEN `leaveYnab false` läuft, THEN ist
      „ohne YNAB“ gesetzt, kein Spiegel gelaufen, die Kategorie deaktiviert und `hidden_in_ynab` überall 0.
- [ ] GIVEN kein Stand des laufenden Monats, WHEN `leaveYnab` läuft, THEN wird trotzdem umgeschaltet, und jede
      ausgeblendete Kategorie steht mit `NoCurrentMonthStateText` als aktiv geblieben im Ergebnis.
- [ ] GIVEN „ohne YNAB“ schon gesetzt, WHEN `leaveYnab` erneut läuft (beide Varianten), THEN bleibt der erste Zeitpunkt,
      kein Spiegel läuft, nichts wird deaktiviert, und das Ergebnis sagt „schon gesetzt“.
- [ ] GIVEN zwei gleichzeitige Aufrufe, THEN läuft der Spiegel einmal und der Zeitpunkt wird einmal gesetzt; belegt ohne
      feste Wartezeit (Zähler wie `CategoryCommandGuard.waitingCount`).
- [ ] GIVEN ein Befehl der Seite Kategorien läuft gleichzeitig, THEN endet `leaveYnab` (kein Hänger), beide Ergebnisse
      sind gespeichert.
- [ ] `getSettings` liefert `WithoutYnabSince`, aber weiter keinen Token (`SettingsSecretsTests`).
- [ ] Endpoint `leaveYnab`: Pipeline-Test, Zeile in der Negativtabelle, Live-Anschluss im Strukturwächter mit Mutante.
- [ ] Client-`update` unter .NET, als Aufzählung der Reihenfolgen (Doktrin Punkt 20): Knopf, Rückfrage, Abbrechen,
      Bestätigen, Lauf scheitert (Grund in der Karte, Knopf umbenannt), zweite Rückfrage, Abbrechen, „Umschalten“,
      Erfolg (Einstellungen neu geladen, aktiv gebliebene Kategorien im Modell). Während eines Laufs schickt ein zweiter
      Klick nichts.
- [ ] `[flow:ohne-ynab]` in `FLOWS` (`scripts/browser-usage.mjs`): Einstellungen, „Ohne YNAB weiter“, bestätigen, die Karte
      zeigt „Ohne YNAB seit …“ (API gemockt). Für die offene Rückfrage im Layout-Sweep kein neuer Zustand, wenn
      „Bank trennen?“ die Lage schon zeigt; sonst wird jener Zustand um die Karte YNAB erweitert (Doktrin Punkt 5).
      Für den Fehlschlag (Grund in der Karte, Knopf „Ohne letzten Abruf umschalten“) ein Zustand im Layout-Sweep, sofern
      `MAX_LAYOUT_STATES` es zulässt, sonst ein bestehender Zustand der Einstellungen erweitert.
- [ ] Fokus und Tasten beider Rückfragen wie `BottomSheet.confirmDanger` (Abbrechen hat beim Öffnen den Fokus, Escape
      bricht ab, `ReturnFocus` auf den Knopf der Karte), belegt durch den Tasten-Sweep.
- [ ] Die Karte mit offener Rückfrage, während des Laufs, nach einem Fehlschlag und nach dem Umschalten ist bei 412 px und
      am PC lesbar, nichts springt. [human-eye]
- [ ] README ynab-sync beschreibt das Umschalten und den Wegfall des Filters; die Sätze aus `ynab-sync-t62zr` mit „ohne
      Aufrufer in der Produktion bis ynab-sync-f21nv“ (ynab-sync, budgeting, ledger, banking-import) werden zu heutigem
      Verhalten, Handänderungen per `--hand` geprüft. README budgeting nennt, dass ausgeblendete Kategorien nach dem
      Umschalten als deaktiviert auf der Seite Kategorien stehen; der Kommentar an `ListedGroup` („bis zum Schalter
      mitgeführt“) stimmt mit dem Verhalten überein.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`; `npm run test:sweeps` grün im Verifier (sichtbare UI-Änderung).

## Notes
- Keine Skizze: der Aufbau folgt „Bank trennen?“ in der Karte Comdirect (Entscheidung Roman 2026-12-12). Ob die
  Prüfliste einen Punkt bekommt, entscheidet der Conductor nach dem Bau (Sichtprüfung nach CLAUDE.md, Prüfliste (a)).
- Der Knopf wird erst gedrückt, wenn alles für Punkt 7 gebaut ist (`ynab-sync-hvgyk` eingeschlossen). Das steht im
  Fahrplan, nicht im Code.
- „Ohne YNAB“ ist Zustand, kein Ereignis (ADR 0083: es geht nicht um Geld). Das Deaktivieren der Kategorien schreibt,
  was der Weg der Seite Kategorien heute schreibt (ADR 0088 Punkt 2).
- Filterstellen für `HiddenInYnab`/`Hidden` heute (Stand 2026-12-12): `CategoryList.categoryPageGroups` (Zeile 246, 254),
  `Budgeting/Categories.fs` um 541 (Picker, `Hidden`), `Budgeting/QueryHandlers.fs` um 259 (Budget-Seite),
  `Ledger/Bot/Domain.fs` um 103 (Bob), im Client `CategoryPicker.fs` und `CategoryMultiSelect.fs` (Abschnitt
  „ausgeblendet“). Weil Schritt 4 das Merkmal in der Liste auf 0 setzt, folgen alle davon, ohne dass ihr Code sich
  ändert. Den dann leeren Abschnitt „ausgeblendet“ im Picker räumt `ynab-sync-hvgyk` oder eine Kann-Zeile ab.
- Die Schattenprüfung der Kategorienliste (`HiddenDiffers`, `CategoryList.fs` um 285) vergleicht mit YNAB und läuft nur
  mit YNAB-Ziel, nach dem Umschalten also nicht mehr.
