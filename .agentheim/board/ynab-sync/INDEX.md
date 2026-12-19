# ynab-sync — Index

Catalog of everything in this bounded context: tasks by status, ADRs scoped to this BC,
research touching this BC, and concept synthesis pages.

> Updated by: `model` (tasks), `work` (BC-scoped ADRs, concept page links), `research` (BC-scoped reports).

---

## Tasks by status

<!-- task-counts:start -->
- **Backlog:** 4
- **Todo:** 0
- **Doing:** 0
- **Done:** 18
<!-- task-counts:end -->

### Todo
<!-- todo-list:start -->
<!-- todo-list:end -->

### Doing
<!-- doing-list:start -->
<!-- doing-list:end -->

### Done (most recent first; older entries kept for prior-art search)
<!-- done-list:start -->
- **ynab-sync-hvgyk** — "Ohne YNAB verschwindet YNAB aus der Oberfläche: Client kennt den Schalter, rund 35 sichtbare Stellen werden ausgeblendet oder ohne YNAB formuliert, Karte „Konten“ statt „YNAB Verbindung“, Vergangenes bleibt (Etappe 4 Punkt 7)" (feature) — `done/ynab-sync-hvgyk-ynab-verschwindet-aus-der-oberflaeche.md`
- **ynab-sync-f21nv** — "Umschalten auf „ohne YNAB“ in den Einstellungen: Rückfrage wie „Bank trennen?“, letzter Spiegel-Lauf, in YNAB ausgeblendete Kategorien deaktivieren und danach sichtbar, bei Fehlschlag Ausweg ohne letzten Abruf (Etappe 4 Punkt 7, Teil 2)" (feature) — `done/ynab-sync-f21nv-umschalten-ohne-ynab.md`
- **ynab-sync-t62zr** — "Entscheidung „ohne YNAB“: eine Einstellung mit Zeitpunkt, YnabTarget entscheidet daran, jede YNAB-Stelle hört darauf; Spiegel, Übernahme und Referenz stehen dann still (Etappe 4 Punkt 7, Teil 1)" (feature) — `done/ynab-sync-t62zr-schalter-ohne-ynab.md`
- **ynab-sync-k3vq8** — "Barabhebung in Import prüfen: Kontenliste bleibt still leer, das Bar-Konto ist nicht vorbelegt und im Picker gibt es keine Konten" (bug) — `done/ynab-sync-k3vq8-barabhebung-import-kontenliste-leer.md`
- **ynab-sync-d9e51** — "Lena fragen schon beim Import: eine Aktion an der einzelnen Zeile in Import prüfen, die Buchung geht mit der Lena-Flag-Farbe im Import-Push nach YNAB (auch ohne Kategorie) und steht im Kassenbuch sofort als Rückfrage Lena" (feature) — `done/ynab-sync-d9e51-lena-fragen-beim-import.md`
- **ynab-sync-e4gm3** — Import prüfen: Duplikat-Details deutsch, bei Verdacht sichtbar, sonst hinter "Details"; YNAB-Ergebnis getrennt (feature) — `done/ynab-sync-e4gm3-duplikat-details-deutsch-und-nur-bei-verdacht.md`
- **ynab-sync-aj5tv** — Import prüfen an ADR 0049 angleichen: nur die Kante farbig, deutsche Zahlen und Datumsformate (feature) — `done/ynab-sync-aj5tv-import-pruefen-ruhige-liste-und-deutsche-formate.md`
- **ynab-r9k4t** — "Bug: since_date-Transaktions-Decoder verschiebt YNAB-Buchungstage um den lokalen Zeitzonen-Offset" (bug) — `done/ynab-r9k4t-bug-since-date-transaktions-decoder-verschiebt-ynab-buchungs.md`
- **ynab-czk34** — Spiegel-Mechanik YNAB → Kassenbuch festlegen (Delta-Sync, Intervall, Löschungen, Contract) (decision) — `done/ynab-czk34-mirror-mechanics.md`
- **ynab-t4n8p · Quick Add — letzte 5 Buchungen des Quick-Add-Kontos als Vorlagen (dedupliziert)** — 2026-06-27 — `done/ynab-t4n8p-quick-add-recent-templates.md`
- **ynab-q7k3m · Quick Add als eigene Seite, erreichbar aus der Haupt-Navigation** — 2026-06-27 — `done/ynab-q7k3m-quick-add-in-bottom-nav.md`
- **ynab-004 · Split-Transaktion in der Liste als "Aufgeteilt" kennzeichnen** — 2026-06-16 — — (ae7d448) — `done/ynab-004-split-row-label.md`
- **ynab-003 · Split-Editor: Vorzeichen-Fix + editierbare Beträge + Rest-Button** — 2026-06-16 — — (14e1f61) — `done/ynab-003-split-amount-sign-rest-button.md`
- **ynab-002 · Split-Review-UI — Cashback-Shortcut + generischer Editor** — 2026-06-13 — — (f2a71ac) — `done/ynab-002-split-review-ui.md`
- **ynab-001 · Split mit Transfer-Zeile — Domain + YNAB-Push (Fundament)** — 2026-06-13 — `done/ynab-001-split-with-transfer-cashback.md`
- **Quick Add Feedback-Runde: eigenes Konto, echter Picker, kein FAB, Payee optional** — 2026-06-12 — `done/2026-06-12-quick-add-feedback-round.md`
- **Quick Add: manuelle Transaktions-Eingabe → YNAB (Phase 0)** — 2026-06-11 — `done/2026-06-11-quick-add-manual-entry.md`
- **Swipe-nach-links: Transaktion überspringen/einschließen** — 2026-06-11 — `done/2026-06-11-swipe-to-skip.md`
<!-- done-list:end -->

### Backlog
<!-- backlog-list:start -->
- **ynab-sync-h9s8f** — "YNAB-Rückbau 5: YNAB-Code löschen und den Kontext ynab-sync stilllegen. YnabClient, YnabTarget und Live-Tests entfernen, Netzwächter auf Comdirect und ING umstellen, Doku, Context-Map, Regeln und Standards ohne YNAB als laufendes System" (refactor) — `backlog/ynab-sync-h9s8f-ynab-code-loeschen-und-kontext-stilllegen.md`
- **ynab-sync-km6rx** — "YNAB-Rückbau 1: Einstellungen und Client ohne YNAB. Konten und Kategorien aus YnabApi in ein BB-Interface, Token, Budget, Umschalten und „ohne YNAB“ aus Vertrag, Server und Client entfernen, Fixtures auf den Stand ohne YNAB" (refactor) — `backlog/ynab-sync-km6rx-einstellungen-und-client-ohne-ynab.md`
- **ynab-sync-k9r4v** — "Kann-Sammlung ynab-sync" (chore) — `backlog/ynab-sync-k9r4v-kann-sammlung-ynab-sync.md`
<!-- backlog-list:end -->


## Pointers

- Knowledge half (ADRs / research / concepts / BC README) for this BC: `../../knowledge/contexts/ynab-sync/INDEX.md`
