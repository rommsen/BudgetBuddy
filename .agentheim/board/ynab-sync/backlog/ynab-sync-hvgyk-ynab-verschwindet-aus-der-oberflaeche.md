---
id: ynab-sync-hvgyk
title: "Ohne YNAB verschwindet YNAB aus der Oberfläche: Client kennt den Schalter, rund 35 sichtbare Stellen werden ausgeblendet oder ohne YNAB formuliert, Karte „Konten“ statt „YNAB Verbindung“, Vergangenes bleibt (Etappe 4 Punkt 7)"
status: backlog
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
