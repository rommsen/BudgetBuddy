# Budgeting — Index (task board)

Catalog of this bounded context's tasks by status.

> Updated by: `modeling` (tasks), the lifecycle verbs (promote / claim / complete / capture / dismiss / bounce / reroute).
> Hand-edits are fine but the verbs will append at the section markers below.

---

## Tasks by status

<!-- task-counts:start -->
- **Backlog:** 3
- **Todo:** 0
- **Doing:** 0
- **Done:** 125
<!-- task-counts:end -->

### Todo
<!-- todo-list:start -->
<!-- todo-list:end -->

### Doing
<!-- doing-list:start -->
<!-- doing-list:end -->

### Done (current-month entries live; older months archived verbatim under `done-archive/` — kept for prior-art search, ADR-0039 convention)
<!-- done-list:start -->
- **budgeting-xzcnk** — "Überzogene Kategorien zusammen decken geht immer, auch wenn Zu verteilen dadurch ins Minus geht oder schon im Minus ist" (feature) — `done/budgeting-xzcnk-ueberzogene-decken-auch-ins-minus.md`
- **budgeting-kr517** — "Budget: Historie zeigt überall den heutigen Kategorienamen, „Zu tun“ sagt „überzogen“, Targets anwenden ohne „3 von 3“ und „geschrieben“" (feature) — `done/budgeting-kr517-namen-und-woerter-pruefliste.md`
- **budgeting-s0shb** — "Report „Ausgabenentwicklung“ auf der Seite Reports: wofür mehr und wofür weniger ausgegeben wurde als in denselben Monaten davor, mit Ursache und Sprung zu den Buchungen" (feature) — `done/budgeting-s0shb-report-veraenderung.md`
- **budgeting-cjv3s** — "Lesesicht „Ausgabenentwicklung“: vergleicht die Ausgaben je Kategorie in einem Zeitraum mit denselben Monaten davor und nennt, ob öfter oder teurer gebucht wurde" (feature) — `done/budgeting-cjv3s-lesesicht-veraenderung.md`
- **budgeting-wnkgj** — "Budget-Ansichten angleichen: Breite am PC, Köpfe, gewählte Zeile, Suche" (feature) — `done/budgeting-wnkgj-budget-angleichen.md`
- **budgeting-c6t9m** — "„Zu tun“ auf der Übersicht bietet an, alle überzogenen Kategorien zusammen zu decken, zusätzlich zu den einzelnen" (feature) — `done/budgeting-c6t9m-ueberzogene-zusammen-decken-aus-zu-tun.md`
- **budgeting-v7e3k** — "Am Handy steht die Ablehnung zu einer anderen Kategorie auch im offenen Sheet, mit deren Namen" (feature) — `done/budgeting-v7e3k-ablehnung-im-offenen-sheet.md`
- **budgeting-nv1td** — "Lehnt BB eine Zuweisung ab, nachdem Roman die Budget-Seite oder die Kategorie gewechselt hat, erfährt er es nicht" (bug) — `done/budgeting-nv1td-ablehnung-geht-beim-verlassen-verloren.md`
- **budgeting-wks7m** — "„Minus ausgleichen“ nimmt nach einem abgebrochenen Aufruf den Betrag ein zweites Mal zurück" (bug) — `done/budgeting-wks7m-minus-ausgleichen-nimmt-doppelt-zurueck.md`
- **budgeting-nnn6y** — "Budget-Historie nennt in BB angelegte Targets „unbekannte Kategorie“" (bug) — `done/budgeting-nnn6y-historie-unbekannte-kategorie.md`
- **budgeting-c0kty** — Ladezeit des Budgets auswerten und entscheiden, was sie senkt (Monat im Client aufheben, eine Anfrage, Readmodel) (spike) — `done/budgeting-c0kty-ladezeit-budget-auswerten.md`
- **budgeting-tehy1** — "YNAB-Rückbau 4: Budget ohne YNAB. Zweig WithYnab, Rahmen und Monat aus YNAB, Vergleich mit YNAB, Targets nach YNAB, Übernahme- und Referenz-Dienst, Kategorie-Port nach YNAB und Filter „ausgeblendet“ entfernen; Stand, Monatsfenster und Anker bleiben lesbar" (refactor) — `done/budgeting-tehy1-budget-ohne-ynab.md`
- **budgeting-wbvzn** — "Ein Übertrag über die Budget-Grenze wirkt im Budget: ins Konto außerhalb ist eine Ausgabe mit frei wählbarer Kategorie, zurück eine Einnahme nach „Zu verteilen“" (feature) — `done/budgeting-wbvzn-uebertrag-ueber-die-budget-grenze.md`
- **budgeting-rfa0h** — "Regel-Formular zeigt alte Kategorien bis zum Neuladen der App" (bug) — `done/budgeting-rfa0h-regel-formular-zeigt-alte-kategorien.md`
- **budgeting-tzvbs** — "Nach „Minus ausgleichen“ und „decken“ rechnet das Feld Zugewiesen mit dem alten Wert" (bug) — `done/budgeting-tzvbs-zugewiesen-nach-ausgleichen-mit-altem-wert.md`
- **budgeting-wjcqg** — "Regeln, die noch von der Übernahme aus YNAB ausgehen" (bug) — `done/budgeting-wjcqg-regeln-die-noch-ynabs-uebernahme-voraussetzen.md`
- **budgeting-hv4t8** — Budget-Kopf nach der Prüfliste vom 15.12., Überziehung mit Grund und nächstem Schritt statt grauer Zeilen, „Verteilen“ gedämpfter, Historie und Monatserster am PC beschriftet (feature) — `done/budgeting-hv4t8-budget-kopf-ueberziehung-erklaeren.md`
- **budgeting-v7r2k** — Zu verteilen wie YNAB, eine Überziehung im laufenden Monat geht erst im Folgemonat ab, dazu ein Hinweis unter „Zu verteilen“ (bug) — `done/budgeting-v7r2k-ueberziehung-geht-erst-im-folgemonat-ab.md`
- **budgeting-me13q** — Budget-Panel ohne Auswahl mit Monatsübersicht und „Braucht dich“, Rückweg aus dem Detail, Gesamtvergleich mit der Skizze (feature) — `done/budgeting-me13q-budget-liste-fuehrt-das-auge.md`
- **budgeting-xq9zb** — Budget-Kopf mit Block Zu verteilen und Knopf „Verteilen“, Monatserster als eine Zeile mit drei Feldern (feature) — `done/budgeting-xq9zb-budget-kopf-block-und-monatserster.md`
- **budgeting-c9z7h** — Budget-Liste mit Verfügbar als Pille, „überzogen“ in Rot und Gruppenkopf mit Summen zum Einklappen (feature) — `done/budgeting-c9z7h-budget-liste-pille-und-gruppenkopf.md`
- **budgeting-j0n8b** — Ladezeit des Budgets je Schritt ins Server-Log schreiben (Messung für die Entscheidung Readmodel) (chore) — `done/budgeting-j0n8b-ladezeit-budget-messen.md`
- **budgeting-px4n7** — Ohne YNAB „Kategorien verwalten“ als Knopf im Budget-Kopf statt Menü ⋮ (feature) — `done/budgeting-px4n7-kategorien-verwalten-als-knopf.md`
- **budgeting-m4r3z** — "Target mit Fälligkeit: „Zurücklegen“ oder „Auffüllen bis“ in BB wählbar, und der Fehlbetrag rechnet nach dieser Wahl" (bug) — `done/budgeting-m4r3z-zuruecklegen-oder-auffuellen-bei-faelligkeit.md`
- **budgeting-h4r7n** — "Historie ohne YNAB-Ziel: Bewegungen ohne Ergebnis nicht als „noch offen“ zeigen" (bug) — `done/budgeting-h4r7n-historie-ohne-ynab-ziel-bewegungen-ohne-ergebnis-nicht-als-n.md`
- **budgeting-mz7gg** — "Budget ohne YNAB: Seite und Übersicht lesen aus der Kette, Befehle ohne YNAB-Ziel nur in BB (Etappe 4 Punkt 1 Stufe 2)" (feature) — `done/budgeting-mz7gg-budget-ohne-ynab.md`
- **budgeting-ys1w7** — Report „Einnahmen und Ausgaben“ startet am PC wie am Handy (Einnahmen und Gruppen zu), dazu ein Schalter im Kopf, der alle Gruppen auf- oder zuklappt (feature) — `done/budgeting-ys1w7-report-gruppen-zu-und-schalter.md`
- **budgeting-rp097** — Report „Einnahmen und Ausgaben“ zeigt die Buchungen zu einem Betrag, am PC im Panel rechts, am Handy im Sheet einer Kategorie mit Balken je Monat (feature) — `done/budgeting-rp097-buchungen-zu-einem-betrag-im-report.md`
- **budgeting-jjy6p** — Seite „Reports“ mit dem Report „Ausgaben je Kategorie und Monat“, Einnahmen nach Payee, Gruppen mit Zwischensumme, Durchschnitt und Summe (feature) — `done/budgeting-jjy6p-report-ausgaben-je-kategorie-und-monat.md`
- **budgeting-t5ke3** — Lesesicht „Einnahmen und Ausgaben“ liefert je Monat eines Zeitraums die Einnahmen nach Payee und die Aktivität je Kategorie nach Gruppe, mit Durchschnitt über die vollen Monate (feature) — `done/budgeting-t5ke3-lesesicht-einnahmen-und-ausgaben-je-monat.md`
- **budgeting-w6s2a** — "Schreibwege der Seite Kategorien schreiben in BBs Kategorienliste: mit YNAB-Ziel zuerst YNAB und dessen Id, ohne YNAB-Ziel nur BB mit eigener Id" (feature) — `done/budgeting-w6s2a-schreibwege-der-kategorien-in-bbs-liste.md`
- **budgeting-h5n8x** — "Kategorie-Picker, Seite Kategorien und Regel-Editor lesen BBs Kategorienliste, ohne YNAB-Aufruf" (feature) — `done/budgeting-h5n8x-leser-auf-die-kategorienliste-umstellen.md`
- **budgeting-c4t7k** — "Kategorienliste in BB: Gruppen und Kategorien als eigener Zustand, gefüllt aus YNAB, mit Schattenvergleich je Spiegel-Lauf" (feature) — `done/budgeting-c4t7k-kategorienliste-in-bb-mit-schattenvergleich.md`
- **budgeting-kyxjj** — "Rückmeldungen im Budget: Spinner am falschen Knopf, Ablehnungen am falschen Platz, Farben uneinheitlich" (chore) — `done/budgeting-kyxjj-rueckmeldungen-im-budget.md`
- **budgeting-wyhhr** — "Budget-Grenze: Kategorie-Ids ungeprüft, Target-Übernahme rechnet den Monat in UTC" (bug) — `done/budgeting-wyhhr-kategorien-an-der-server-grenze.md`
- **budgeting-vk926** — "Minus ausgleichen: Sheet überlebt den Monatswechsel und verliert Antworten" (bug) — `done/budgeting-vk926-minus-ausgleichen-monatswechsel.md`
- **budgeting-q2h9k** — "Laufender Vergleich beim Nachziehen: BBs Vortrag und Zu verteilen gegen YNAB, die Abweichung steht im Kategorie-Detail und am Zu verteilen" (feature) — `done/budgeting-q2h9k-laufender-vergleich-und-hinweise.md`
- **budgeting-vksa6** — "Budget-Seite hält den Monat beim Ortswechsel: Rückkehr aus Kassenbuch, Übersicht oder Einstellungen zeigt den geladenen Monat sofort und liest still nach" (feature) — `done/budgeting-vksa6-budget-monat-beim-ortswechsel-halten.md`
- **budgeting-j5v7a** — "Anker: BB hält YNABs Vormonat täglich als Ereignis BudgetAnchoredFromYnab fest und führt spätere Änderungen an alten Buchungen über Bezugssummen nach" (feature) — `done/budgeting-j5v7a-anker-aus-ynabs-vormonat.md`
- **budgeting-f9m2x** — Rücktest als Kette mit BBs Soll und Kassenbuch gegen die nachgelesenen YNAB-Monate, dazu die Kontrollsumme über alle Konten (feature) — `done/budgeting-f9m2x-ketten-ruecktest-und-kontrollsumme.md`
- **budgeting-t6w3b** — "Spike: Probe im Test-Budget, was YNAB als Zu verteilen eines Monats meldet, wenn spätere Monate Geld zuweisen oder ins Minus gehen" (spike) — `done/budgeting-t6w3b-probe-zu-verteilen-ueber-monatsgrenzen.md`
- **budgeting-baw01** — Leiste Monatserster zeigt bei Minus in Zu verteilen den Betrag rot mit „ausgleichen“ und öffnet das Sheet „Minus ausgleichen“ (bug) — `done/budgeting-baw01-monatserster-ausgleichen-bei-minus.md`
- **budgeting-r6c4t** — BB rechnet Vortrag und Zu verteilen als reine Kette und prüft die Regeln im Ein-Schritt-Rücktest an nachgelesenen YNAB-Monaten (feature) — `done/budgeting-r6c4t-kette-und-ein-schritt-ruecktest.md`
- **budgeting-n4k8s** — "Spike: Probe im Test-Budget, wie YNAB eine unkategorisierte Buchung am Monatsende führt und was nach dem späteren Kategorisieren mit Vortrag und Zu verteilen geschieht" (spike) — `done/budgeting-n4k8s-probe-unkategorisiert-am-monatsende.md`
- **budgeting-ejezq** — "Fehlbetrag mit Fälligkeit: die Zahlung im Monat der vorigen Fälligkeit zählt nicht mehr als gedeckt, ein Jahrestarget stand sonst das ganze Jahr auf erfüllt" (bug) — `done/budgeting-ejezq-jahrestarget-zaehlt-die-zahlung-der-vorigen-periode-als-gedeckt.md`
- **budgeting-z3we7** — "Pausieren in Targets anwenden: jede Zeile der Vorschau kann ihr Target für den Monat pausieren, die Zeile verschwindet danach" (feature) — `done/budgeting-z3we7-pausieren-in-targets-anwenden.md`
- **budgeting-pb4wf** — "Fehlbetrag ohne Weggeschobenes: Geld, das Roman aus einer Kategorie in eine andere verschiebt, erhöht bei Monatlich und Wöchentlich den Fehlbetrag nicht" (feature) — `done/budgeting-pb4wf-fehlbetrag-ohne-weggeschobenes.md`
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
- **budgeting-sctz7** — "Erwartete Einnahmen hinterlegen: „Jeden Monat erwarten“ an einer Buchung, Liste in den Einstellungen, BB erkennt am Payee, ob das Geld da ist" (feature) — `backlog/budgeting-sctz7-erwartete-einnahmen-hinterlegen.md`
- **budgeting-wht0m** — "Ein Minus in Zu verteilen, das erwartete Einnahmen decken, ist gelb statt rot: Buddy, „Zu tun“, Budget-Kopf, „Minus ausgleichen“ und „Targets anwenden“" (feature) — `backlog/budgeting-wht0m-erwartete-einnahme-gelb-statt-rot.md`
- **budgeting-h9c3w** — "Kann-Sammlung budgeting" (chore) — `backlog/budgeting-h9c3w-review-befunde-sammlung.md`
<!-- backlog-list:end -->

## Pointers

- Done-list archive (entries rolled out beyond the live cap, if any): `done-archive/YYYY-MM.md` (ADR-0039 convention, agentic-workflow-c8j3w)
- Knowledge half (ADRs / research / concepts / BC README) for this BC: `../../knowledge/contexts/<bc-name>/INDEX.md`
