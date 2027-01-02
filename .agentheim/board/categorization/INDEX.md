# categorization — Index

Catalog of everything in this bounded context: tasks by status, ADRs scoped to this BC,
research touching this BC, and concept synthesis pages.

> Updated by: `model` (tasks), `work` (BC-scoped ADRs, concept page links), `research` (BC-scoped reports).

---

## Tasks by status

<!-- task-counts:start -->
- **Backlog:** 5
- **Todo:** 0
- **Doing:** 0
- **Done:** 14
<!-- task-counts:end -->

### Todo
<!-- todo-list:start -->
<!-- todo-list:end -->

### Doing
<!-- doing-list:start -->
<!-- doing-list:end -->

### Done (most recent first; older entries kept for prior-art search)
<!-- done-list:start -->
- **categorization-sr0zs** — "Regeln prüfen beim Abruf einen anderen Text, als BB anzeigt: aus dem Memo kopierte Muster greifen nie, das Formular sagt trotzdem „Greift auf diese Buchung“" (bug) — `done/categorization-sr0zs-regeln-pruefen-denselben-text-wie-die-anzeige.md`
- **categorization-eap1c** — "Regeln raus aus den Tabs des Kassenbuchs: eigene Unterseite mit „Zurück“, erreichbar über einen Knopf im Kopf, nicht bei Wertpapierkonten" (feature) — `done/categorization-eap1c-regeln-als-unterseite-des-kassenbuchs.md`
- **categorization-enp54** — "Regel aus einer Buchung zeigt sofort, ob sie auf diese Buchung greift: eigene Zeile im Formular, geprüft gegen Payee und Memo wie die Regel-Engine, Speichern bleibt frei" (bug) — `done/categorization-enp54-regel-aus-buchung-prueft-ob-sie-greift.md`
- **categorization-t6j00** — "Regeln ohne Toast (R3): gelöschte Regel als gestrichelte Zeile am Platz mit Rückgängig, gespeicherte Regel leuchtet kurz, Fehler an der Regel oder als Hinweis der Seite" (feature) — `done/categorization-t6j00-regeln-ohne-toast.md`
- **categorization-m47g8** — "Neue Regeln kommen ans Ende der Liste (niedrigste Priorität), aus der Buchung wie im Tab Regeln" (bug) — `done/categorization-m47g8-neue-regel-ans-ende.md`
- **categorization-n3sxw** — "Regeln ins Kassenbuch: Regeln als Tab neben den Buchungen statt eigener Seite" (feature) — `done/categorization-n3sxw-regeln-ins-kassenbuch.md`
- **categorization-f955d** — "Regeln: Inline-Formular nach Elmish, Abhängigkeit von budgeting lösen, Menü und Zeilen bedienbar, Testlücken schließen" (bug) — `done/categorization-f955d-regelformular-und-regelseite-nachziehen.md`
- **categorization-cgq35** — "Regelseite am Handy und per Tastatur" (bug) — `done/categorization-cgq35-regelseite-am-handy-und-per-tastatur.md`
- **categorization-msep5** — "Regeln speichern, importieren und sortieren fehlerhaft" (bug) — `done/categorization-msep5-regeln-speichern-importieren-und-sortieren-fehlerhaft.md`
- **categorization-wnxd6** — Regeln-Seite als ruhige Liste (schlanker Kopf, volle Breite, Tabelle statt Karten) (feature) — `done/categorization-wnxd6-regeln-seite-als-ruhige-liste.md`
- **categorization-gdrx8** — "Review-Spur: SyncTransaction hält Kategorisierungs-Schritte mit Zeitpunkt und Herkunft fest" (feature) — `done/categorization-gdrx8-review-spur-in-synctransaction.md`
- **ynab-k7m3q · Aktuellen Budgetwert (balance) hinter Kategorienamen im Picker anzeigen** — 2026-06-28 — — (Available pro Kategorie als farbcodierter Betrag im Import-/Split-/Quick-Add-Picker; ADR 0011; Verifier PASS iter 1) — `done/ynab-k7m3q-category-balance-in-picker.md`
- **cat-001 · Regel-Präzedenz per Hoch/Runter umsortierbar machen (UI)** — 2026-06-16 — — (e52b113; ▲/▼-Reorder, Backend `reorderRules` war fertig) — `done/cat-001-rule-reorder-ui.md`
- **Mobile Category Picker: keyboard-aware + ghost-click-frei** — 2026-06-11 — `done/2026-06-11-mobile-category-picker-keyboard-ghostclick.md`
<!-- done-list:end -->

### Backlog
<!-- backlog-list:start -->
- **categorization-gkrpn** — "Durchgehen zeigt zwei passende Regeln zur Wahl und merkt den Vorrang; weicht nur der Betrag einer Regel ab, bietet BB an, ihn anzupassen" (feature) — `backlog/categorization-gkrpn-regelkonflikt-und-neuer-preis-im-durchgehen.md`
- **categorization-a008q** — "Regeln auf dem Server: Vorrang je Paar statt Priorität, genauer Betrag als Bedingung, Treffer aus den Ereignissen, Umstieg der bestehenden Regeln; die Pfeile entfallen" (feature) — `backlog/categorization-a008q-vorrang-und-betrag-auf-dem-server.md`
- **categorization-xy7vk** — "Regeln prüfen: eigene Seite mit gerechneten Vorschlägen „Neue Regel?“, „Anpassen?“ und „Löschen?“, erreichbar über eine Zeile auf der Seite „Regeln“" (feature) — `backlog/categorization-xy7vk-regeln-pruefen.md`
- **categorization-k57rh** — "Regeln nach Kategorie: eine Zeile je Kategorie mit Mustern, letztem Treffer und Anzahl, Suche nach Händler, Vorrang für ein Paar statt der Prioritätenliste mit Pfeilen, genauer Betrag als Zusatzbedingung" (feature) — `backlog/categorization-k57rh-regeln-nach-kategorie-mit-vorrang.md`
- **categorization-fh9yx** — "Kann-Sammlung categorization" (chore) — `backlog/categorization-fh9yx-kann-sammlung-categorization.md`
<!-- backlog-list:end -->


## Pointers

- Knowledge half (ADRs / research / concepts / BC README) for this BC: `../../knowledge/contexts/categorization/INDEX.md`
