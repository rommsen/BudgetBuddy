---
id: factsheets-y7vwa
title: "Kann-Sammlung factsheets"
status: backlog
type: chore
context: factsheets
created: 2026-12-15
completed:
depends_on: []
blocks: []
tags: [factsheets, review]
related_adrs: [0116]
related_research: []
prior_art: []
---

## Why
Sammelstelle für Befunde, die stimmen, aber die Schwelle der Backlog-Disziplin (CLAUDE.md) nicht erfüllen. Angelegt mit factsheets-bzan0 am 2026-12-15. Roman priorisiert und schneidet; nichts davon wird automatisch gebaut.

## Kann

1. **Reihenfolge der Personen** (Worker factsheets-bzan0, 2026-12-15): Die Reihenfolge lässt sich nicht ändern, neue Personen kommen ans Ende. Einen Endpoint zum Umsortieren gibt es erst, wenn die Seite ihn braucht.
2. **Eindeutiger Index auf den Personennamen** (review-backend factsheets-bzan0, 2026-12-15): `factsheet_persons.name` hat keine Eindeutigkeit in der Datenbank, die einzige Sperre ist `validatePersonName`. Ein `UNIQUE INDEX … (name COLLATE NOCASE)` wäre eine zweite Sperre. Dafür müssen NOCASE und `ToLowerInvariant` bei Nicht-ASCII-Zeichen zusammenpassen.
3. **Zahl der Steckbriefe je Person** (Worker factsheets-pqk6h, 2026-12-15): Die Karte „Personen“ liest das ganze Lesemodell der Steckbriefe (Kategorien, Targets, Termine), nur um je Person zu zählen. Wird das zu teuer, wäre eine Zahl in `getPersons` billiger (Vertragsänderung).
4. **Umbenennen ohne Änderung** (Worker factsheets-pqk6h, 2026-12-15): „Speichern“ beim Umbenennen einer Person schickt auch einen unveränderten Namen an den Server.
5. **Kategorie-Id als Fachtyp** (review-backend factsheets-aa7y2, 2026-12-15): Der Kontext nimmt die Kategorie-Id als nacktes `Guid` (`FactsheetSave.CategoryId`, `CategoryWithoutFactsheet.CategoryId`, `markNoFactsheetNeeded`, `unmarkNoFactsheetNeeded`), obwohl es `Shared.Domain.YnabCategoryId` gibt. Nur im ganzen Kontext auf einmal umstellen.
6. **Offene Kategorie-Auswahl im Sweep** (Fix-Agent Review-Lauf 2026-12-16): Das Popover des CategoryPicker im Formular-Panel (380 px) und das Sheet am Handy haben keinen eigenen Layout-Zustand (`MAX_LAYOUT_STATES`), geprüft nur per Screenshot. Bei einem frei werdenden Zustand aufnehmen.
7. **Notiz am PC 58 statt 64 px** (Fix-Agent Review-Lauf 2026-12-16): Die Textarea „Notiz“ ist mit `Rows = 2` am PC 58 px hoch, die Skizze zeigt 64 px.
8. **Offenes Sheet deckt den Zurück-Knopf** (Worker factsheets-zpdet, 2026-12-16): Am Handy liegt nach einem Sprung das offene Sheet (Detail des Steckbriefs, Kategorie-Detail im Budget) über „‹ Budget“ oder „‹ Steckbriefe“. Zurück geht dann nur mit der Geste, nach dem Schließen des Sheets steht der Knopf.
9. **Deaktivierte Kategorie ohne Zeile** (Worker und Verifier factsheets-zpdet, 2026-12-16): Eine in BB deaktivierte Kategorie ohne Steckbrief bekommt im Kategorie-Detail kein „+ Steckbrief anlegen“, weil das Lesemodell sie nicht führt (`overviewOf` nimmt nur aktive in den Eingangskorb). Lösung bräuchte eine Liste der anheftbaren Kategorien in `FactsheetOverview` (Shared, Server, Fixtures).
10. **README von `budgeting` nachziehen** (Worker factsheets-zpdet, 2026-12-16): Die neue `EntryAction` `OpenFromFactsheet` und die von der Wurzel hereingereichte Zeile im Kategorie-Detail stehen nur in der README von `factsheets`.
11. **Sprung überschreibt offenes Formular** (erledigt mit factsheets-grmc9) (review-frontend factsheets-zpdet, 2026-12-16): Ist auf der Seite Steckbriefe ein Formular mit Eingaben offen und tippt Roman im Budget auf die Zeile („einer“ oder „+ Steckbrief anlegen“), ersetzt `Entered` das Panel; der Entwurf geht ohne Hinweis verloren (`Components/Factsheets/State.fs`, `Entered`). Möglich: bei einem Formular mit Eingaben das Ziel verwerfen oder nachfragen. Steht jetzt in factsheets-grmc9.
12. **Rückmeldung und Zustände der Seite** (Bestandsreview 2026-12-17, G4, 9 Befunde, mittel, Bericht `.agentheim/knowledge/reviews/2026-12-17-factsheets.md`): gescheitertes Neulesen als Fehlerkarte statt Hinweis, Fehler im Eingangskorb ohne Bezug zur Zeile, keine Meldung nach dem Löschen, leere Liste ohne Text, wenn der Chip des Filters wegfällt, ↑↓ und Fokus nach der Rückfrage fehlen.
13. **Tests und doppelte Zählweise** (Bestandsreview 2026-12-17, G5, 3 Befunde, mittel, derselbe Bericht): Bearbeiten prüft Verlängerung, Kündigungsfrist und Person nicht (`FactsheetTests.fs:410`), `categoryChoices`, `activeOnCategory` und `endedShown` ohne Test, `FactsheetsOnCategory` liest außer Tests niemand.
14. **Kleinkram** (Bestandsreview 2026-12-17, G6, 8 Befunde, niedrig, derselbe Bericht): Personennamen ohne Transaktion, `tryLoadFactsheetOn` ohne Aufrufer, Höchstwerte der Frist doppelt, Abschnitt „Szenarien und Tests“ fehlt in der README, Kopf, Zeilen und Link-Pfeil am DS vorbei.
15. Ein Sprung über mehrere Verlaufseinträge auf einmal (langes Drücken auf Browser-Zurück) oder eine getippte URL kann dem nachgerechneten Verlauf eine falsche Stelle vortäuschen, wenn dieselbe Seite mehrfach im Verlauf steht; der Zurück-Knopf ginge dann einen Schritt auf eine andere Seite (Worker factsheets-rrdhb).
16. `saveFactsheet` mit `NewFactsheet` ersetzt einen vorhandenen Steckbrief gleicher Id auch dann, wenn er an einer anderen Kategorie hängt, und hängt ihn um; nur bei gleicher Kategorie ersetzen träfe die Absicht „erste Antwort ging verloren“ genauer (review-backend nach factsheets-grmc9, `CommandHandlers.saveFactsheetWith`).
17. Löschen nimmt eine stehende Ablehnung des Speicherns im Formular nicht weg, Speichern schon: nach „abgelehnt“ und „Löschen“ steht der Satz, solange das Löschen läuft (Fix-Lauf nach factsheets-grmc9, `ConfirmDelete`).
