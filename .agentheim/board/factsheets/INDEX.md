# Factsheets — Index (task board)

Catalog of this bounded context's tasks by status.

> Updated by: `modeling` (tasks), the lifecycle verbs (promote / claim / complete / capture / dismiss / bounce / reroute).
> Hand-edits are fine but the verbs will append at the section markers below.

---

## Tasks by status

<!-- task-counts:start -->
- **Backlog:** 2
- **Todo:** 0
- **Doing:** 0
- **Done:** 10
<!-- task-counts:end -->

### Todo
<!-- todo-list:start -->
<!-- todo-list:end -->

### Doing
<!-- doing-list:start -->
<!-- doing-list:end -->

### Done (most recent first; older entries kept for prior-art search)
<!-- done-list:start -->
- **factsheets-n5b2z** — "Steckbrief-Formular und Termin zeigen Falsches oder verstecken Fehler" (bug) — `done/factsheets-n5b2z-formular-und-termin-zeigen-falsches.md`
- **factsheets-grmc9** — "Eingaben und Antworten im Steckbrief-Formular gehen still verloren" (bug) — `done/factsheets-grmc9-eingaben-im-formular-gehen-verloren.md`
- **factsheets-rrdhb** — "Sprünge zwischen Steckbrief, Budget und Kassenbuch führen an die falsche Stelle" (bug) — `done/factsheets-rrdhb-spruenge-fuehren-an-die-falsche-stelle.md`
- **factsheets-kc3gf** — "Unterlagen-Link am Steckbrief: eigenes Feld für den Weg zu den Dokumenten (Paperless), neben Portal-Link und Kündigungslink" (feature) — `done/factsheets-kc3gf-unterlagen-link.md`
- **factsheets-zpdet** — "Steckbriefe verzahnen: Zeile im Budget-Inspektor zum Steckbrief (einer, mehrere, keiner), vom Steckbrief zur Kategorie im Budget und zu ihren Buchungen im Kassenbuch, Rückweg an den Ausgangspunkt" (feature) — `done/factsheets-zpdet-verzahnung-budget-und-kassenbuch.md`
- **factsheets-rxszj** — "Seite Steckbriefe als fünfter Ort „Steckbrief“: Karten nach Kategorie oder nächster Kündigung, Filter nach Art, Sammeltopf, Eingangskorb mit „Keiner nötig“, Panel und BottomSheet zum Lesen, Anlegen, Bearbeiten und Löschen, nach der freigegebenen Skizze" (feature) — `done/factsheets-rxszj-seite-steckbriefe.md`
- **factsheets-pqk6h** — "Personen in den Einstellungen: Liste für „läuft auf“ mit Anzahl der Steckbriefe, anlegen, umbenennen, löschen mit Sperre, nach der freigegebenen Skizze" (feature) — `done/factsheets-pqk6h-personen-in-den-einstellungen.md`
- **factsheets-aa7y2** — "„Keiner nötig“ im Server: Kategorien aus dem Eingangskorb nehmen und zurückholen, Lesemodell ohne sie plus Liste der ausgeblendeten" (feature) — `done/factsheets-aa7y2-keiner-noetig-im-server.md`
- **factsheets-mww7f** — "Skizze Steckbriefe: Übersicht mit Karten und Eingangskorb, Steckbrief mit Panel zum Bearbeiten, fünfter Ort in der Navigation, bei 412 px und am PC, zur Freigabe durch Roman" (spike) — `done/factsheets-mww7f-skizze-steckbriefe.md`
- **factsheets-bzan0** — "Steckbriefe im Server: Tabelle und Endpoints zum Anlegen, Bearbeiten und Löschen mit Validierung, Personenliste für „läuft auf“, Terminrechnung als reine Regel in Shared, Lesemodell mit Kategorie, Target und Eingangskorb" (feature) — `done/factsheets-bzan0-server-steckbrief-und-terminregel.md`
<!-- done-list:end -->

Current-month entries stay live in full — the nominal ~30-entry figure
(`lib/index-rotation.mjs`'s `DEFAULT_CAP_ENTRIES`) is a steady-state target, not a hard cap, so a
busy month can legitimately hold well past 30 live entries (ADR-0039); rotation never splits a
month. Once a whole month closes and rotation rolls it out, this header is rewritten in place to
name the archive location (ADR-0047) and the block above holds only the still-live entries.
Rolled-out months land verbatim, newest-on-top, in `done-archive/YYYY-MM.md` — the same
cap-and-roll convention ADR-0039 established for `protocol.md` (agentic-workflow-r2c7m), applied
here to the INDEX done-list (agentic-workflow-c8j3w). Rotation never touches the actual
`done/<task-id>-<slug>.md` files or the `**Done:** N` lifetime count above, so `depends_on`/
`blocks` resolution and the dashboard search corpus (ADR-0023) are unaffected; `modeling`'s
prior-art matcher additionally checks `done-archive/` when present.

### Backlog
<!-- backlog-list:start -->
- **factsheets-f5rb3** — Karte „Personen“ mit höchstens drei Schriftgrößen (feature) — `backlog/factsheets-f5rb3-karte-personen-drei-schriftgroessen.md`
- **factsheets-y7vwa** — "Kann-Sammlung factsheets" (chore) — `backlog/factsheets-y7vwa-kann-sammlung-factsheets.md`
<!-- backlog-list:end -->

## Pointers

- Done-list archive (entries rolled out beyond the live cap, if any): `done-archive/YYYY-MM.md` (ADR-0039 convention, agentic-workflow-c8j3w)
- Knowledge half (ADRs / research / concepts / BC README) for this BC: `../../knowledge/contexts/<bc-name>/INDEX.md`
