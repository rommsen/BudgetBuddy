# design-system — Index

Catalog of everything in this bounded context: tasks by status, ADRs scoped to this BC,
research touching this BC, and concept synthesis pages.

> Updated by: `model` (tasks), `work` (BC-scoped ADRs, concept page links), `research` (BC-scoped reports).

---

## Tasks by status

<!-- task-counts:start -->
- **Backlog:** 2
- **Todo:** 0
- **Doing:** 0
- **Done:** 66
<!-- task-counts:end -->

### Todo
<!-- todo-list:start -->
<!-- todo-list:end -->

### Doing
<!-- doing-list:start -->
<!-- doing-list:end -->

### Done (current-month entries live; older months archived verbatim under `done-archive/` — kept for prior-art search, ADR-0039 convention)
<!-- done-list:start -->
- **design-system-de2yr** — "Buddys Gesicht zeigt den Budgetstatus (grün, gelb, rot), in der Kachel und im Flug, mit Animation beim Wechsel (nur am PC)" (feature) — `done/design-system-de2yr-buddys-gesicht-zeigt-den-budgetstatus.md`
- **design-system-wvcej** — "Hover und Tastaturmarkierung in den Auswahllisten am PC sichtbar machen (Kategorie, Payee, Mehrfachauswahl)" (bug) — `done/design-system-wvcej-hover-in-auswahllisten-sichtbar.md`
- **design-system-cz7w7** — "Bausteine und CSS-Klassen ohne Aufrufer aus dem Design-System entfernen" (refactor) — `done/design-system-cz7w7-bausteine-ohne-aufrufer.md`
- **design-system-b4k7r** — "Die Zurücktaste am Handy schließt das offene Sheet, statt die Seite zu verlassen" (bug) — `done/design-system-b4k7r-zuruecktaste-schliesst-sheet.md`
- **design-system-bf7ry** — Buddy fliegt eine Runde, wenn der Zeiger auf seinem Kopf ruht und beim ersten Laden nach einem Deploy (nur am PC) (feature) — `done/design-system-bf7ry-buddy-fliegt-eine-runde.md`
- **design-system-f7pe3** — Buddy-Marke ohne Akzentrand (feature) — `done/design-system-f7pe3-buddy-marke-mehr-luft.md`
- **design-system-r7e1m** — Hover aus „Braucht dich“ für alle ganz klickbaren Zeilen ohne Hover (feature) — `done/design-system-r7e1m-hover-fuer-ganze-zeilen.md`
- **design-system-x1abn** — "Logo und Icon: Buddy aus den Gemini-Mastern als Marke und PWA-Icon" (feature) — `done/design-system-x1abn-logo-und-icon.md`
- **design-system-mwbje** — "Klickbares zeigt am PC den Hand-Cursor, Sprung-Zeilen (JumpRow) bekommen ein Hover wie die Zeilen in „Braucht dich“; ein Sweep-Invariant hält den Cursor für alle Seiten fest" (bug) — `done/design-system-mwbje-klickbares-mit-hand-cursor-und-hover.md`
- **design-system-n7q3d** — „Braucht dich“ in Budget und Kassenbuch gleich, Abschnittskopf wie im Budget, Erledigtes grün wie im Kassenbuch (chore) — `done/design-system-n7q3d-braucht-dich-einheitlich.md`
- **design-system-hcexn** — "DS-Varianten für Steckbriefe: Karte mit Kachel, Sammeltopf mit gemeinsamem Betrag, Hover „anheben“ für Karten am PC als Regel in §6, Demo auf /styleguide" (feature) — `done/design-system-hcexn-karte-steckbrief-und-hover.md`
- **design-system-y63wj** — Gedämpftes Grün als Token und Bausteine für Budget und Kassenbuch (Pille Verfügbar, Knopf in Grün, Rückweg im Panel, Summen-Kachel) (feature) — `done/design-system-y63wj-gedaempftes-gruen-und-panel-bausteine.md`
- **design-system-bh4kx** — "Laufender Aufruf hält Fokus und Tastatur: IsBusy und ReadOnly statt disabled" (chore) — `done/design-system-bh4kx-laufender-aufruf-haelt-fokus-und-tastatur.md`
- **design-system-m4e7q** — "Modal: Esc schließt den Dialog auch ohne Fokus darin, der Fokus kehrt zum Auslöser zurück" (bug) — `done/design-system-m4e7q-modal-esc-und-fokus.md`
- **design-system-r7kfe** — Ungültige Betragsfelder bekommen den roten Rand wie Textfelder, ein Sweep-Wächter prüft den Rand jedes Felds mit aria-invalid (bug) — `done/design-system-r7kfe-input-error-ohne-roten-rand.md`
- **design-system-gkded** — "Rückmeldung am Handy ohne Toast (Regel R3), Teil 2: ein Meldungsplatz in der App statt Toast-Liste, Leiste unter 1024 px mit „+ Buchung“, Toast am PC höchstens einer, gleiche Wische zusammengefasst, alte Toasts übergangsweise in der Leiste, Sweep-Invariante mit Gegenbeweis" (feature) — `done/design-system-gkded-rueckmeldung-ein-platz-in-der-app.md`
- **design-system-ytgnc** — "Rückmeldung am Handy ohne Toast (Regel R3), Teil 1: DS-Baustein `Feedback` (Meldungsleiste mit „+ Buchung“, Zeile im Sheet, Rückgängig am Feld, Zeile „gelöscht“) auf `/styleguide`, Styleguide §7.13, §5 und §6 neu, ADR 0098" (feature) — `done/design-system-ytgnc-rueckmeldung-am-handy-ohne-toast.md`
- **design-system-x045q** — "Detail: Memo als Block mit Bezeichnung darüber und ganzem Text, Memo-Editor mehrzeilig und am Handy als Inhalt des Detail-Sheets" (feature) — `done/design-system-x045q-detail-memo-als-block-editor-mehrzeilig.md`
- **design-system-gcpws** — "Liste mit Panel überall: Panel rund 30 % ab 1024 px, auch für Regeln, Erfassen, Targets prüfen und Kategorien, ein generischer Tastentest" (feature) — `done/design-system-gcpws-liste-mit-panel-ueberall.md`
- **design-system-k6kfw** — "Navigation mit drei Orten: Übersicht, Kassenbuch, Budget, Einstellungen hinter dem Zahnrad, ab 768 px links; dazu eine schlichte Übersicht als Einstieg" (feature) — `done/design-system-k6kfw-navigation-mit-drei-orten.md`
- **design-system-ak97z** — "Segmented mit KeepsFocus: Ausgabe/Einnahme im Sheet Betrag schließt die Tastatur nicht mehr" (bug) — `done/design-system-ak97z-segmented-keepsfocus.md`
- **design-system-dak16** — "Palette 2 im Token-Layer: ein Akzent für Aktion und Auswahl, Gelb für braucht dich, keine Seitenausnahmen, Kontrast-Wächter" (feature) — `done/design-system-dak16-palette-2-im-token-layer.md`
- **design-system-bcdqy** — "Muster im Styleguide: Orte, Auswahl, Liste mit Panel, Tastatur, Dialoge und Layout-Regeln für Handy und PC" (feature) — `done/design-system-bcdqy-muster-im-styleguide.md`
- **design-system-w7c2h** — "Fokus ohne Kasten: Tabs zeigen den Tastatur-Fokus als helle Fläche, Filter-Chips als Ring direkt auf dem Rand" (bug) — `done/design-system-w7c2h-fokus-ohne-kasten-tabs-zeigen-den-tastatur-fokus-als-helle-f.md`
- **design-system-k4f9t** — "Fokus-Ring folgt der Form: Filter-Chips mit runder Kontur statt eckigem Rahmen, Tabs mit Ring nach innen statt abgeschnitten im Inspektor" (bug) — `done/design-system-k4f9t-fokus-ring-folgt-der-form-filter-chips-mit-runder-kontur-sta.md`
- **design-system-t7kqz** — "Der Wiederholen-Knopf der Fehlerkarten heißt Erneut versuchen statt Try Again" (bug) — `done/design-system-t7kqz-der-wiederholen-knopf-der-fehlerkarten-hei-t-erneut-versuche.md`
<!-- done-list:end -->

### Backlog
<!-- backlog-list:start -->
- **design-system-jynde** — "Buddy am Handy mit allen Funktionen: Kopf statt Haus in der Leiste unten, Gesicht nach Budgetstatus, Wechsel, Runde beim Halten, Flug nach einem Deploy" (feature) — `backlog/design-system-jynde-buddy-am-handy.md`
- **design-system-k8s2m** — "Kann-Sammlung design-system" (chore) — `backlog/design-system-k8s2m-kann-sammlung-design-system.md`
<!-- backlog-list:end -->


## Pointers

- Knowledge half (ADRs / research / concepts / BC README) for this BC: `../../knowledge/contexts/design-system/INDEX.md`
