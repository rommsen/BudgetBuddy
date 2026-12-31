---
id: design-system-k8s2m
title: "Kann-Sammlung design-system"
status: backlog
type: chore
context: design-system
created: 2026-11-07
completed:
depends_on: []
blocks: []
tags: [review, design, a11y, styleguide]
related_adrs: [0087]
related_research: []
prior_art: []
---

## Why
Sammelstelle für Befunde, die stimmen, aber die Schwelle der Backlog-Disziplin (CLAUDE.md) nicht erfüllen. Nichts davon wird automatisch gebaut.
Am 2026-12-23 am Code durchgesehen und neu geschrieben. Die früheren Einträge stehen im Git-Verlauf dieser Datei.

## Kann

**Layout am PC**
1. Das Panel neben der Liste ragt in Ruhelage unter den Bildrand, bis die Seite gescrollt ist (gemessen 2026-12-16 bei 1440 × 900: Budget 56 px, Kassenbuch 5 px). `.list-panel` rechnet ohne den Kopf darüber. „Minus ausgleichen“ behilft sich mit `PinnedPanel`.
2. Der Fokusring von Zeilen am Rand wird von Karten und Panels mit `overflow-hidden` abgeschnitten (Kategorien, Regeln, Inspektor, Historie-Filter). Ring nach innen wie `.account-choice-row`, danach Invariante 16 auf alle Vorfahren ausweiten.

**Meldungen**

3. Vier Wege in den Meldungsplatz (`ShowToast`, `ShowToastWithAction`, `PostFeedback`, `ShowFeedback`) auf `FeedbackNote` vereinheitlichen. Dann fallen `ToastType`, `FeedbackSlot.ofToast`, `splitWith` und `ToastSeparator` weg.

**Sweep**

4. Es fehlt eine Invariante „Text ragt nicht über den Rand seines Bedienelements“, mit Gegenbeweis. Zweimal im Review aufgefallen.

**Doku**

5. Styleguide §1 nennt Glow noch für positive Beträge und fokussierte Karten, §2 beschränkt ihn auf Hauptaktion und Rückmeldung (ADR 0087): §1 angleichen, ADR 0011 bekommt einen Nachtrag.

**Zurücktaste am Handy**

6. Popover und aufgeklappte Auswahlfelder sind keine Ebenen (ADR 0125): Zurück schließt das Sheet, in dem sie stehen, oder verlässt die Seite (Worker design-system-b4k7r).
7. Dass Esc in einem `FilterPopover` innerhalb eines Sheets unter 1024 px nur das Popover schließt, prüft kein Browser-Test (`preventDefault` in `FilterPopover.fs`, Fokus außerhalb des Kategorie-Pickers; Review design-system-b4k7r).

**Weitere Bausteine ohne Aufrufer**

8. Ohne Aufrufer in Seiten und Galerie: `Loading.ring`, `dots`, `cardLoading`, `buttonSpinner`, `progressIndeterminate`, `withShimmerNeon`, `withShake`, `successMessage`, `statsGridSkeleton`, `Modal.alert`, `loading`, `fullScreen`, `custom`, `footerWithLeft`, `ErrorDisplay.hero`, `fullPage`, `forRemoteData`. Vier davon empfiehlt Styleguide §5 noch (`statsGridSkeleton`, `hero`, `fullPage`, `forRemoteData`). `PageHeader.calm` steht nur in der Galerie. In `styles.css` nutzt keine F#-Datei `.progress-track`, `.progress-segment` samt Farben, `.tx-actions`, `.tx-payee-edit`, `.top-action-bar*` (Worker und Review design-system-cz7w7). `.date-header` nutzt nur noch das Skeleton in `Loading.fs`, mit 52 px Abstand für eine Filterzeile, die es nicht mehr gibt.

**Screenreader**

9. Der Toast am PC (`Toast.single`) trägt weder `role` noch `aria-live`, ein Screenreader sagt dort keine Meldung an (Worker budgeting-v7e3k).
10. Der Satz in `Card.emptyState` steht in `text-text-muted/70`, auf der Karte 3,2 zu 1 statt 4,5 zu 1 (Review zu budgeting-s0shb). `emptyStatePlain` ist behoben, `emptyState` trifft jede Seite mit leerem Zustand.

**Hover in weiteren Listen**

11. Auf `surface-elevated` heben sich diese Listen weiter mit `surface-hover` (1,05 zu 1) statt `surface-hover-strong`: Zeitraum-Menü und Kategorienauswahl der Reports (`Report.periodOption`, `Report.categoryFilter`), Fragen-Menü (`Detail.fs`, `ask-menu`), Erklärung zur Überziehung (`Explanation.cause`) (Worker design-system-wvcej).
12. In Auswahllisten sehen die Zeile unter der Maus und die per Pfeiltaste markierte gleich aus. Liegen sie auf zwei Zeilen, erkennt man nicht, welche Enter nimmt (Verifier design-system-wvcej). Der Kommentar an `PayeePicker.rowClassFor` nennt einen Aufrufer im Filter des Kassenbuchs, den es nicht gibt.
13. Ein abgelehntes Memo-Feld zeigt mit Fokus den Rand im Akzent statt in Rot: `AutoGrowTextarea` (`Input.fs`) setzt `input-invalid-edge` nicht, anders als `Input.text` (Review ledger-y73w7).

**Buddys Gesicht (design-system-de2yr)**

14. Kein Test merkt, wenn der Flug nach einem Deploy ausfällt, weil beim Lesen der Version gerade der Wechsel läuft (`flyByPossible` in `DeployFlight.fs`). Der Mutant `flyByPossible = allowedNow` überlebte im Review-Lauf.
15. Geht beim Abruf der Bank die Antwort verloren und scheitert auch das Nachlesen der Sitzung, liest das Gesicht nicht neu und folgt erst beim nächsten Anlass (Verifier).
16. `scripts/buddy-flug.test.mjs`: Die gestellte Uhr von Playwright stand unter Last in zwei roten Läufen wieder auf der Startzeit. Die betroffenen Teile von `[flow:buddy-wechsel]` laufen seitdem mit der echten Uhr, die übrigen Flüge brauchen die gestellte weiter. Der Grund (Test-Review design-system-jynde): In Playwright 1.56.1 setzt ein noch laufender Takt die Zeit nach `pauseAt` zurück (`_advanceNow` in `ClockController`), in 1.57.0-alpha steht eine Sperre dagegen. Playwright auf ein stabiles Release mit dieser Sperre heben und `holdClock` wieder durch `pauseAt` ersetzen.
17. Kein Test verschiebt Buddys Kopf im Flug (Adressleiste am Handy klappt ein), er soll dann am neuen Ort landen (`near` in `buddy-flug.mjs`, Test-Review design-system-jynde).
18. Der rote Badge „1 von 2 fehlgeschlagen“ in der Budget-Historie hat auf der Hover-Fläche der Zeile 4,46 zu 1 statt 4,5 zu 1. Am PC steht das als Ausnahme im Sweep (`budget-historie`). Am 2026-12-31 meldete ein Sweep-Lauf es einmal auch bei 412 px, wo es kein Hover gibt, und brach den Deploy ab; zehn Wiederholungen und der nächste Lauf waren grün, der Auslöser ist offen. Mit genug Kontrast auf der Hover-Fläche entfielen Ausnahme und Fehlalarm.
19. Der Satz in `Card.emptyState` (etwa „Keine Konten“) steht in `text-text-muted/70`, gerechnet 3,2:1 auf der Karte, verlangt sind 4,5:1. `text-text-secondary` reicht, wirkt aber auf alle leeren Zustände (Review zu banking-import-nqgt0).
20. Der Erklärsatz unter einem Feld (`HelpText` in `Input.groupWith`) hängt nicht am `aria-describedby`, nur der Fehler. Ein Screenreader liest ihn nicht vor (Review zu banking-import-nqgt0).
