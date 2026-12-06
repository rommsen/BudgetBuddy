---
id: 0097
title: Bob-Grenzen am Rumpf der Vorschau, an der Kategorie und am Datumsfenster beim Commit
scope: ledger
status: accepted
date: 2026-11-19
supersedes: []
superseded_by: []
related_tasks: [ledger-b7k2q, ledger-xeza9, ledger-b3q6w]
related_adrs: [0066, 0068, 0088]
related_research: []
---

# ADR 0097: Bob-Grenzen am Rumpf der Vorschau, an der Kategorie und am Datumsfenster beim Commit

## Context

ADR 0068 begrenzt Bob je Buchung, je Berliner Kalendertag, im Buchungsdatum und in der Zahl der
Anfragen. Das Bestandsreview ledger vom 2026-11-19 (Gruppe G1) fand drei Lücken an derselben
Schnittstelle:

- Die Vorschau las den Rumpf ohne eigene Obergrenze. Im ganzen Server gibt es keine Rumpfgrenze,
  es gilt Kestrels Vorgabe von rund 30 MB.
- `category` war nur auf leer geprüft, ohne Längengrenze. Die 422-Meldung
  (`category_not_found`, `category_ambiguous`) gibt den Wert zurück. Payee (200) und Memo (500)
  waren schon begrenzt.
- Nur die Vorschau prüfte das Datumsfenster. Eine Vorschau um 23:55 Berliner Zeit mit Datum heute
  minus 31 Tage, committet um 00:05, buchte 32 Tage zurück. Möglich ist das nur in den
  15 Minuten vor Berliner Mitternacht, weil die Vorschau 15 Minuten gilt; ein Datum in der
  Zukunft wird durch Warten nicht neu, deshalb kann nur das Zurückliegen kippen.

## Decision

1. **Rumpfgrenze der Vorschau: 8192 Bytes, beim Lesen gezählt.** `BotApi.readBody` liest
   höchstens `botMaxBodyBytes + 1` Bytes aus dem Rumpf. Sind es mehr als `botMaxBodyBytes`
   (8192, `src/Server/Validation.fs`), antwortet die Vorschau 400 `invalid_request` mit
   `fields: [{ "field": "body", "message": "Der Rumpf darf höchstens 8192 Bytes haben" }]`,
   ohne JSON zu parsen, ohne YNAB-Aufruf, ohne Quick-Add-Auflösung und ohne gespeicherte
   Vorschau. Gezählt werden die gelesenen Bytes, nicht `Content-Length` (der kann fehlen oder
   lügen). Die Grenze greift nach Token und Sperre. Commit und `GET /bot/categories` lesen keinen
   Rumpf und sind nicht betroffen.
2. **Kategorie höchstens 200 Zeichen** nach dem Trimmen, wie Payee. Sonst Feldfehler `category`
   „Höchstens 200 Zeichen“, gesammelt mit den übrigen Feldfehlern (400 `invalid_request`). Damit
   ist auch die Rückgabe in der 422-Meldung begrenzt.
3. **Datumsfenster beim Commit am Berliner Tag des Commits neu geprüft.** `bookWithinLimit`
   prüft vor der Tagesgrenze `checkBotBookingDate` mit dem Berliner Tag des Commits. Außerhalb
   antwortet der Commit 422 `date_not_allowed` mit dem Satz der Domäne („Das Datum darf
   höchstens 31 Tage zurückliegen“). Die Prüfung kommt nach dem Blick ins Kassenbuch
   (`bookedFromLedger`): eine schon gespeicherte Buchung wird bei einem erneuten Commit nach
   Mitternacht weiter mit 200 gemeldet, wie bei der Tagesgrenze. Das Ergebnis bleibt im
   Commit-Slot, ein zweiter Commit derselben Vorschau liefert wieder 422; Bob legt eine neue
   Vorschau an und bekommt dort 400 mit Feld `date`. Entschieden von Roman am 2026-11-19.
4. **Wie ADR 0068: fest im Code.** Diese Grenzen stehen wie die aus ADR 0068 fest im Code. Sie
   dürfen nur strenger werden und sind nicht konfigurierbar (keine Umgebungsvariable, kein
   Setting).

## Gründe

- **8192 statt rund 4 KB.** Die längste gültige Anfrage (Payee 200, Kategorie 200, Memo
  500 Zeichen, jedes Zeichen als `\uXXXX` maskiert, also 6 Bytes) braucht rund 5,5 KB. Mit 8192
  lehnt die Grenze nie eine sonst gültige Anfrage ab.
- **Eigenes Lesen statt Kestrel.** `KestrelServerOptions.Limits.MaxRequestBodySize` gilt für
  den ganzen Host, auch für `/api` mit Fable.Remoting. `IHttpMaxRequestBodySizeFeature` je
  Anfrage fehlt im `DefaultHttpContext` der Tests, und Kestrel wirft bei Überschreitung eine
  Ausnahme außerhalb des JSON-Fehlerformats der Bot-Schnittstelle. Das eigene Lesen antwortet wie
  alle Bot-Antworten als JSON über `respond` und `errorBody` und ist mit `MemoryStream` testbar.
- **400 mit Feld `body` statt 413.** Ein unlesbarer Rumpf meldet schon 400 mit Feld `body`
  („Der Rumpf ist kein gültiges JSON“). Bob wertet `fields` aus, ein eigener Status bräuchte
  einen eigenen Zweig.
- **422 statt 400 beim Commit.** Die Anfrage selbst ist gültig, der Zustand lehnt ab, wie
  `daily_limit_reached` beim Commit.
- **Fenster am Tag des Commits, nicht am Tag der Vorschau.** ADR 0068 Punkt 3 misst „heute“,
  und beim Buchen ist heute der Tag des Commits. Das Fenster am Tag der Vorschau zu messen ließe
  32 Tage zu.

## Consequences

- Bob sieht nur neue Ablehnungen, die eine gültige Anfrage nie trifft (Rumpf, Kategorie), oder
  die nur in den 15 Minuten vor Berliner Mitternacht auftreten können (Commit).
- Belegt durch Tests in `src/Tests/BotApiTests.fs` (Commit um Berliner Mitternacht, Rumpf mit
  8192 und 8193 Bytes, 401 ohne Token) und `src/Tests/BotValidationTests.fs` (Kategorie mit 200
  und 201 Zeichen).
- Kein Client-Code und keine UI betroffen.

## Nachtrag 2026-12-06, in BB deaktivierte Kategorien (ledger-xeza9, Roman 2026-12-05)

Das Bestandsreview budgeting vom 2026-12-05 (Gruppe G2) fand: Die Kategorienverwaltung (ADR 0088) kam nach Bob.
`selectableBotCategories` ließ nur interne und versteckte Kategorien weg, Bob bekam in BB deaktivierte Kategorien
angeboten und konnte darauf buchen.

5. **Kategorie in BB wirksam deaktiviert.** Wirksam deaktiviert heißt wie in ADR 0088 Nachtrag 2026-11-20 Punkt 2:
   selbst deaktiviert oder in einer deaktivierten Gruppe nach YNABs heutiger Zuordnung (`effectiveDeactivated`, eine
   Stelle in `src/Shared`).
   - `GET /bot/categories` liefert keine solche Kategorie.
   - Die Vorschau behandelt sie wie eine unbekannte: 422 `category_not_found` mit „Keine Kategorie passt zu '…'“, sie
     steht in keiner Kandidatenliste. Haben eine deaktivierte und eine aktive denselben Namen, löst die Vorschau auf
     die aktive auf. Entschieden von Roman am 2026-12-05.
   - Der Commit prüft neu, unter `bookingGate` nach dem Blick ins Kassenbuch (`bookedFromLedger`) und vor dem Datumsfenster, mit BBs dort frisch gelesenem Zustand: Wurde die
     Kategorie oder ihre Gruppe nach der Vorschau deaktiviert, antwortet er 422 `category_deactivated` mit „Die
     Kategorie '<Name>' ist in BB deaktiviert, bitte eine neue Vorschau anlegen“, ohne Buchung und Push. Das Ergebnis
     bleibt im Commit-Slot wie bei `date_not_allowed` (Punkt 3). Die Gruppe nimmt er aus dem noch gültigen Kategorien-Cache, sonst die, die sich die Vorschau gemerkt hat (`botCommitGroupOf`). Er ruft YNAB nicht auf und lädt den Cache nicht nach. Entschieden von Roman am 2026-12-05.
   - BBs Kategorie-Zustand wird je Anfrage frisch gelesen und nicht gecacht; Kategorien und ihre Zuordnung zu Gruppen
     kommen weiter aus einem YNAB-Aufruf, 5 Minuten gecacht (ADR 0068 Punkt 4).
   - **Nicht lesbar heißt gesperrt (fail-closed).** Ist BBs Kategorie-Zustand nicht lesbar, antworten Vorschau, Commit
     und `GET /bot/categories` 503 `category_state_unavailable` mit „BBs Kategorie-Zustand ist nicht lesbar, Bob kann
     gerade nicht buchen“. Es entsteht keine Vorschau, keine Buchung, kein Push. Der Commit liest den Zustand zweimal: vor dem Start (frühes Sperren) und unter `bookingGate` vor dem Buchen, weil dort auch der YNAB-Push eines anderen Commits läuft. Ist er unter der Sperre nicht lesbar, endet der Versuch ohne Buchung mit 503 (`BotCategoryStateUnavailable`); `CommitOnce` ersetzt ihn beim nächsten Aufruf mit derselben `EntryId`, und er zählt nicht als begonnener Commit. In beiden Fällen prüft ein späterer Aufruf derselben `preview_id` neu, nach Ablauf der 15 Minuten gilt 410.
   - Fest im Code wie Punkt 4, nicht konfigurierbar.

Gründe:

- **Fail-closed statt bestem Bemühen.** Vorbild ist Targets anwenden (ADR 0088 Nachtrag 2026-11-09): es geht um Geld,
  und ADR 0068 und dieser ADR erlauben nur strengere Grenzen. `layoutBestEffort` der Picker hätte bei unlesbarem
  Zustand alles freigegeben.
- **Zustand vor dem Start des Commits lesen.** Läge die 503 im Commit-Slot, bliebe die Vorschau bis zum Wegwerfen
  gesperrt, und ein Neustart des Slots nach Ablauf der 15 Minuten buchte eine veraltete Vorschau. So gilt für einen
  Commit, der nie begann, weiter die Ablaufzeit. Folge: Eine schon gebuchte Vorschau meldet bei unlesbarem Zustand
  503 statt 200, nach der Wiederherstellung wieder 200 mit derselben Buchung.
- **Zweites Lesen unter der Sperre.** Ein Commit, der auf `bookingGate` wartet, prüfte sonst gegen einen Zustand, der so alt sein kann wie der YNAB-Push eines anderen Commits (Review-Lauf 2026-12-06).
- **Keine Ausnahme bei Aktivität oder Verfügbarem.** Die Budget-Liste zeigt eine deaktivierte Kategorie mit Geld
  wieder an; das ist Anzeige. Für Bob ist es Auswahl (ADR 0088 Punkt 2).

Belegt durch Tests in `src/Tests/BotDomainTests.fs` (Liste „Bot Kategorien: in BB wirksam deaktiviert“) und
`src/Tests/BotApiTests.fs` (Abschnitt ledger-xeza9, dazu der Live-Port `LoadCategoryLayout` gegen die Datenbank und der Live-Anschluss der Gruppen über `botCategoriesVia`, per Verhalten und im Strukturwächter).

## Nachtrag 2026-12-06 (2), Kategorien aus BBs Kategorienliste (ledger-b3q6w, ADR 0111 Punkt 6)

Ersetzt im Nachtrag vom 2026-12-06 (in BB deaktivierte Kategorien) den Satz zur Gruppe beim Commit („Die Gruppe nimmt
er aus dem noch gültigen Kategorien-Cache, sonst die, die sich die Vorschau gemerkt hat (`botCommitGroupOf`). Er ruft
YNAB nicht auf und lädt den Cache nicht nach.“) und den Punkt „Kategorien und ihre Zuordnung zu Gruppen kommen weiter
aus einem YNAB-Aufruf, 5 Minuten gecacht (ADR 0068 Punkt 4)“. Der Cache-Teil von ADR 0068 Punkt 4 gilt für Bob damit
nicht mehr; die Drosselung auf 10 Anfragen pro Minute bleibt.

- **Quelle.** `GET /bot/categories`, Vorschau und Commit lesen Kategorien und ihre Gruppen bei jeder Anfrage aus BBs
  Kategorienliste (`Budgeting.CategoryList.loadWith`), ohne Cache und ohne YNAB-Aufruf. Wählbar ist wie bisher: Art
  `Normal`, in YNAB nicht ausgeblendet und nicht gelöscht (auch nicht über eine gelöschte Gruppe), in BB nicht wirksam
  deaktiviert. „Inflow: Ready to Assign“ steht anders als im Picker nicht darin, die Kategorien von „Credit Card
  Payments“ bleiben wählbar. Reihenfolge der Liste. Eine direkt in YNAB angelegte Kategorie kennt Bob nach dem
  nächsten Spiegel-Lauf.
- **Gruppe beim Commit.** Der Commit liest die Liste unter `bookingGate` zusammen mit dem zweiten Lesen von BBs
  Kategorie-Zustand und nimmt die Gruppe der Kategorie daraus (`botCategoryGroupIn`). Wechselt eine Kategorie nach der
  Vorschau in eine in BB deaktivierte Gruppe, lehnt schon der nächste Commit mit 422 `category_deactivated` ab; die
  Lücke von bis zu fünf Minuten entfällt. Steht die Kategorie in keiner Gruppe der Liste mehr, zählt nur ihr eigener
  Zustand. Eine nach der Vorschau in YNAB gelöschte oder ausgeblendete Kategorie prüft der Commit weiter nicht (die
  Vorschau gilt 15 Minuten). `BotPreview.CategoryGroupId`, `botCommitGroupOf` und der Kategorien-Cache sind entfernt.
- **Nicht lesbar heißt gesperrt, auch für die Liste.** Ist BBs Kategorienliste nicht lesbar, gilt dasselbe wie beim
  Kategorie-Zustand: 503 `category_state_unavailable` mit dem bisherigen Satz für Liste, Vorschau und Commit, keine
  Vorschau, keine Buchung, ein so gescheiterter Commit gilt nicht als begonnen. Der Grund steht nur im Server-Log. 502
  `ynab_unavailable` gibt es beim Lesen der Kategorien nicht mehr; 500 `categories_failed` bleibt für einen
  unerwarteten Wurf.
- Der Push von Bobs Buchungen zu YNAB bleibt unverändert (ADR 0111 Punkt 4), ebenso die Grenzen aus ADR 0068.

Gründe:

- **BB führt die Stammdaten** (ADR 0111). Ohne YNAB scheiterten Liste, Vorschau und Commit; Picker, Seite Kategorien
  und Regeln lesen die Liste schon seit budgeting-h5n8x.
- **Kein Cache.** Die Liste ist eine lokale Datenbankabfrage; ein Cache spart dort nichts und öffnete wieder die
  Lücke beim Wechsel der Gruppe.
- **Gleiche Antwort wie beim Zustand.** Liste und Zustand sind beide BBs eigene Daten; ein eigener Code für die Liste
  hätte Bob nichts genützt.

Belegt durch Tests in `src/Tests/BotApiTests.fs` (Abschnitt ledger-b3q6w: ohne YNAB-Token, Liste nicht lesbar, leere
Liste, Wechsel der Gruppe, Auswahlmatrix, Live-Port `LoadCategoryList` gegen die Datenbank).
