---
id: budgeting-k7m3q
title: "Kann-Sammlung budgeting"
status: backlog
type: chore
context: budgeting
created: 2026-11-20
completed:
depends_on: []
blocks: []
tags: [review, ui]
related_adrs: []
related_research: []
prior_art: []
---

## Why
Kann-Sammlung des BC nach der Regel Backlog-Disziplin in CLAUDE.md. Funde ohne Geld-, Daten-, Sicherheits- oder Alltagsfehler kommen als Zeile hierher. Sie wird nie automatisch gebaut.

## What
- Work-Lauf 2026-11-20 (budgeting-gtrgk): bei offener Verschiebung nimmt deren Hinweis im festen Bereich des Sheets bei 320 px fast die ganze Höhe, die Tab-Leiste rückt unter den Rand (vorher schon so).
- Work-Lauf 2026-11-20 (budgeting-gtrgk): nach einem Fehler stehen „Erneut senden“ am Hinweis der offenen Verschiebung und in der roten Zeile doppelt da.
- Work-Lauf 2026-11-20 (budgeting-y1kkr): nach erfolgreichem „Erneut senden“ (alle Zeilen geschrieben) gibt es kein „Rückgängig“; die Task nennt nur die letzte Verschiebung aus dem Tab.
- Work-Lauf 2026-11-20 (budgeting-y1kkr): ein Doppeltipp auf „Rückgängig“ zeigt beim zweiten Tipp gelb „Eine Verschiebung läuft noch“; der Auftrag geht nur einmal hinaus.
- Work-Lauf 2026-11-20 (budgeting-p3sk0): ist der Monat beim ersten Betreten der Übersicht noch nicht geladen und dauert das Laden länger als 0,9 s, ist das Leuchten der neu angepinnten Kategorie vorbei, bevor die Zeile erscheint.
- Work-Lauf 2026-11-20 (budgeting-p3sk0): auf einem anderen Gerät angepinnte Kategorien leuchten beim nächsten Betreten nach einem Neu-Lesen ebenfalls.
- Work-Lauf 2026-11-20 (budgeting-sx9v5): verlässt man „Targets prüfen“ vor der Antwort auf „übernehmen“, geht die Rückmeldung verloren (auch eine Ablehnung).
- Work-Lauf 2026-11-20 (budgeting-sx9v5): der Satz „wird gleich neu gelesen“ steht auch nach gescheitertem Neu-Lesen noch da.
- Work-Lauf 2026-11-20 (budgeting-sx9v5): eine Ablehnung zu einem Target kann im Sheet einer anderen Kategorie landen, wenn inzwischen gewechselt wurde.
- Review-Lauf 2026-11-20: in Overview stehen `pinSaveNotice` und `pinStep` mit derselben Bedingung (`PinsSaved (Error _)` bei `Pins = Success sent`); die Wurzel könnte `overview'.PinError` nach dem Schritt lesen.
- Work-Lauf 2026-11-21 (budgeting-m5pqn): viele Handler-Tests lesen feste Monate in der geteilten Test-DB; seit es den YNAB-Stand gibt, hängt ein reines Lesen davon ab, welcher Test den Monat zuletzt beobachtet hat (etwa `TargetChangeTests` „Ein in YNAB geändertes Goal …“). Eigene Monate oder Beobachten vor dem Lesen würde es festigen.
- Work-Lauf 2026-11-21 (budgeting-m5pqn): Befehle planen auf YNABs Verfügbar, die Seite zeigt BBs abgeleitetes; weichen Kassenbuch und YNAB ab, kann eine Prüfung auf Verfügbar im Befehl andere Zahlen sehen als die Seite.
- Work-Lauf 2026-11-21 (budgeting-nyx75): Kassenbuch-Filter (`CategoryMultiSelect`) und Bob (`BotApi.getCategories`) bieten Kategorien einer deaktivierten Gruppe weiter an, wie bei einzeln deaktivierten.
- Work-Lauf 2026-11-21 (budgeting-nyx75): ein YNAB-Stand von vor der Spalte `group_id` kennt die Gruppe nicht; bis der Monat neu beobachtet wird, zeigt die Budget-Seite Kategorien einer frisch deaktivierten Gruppe ohne Geld noch (bei alten Monaten womöglich dauerhaft). Kein Geld wird unsichtbar.
- Work-Lauf 2026-11-21 (budgeting-nyx75): der Styleguide zeigt `Button.quietTextFor` weiter mit „Umbenennen“ als Beispieltext; der Satz unter „Was hier nicht passiert“ in der README (Kategorien anlegen oder umbenennen bleibt in YNAB) ist seit budgeting-pscgb überholt.
- Work-Lauf 2026-11-21 (budgeting-yx51n): das erste Festhalten des Rahmens läuft nicht unter `MonthGuard`; liest der Rahmen ohne Stand YNAB, während eine Rückschreibung im letzten Monat das Fenster erweitert, kann das Festhalten die Erweiterung überschreiben (nur direkt nach dem Deploy, das Fenster wird nur kleiner, kein 404).
- Review-Lauf 2026-11-21: eine in BB angelegte oder verschobene Kategorie fehlt bis zum Nachziehen (budgeting-ffjk9) im gehaltenen Katalog des Rahmens; `checkedWrite` ruft nach dem Schreiben ohnehin `RefreshMirror` (`GET /categories`) auf, aus dieser Antwort ließe sich der Katalog ohne weiteren YNAB-Aufruf mit festhalten. Beim Verfeinern von budgeting-ffjk9 mitdenken.
- Work-Lauf 2026-11-21 (budgeting-ffjk9): `markMonthsAfterStaleOn` markiert M+1 unter der Sperre von M; läuft gleichzeitig ein Nachziehen von M+1, behält M+1 bis zum nächsten Öffnen nach 60 s den alten Vortrag (nur Anzeige, Befehle lesen YNAB frisch; schwächt ADR 0101 Punkt 5 für das Merkmal veraltet).
- Work-Lauf 2026-11-21 (budgeting-ffjk9): das Nachziehen des Rahmens läuft ohne Sperre und kann einen Monat, den `monthOpenedBy` gerade geöffnet hat, für bis zu 5 min wieder fallen lassen (nur Navigation).
- Review-Lauf 2026-11-21 (budgeting-ffjk9): beobachtet das Nachziehen in M ein in YNAB geändertes Zugewiesen (`AssignmentChangeObservedInYnab`), ändert sich auch der Vortrag von M+1, M+1 wird aber nicht als veraltet markiert (die 60-s-Frische fängt es ab). `recordObservationOn` könnte dann `markMonthsAfterStaleOn` aufrufen.
- Review-Lauf 2026-11-21 (budgeting-ffjk9): das `try … with` um `markMonthsAfterStaleOn` in `recordWriteBackOn` ist ungetestet (eine gescheiterte Markierung darf den Befehl nicht kippen).
- Review-Lauf 2026-11-21 (budgeting-ffjk9): der Layout-Zustand `budget-ynab-stand-alt` prüft nicht, dass der Hinweis über der Leiste Monatserster steht.
- Work-Lauf 2026-11-30 (budgeting-q8m4z): beim Öffnen des Panels „Minus ausgleichen“ am PC rückt die Seite, damit das haftende Panel unter dem Kopf steht (`PinnedPanel`); die Liste springt dabei.
- Work-Lauf 2026-11-30 (budgeting-q8m4z): das Sheet „Minus ausgleichen“ wird am Handy nur offen gerendert und fährt deshalb nicht aus, sondern verschwindet.
- Work-Lauf 2026-11-30 (budgeting-q8m4z): der gesperrte Knopf „… zurücknehmen“ nutzt die Sperr-Optik des DS (Akzent gedimmt) statt der grauen Fläche der Skizze.
- Review-Lauf 2026-11-30 (budgeting-q8m4z): ein Abbruch im Sheet „Minus ausgleichen“ (`CallLost`, `UndoLost`, `RetryLost`) frischt den Monatsrahmen nicht auf, `MoveCallLost` tut es über `frameDueAfterLostCall`.
- Review-Lauf 2026-12-01 (budgeting-pb4wf): `Domain.underfunded` nimmt `assigned`, `movedAway`, `carryover` und `activity` als vier `Money` nebeneinander, ein Vertauschen merkt der Compiler nicht. Bei der nächsten Änderung die Beträge in einen Record legen.
- Review-Lauf 2026-12-01 (budgeting-pb4wf): kein Test dafür, dass `AssignmentWrittenBackToYnab` für eine nicht mehr offene Verschiebung `ConfirmedMovedAway` nicht setzt (`Assignments.fs`, Open-Prüfung).
- Modeling 2026-12-02 (budgeting-z3we7): war die Kategorie schon auf einem anderen Gerät pausiert, meldet Pausieren aus der Vorschau Erfolg ohne Ereignis, und „Rückgängig“ hebt dann diese fremde Pause auf. Für einen Nutzer hinnehmbar.
- Work-Lauf 2026-12-02 (budgeting-z3we7): Der Layout-Sweep misst seitliches Scrollen nur am Dokument, nicht in einem inneren Scrollbereich (die Liste der Vorschau scrollte 12 px seitlich, gesehen nur im Screenshot).
- Review-Lauf 2026-12-02 (budgeting-z3we7): `Input.checkboxNative` könnte auf `checkboxNativeWhen false` aufsetzen, damit die zwei Bausteine nicht auseinanderlaufen; vorher prüfen, ob `shrink-0` an allen Stellen passt.
- Review-Lauf 2026-12-02 (budgeting-z3we7): Am PC steht zwischen „Zu verteilen danach“ und der Zeile über den Knöpfen etwa 8 px mehr Luft als in der Skizze (`md:min-h-10` plus Abstand des Containers).
- Review-Lauf 2026-12-02 (budgeting-z3we7): `Button.rowIconAction` behält `hover:bg-surface-hover` nach einem Tipp am Handy; die Hover-Fläche hinter `@media (hover: hover)` legen, wie andere Bausteine.
- Review-Lauf 2026-12-04 (budgeting-r6c4t): Die Art einer Vergleichszeile geht als nackter `string` durch Port und Persistenz (`OneStepBacktestKind`), neben dem Monat als zweitem `string`. Spätestens mit der zweiten Art in budgeting-f9m2x ein DU `ComparisonKind` mit Textabbildung in der Persistenz.
- Review-Lauf 2026-12-04 (budgeting-r6c4t): Vergleichszeilen eines Monats, der aus dem 25-Monats-Fenster fällt oder neu 404 liefert, bleiben mit altem `compared_at` in `budget_balance_comparisons` stehen. Bei der Durchsicht mit Roman nach `compared_at` filtern, oder `backtest` löscht vorher die Zeilen der Art außerhalb der Referenzmonate.
- Work-Lauf 2026-12-05 (budgeting-f9m2x): Kommt der Saldo aus demselben Kassenbuch, zeigt bei einer fehlenden Buchung nur die Kategorie-Zeile die Abweichung, die Lücke der Kontrollsumme bleibt 0. Das ist gewollt; die spätere Anzeige (budgeting-q2h9k) sollte es erklären.
- Work-Lauf 2026-12-05 (budgeting-f9m2x): `bbMonthsWith` lädt alle Buchungen, die nicht in YNAB sind, ohne Datumsfilter. Reicht, solange es wenige sind.
- Work-Lauf 2026-12-05 (budgeting-f9m2x): Liefert `GET /months` eine leere Liste, hält die Referenz kein Kettenende, gilt nie als frisch und wird bei jeder Prüfung neu gelesen. Kommt praktisch nicht vor.
- Work-Lauf 2026-12-05 (budgeting-f9m2x): Die Ursache „noch nicht in YNAB“ ist nur per Domain-Test belegt; das Umrechnen der Buchungen in `bbMonthsWith` hat keinen Handler-Test (das Fake-Kassenbuch liefert dort immer eine leere Liste).
- Work-Lauf 2026-12-05 (budgeting-f9m2x): Der README-Bullet „Ketten-Rücktest“ nennt in der Ursachenliste „gleich“ nicht und erwähnt die Zeilen für interne Kategorien mit Aktivität nicht, die `chainMonthRows` auch schreibt.
- Work-Lauf 2026-12-05 (budgeting-f9m2x): Die Gegenprobe im Test „Überziehung im laufenden Monat“ prüft nur die Rechnung `toBeBudgetedAsReported 100000 300000`, sie rechnet keine Kette, die am laufenden Monat endet.
- Review-Lauf 2026-12-05 (budgeting-f9m2x): Die Ursache „noch nicht in YNAB“ greift nicht bei Buchungen mit Duplikat-Verdacht. Die Aktivität kommt aus `loadCategoriesEntries` (nur `deleted_in_ynab = 0`), die Erklärung aus `loadEntriesNotLinkedToYnab` (zusätzlich `possible_duplicate IS NULL`). Die Zeile steht dann als abweichend; dasselbe wirkt auf `control-sum`. Braucht einen eigenen Lader im Kassenbuch.
- Review-Lauf 2026-12-05 (budgeting-f9m2x): Liefert `BalancesAtMonthEnds` ohne Eintrag für einen Monat, trägt der Monat den Grund „Kontosalden nicht lesbar“ (`QueryHandlers.bbMonthsWith`), obwohl nur der Saldo dieses Monats fehlt.
- Review-Lauf 2026-12-05 (budgeting-f9m2x): `ReferenceWorker` nimmt L per `List.max` über die Schlüssel aus `GET /months` und verlässt sich auf das Format `yyyy-MM-dd`; ein anderes Format endet als `FormatException` im Log.
- Review-Lauf 2026-12-05 (budgeting-f9m2x): Wirft `SaveComparisons` (statt `Error` zu liefern), gehen in `saveAll` die restlichen Monate des Rücktests verloren; der `try` je Monat würde das trennen.
- Review-Lauf 2026-12-05 (budgeting-f9m2x): Die Gegenprobe zum Test „… nur bei offener Rückschreibung deren Ursache, sonst abweichend“ (Bedingung auf `s.Open` in `chainMonthRows` streichen) ist nicht ausgeführt, nur durchdacht.
- work-Lauf 2026-12-05 (budgeting-j5v7a): `anchorTotalsWith` lädt beim Anhängen eines Ankers alle Kassenbuch-Buchungen ab der ersten Buchung. Das passiert höchstens einmal am Tag, die Last ist aber nicht gemessen.
- work-Lauf 2026-12-05 (budgeting-j5v7a): Ist der Anker unverändert, steht täglich die Zeile „YNAB-Anker für … unverändert“ im Log. Sie könnte entfallen.
- Review-Lauf 2026-12-05 (budgeting-j5v7a, review-backend): `queryLatestAnchorOn` (`src/Server/Budgeting/Persistence.fs`) lädt und dekodiert jeden Anker aller Monate, jeder trägt alle Kategorien samt Bezugssummen. Heute ohne Aufrufer in der Produktion. Vor dem ersten Request-Pfad (budgeting-q2h9k) auf den jüngsten Anker-Stream begrenzen (`ORDER BY` und `LIMIT` über `events`).
- Review-Lauf 2026-12-05 (budgeting-j5v7a, review-tests): `anchorTotalsWith` grenzt den Ankermonat doppelt ab (Monatsliste bis A und `day <= last` in `total`). Eine der beiden entfernen oder als bewusste Doppelung kommentieren.
- Review-Lauf 2026-12-05 (budgeting-j5v7a): `anchorOf` reicht einen fehlenden Zufluss jetzt als `Error` durch; der Zweig ist heute nicht erreichbar (`endOfMonthToBeBudgeted` liefert vorher `NotComputed`) und hat deshalb keinen Test.
- work-Lauf 2026-12-05 (budgeting-vksa6): Kommt `FrameLoaded` während eines Monatswechsels (Monat gewählt, Antwort steht aus), bleibt die alte Liste bis zur Antwort des Wechsels stehen statt `Loading`. Gewollt, aber ohne eigenen Test außerhalb der Aufzählung aller Folgen.
- work-Lauf 2026-12-05 (budgeting-vksa6, Verifier): Die Aufzählung aller Folgen begrenzt offene Lesen auf drei und beantwortete auf zwei; Antworten auf ältere Lesen darüber hinaus schickt sie nie.
- Review-Lauf 2026-12-05 (budgeting-vksa6, review-design): Der Styleguide §7.13 regelt nur den Fehlerfall (`Feedback.stateHint`). Vorschlag für einen Satz dort: „Liest eine Seite einen gezeigten Stand still neu (Betreten, Rückkehr), bleibt er ohne Ladeanzeige stehen; nur Aktionen, die den neuen Stand brauchen, sind gesperrt; scheitert es, steht der Hinweis“. Deckt budgeting-vksa6 und budgeting-r7t3k ausdrücklich.
- Review-Lauf 2026-12-05 (budgeting-vksa6, review-frontend): `select` und `applyFrameRefreshed` in `src/Client/Components/Budget/Month.fs` geben weiter einen Bool zurück („nichts“ oder „Aufrufer lädt“). Zwei Ausgänge, keine Doppeldeutung; bei einem dritten Ausgang auf einen DU wie `FrameOutcome` umstellen.
- Review-Lauf 2026-12-05 (budgeting-vksa6): Die Aufzählung aller Folgen beim Betreten läuft jetzt über 1396926 Schritte in rund 5 s (vorher 237830). Wird sie zu langsam, den weiterrückenden Rahmen aus dem Alphabet nehmen (dann 553488 Schritte).
- work-Lauf 2026-12-05 (budgeting-q2h9k): Das Lesen der Budget-Seite lädt je Aufruf die Summen bis zum Ankermonat ab der ersten Buchung (`anchorTotalsWith`) und BBs Eingaben für rund 14 Monate samt Salden aller Konten (`bbMonthsWith`; die Salden braucht nur der Vergleich). Die Last ist nicht gemessen; eine Variante ohne Salden für das Lesen spart einen Ladevorgang. Review-Lauf 2026-12-05 (review-backend): Denselben Endpoint `getBudgetMonth` ruft auch die Übersicht auf (`src/Client/Components/Overview/State.fs`), sie liest die beiden BB-Felder nicht und zahlt die Kette trotzdem; ein Weg ohne Kette für die Übersicht spart das.
- work-Lauf 2026-12-05 (budgeting-q2h9k): `budget_balance_comparisons` hat keine Ansicht in BB; die Zeilen `laufend` liest man heute nur in der Datenbank.
- work-Lauf 2026-12-05 (budgeting-q2h9k): Ein Verhaltenstest für `budgetApiWith` mit Kette bräuchte eine eigene Datenbank für `budgetApiWith` (heute fest `Persistence.getConnection`); bis dahin belegt der Strukturwächter `findMissingApiWirings` den Live-Anschluss.
- Review-Lauf 2026-12-05 (budgeting-q2h9k, review-design): Die drei Hinweise „Kassenbuch: x, YNAB: y“, „Vortrag BB: x, YNAB: y“ und „BB rechnet: x“ setzen den Betrag in der Fließschrift ohne `tabular-nums`; Styleguide §1 und §4 wollen Zahlen in Mono (Muster `ReviewCard.fieldNote`: Satz in Sans, Betrag als Mono-Span). Wenn, dann alle drei zusammen.
- Review-Lauf 2026-12-05 (budgeting-q2h9k, review-backend): `runningChainMonths` misst das Fenster ab dem späteren von laufendem und gezeigtem Monat; ein weit künftiger gezeigter Monat verlängert es. Bei Gelegenheit gegen laufender Monat plus `MaxMonthsAfterCurrent` kappen.
- Review-Lauf 2026-12-05 (budgeting-q2h9k, review-backend): `inputsOfBbMonth` setzt im Fehlerfall `Guid.Empty` als Inflow-Id und überschreibt danach `Inflow`; lesbarer wäre `inflowId: Guid option` in `inputsOfBbMonthFor`.
- Bestandsreview 2026-12-05, Gruppe G4 (Bericht `.agentheim/knowledge/reviews/2026-12-05-budgeting.md`): Budget-Ansichten uneinheitlich (13 Befunde, mittel): gewählte Zeile ohne `ListRoles.selectedRow`, Leerzustände ohne `Card.emptyState`, „Abbrechen“ als `Secondary`, Panelköpfe ohne `Detail.sheetHead`, Verfügbar in „Angepinnt“ von Hand, „Ohne Empfänger“ statt „ohne Payee“, „Im Minus“ gegen „Überzogen“, rohe Schriftklassen. Überschneidet sich mit budgeting-wnkgj.
- Bestandsreview 2026-12-05, Gruppe G5: Zustand des Budget-Clients (6 Befunde, niedrig): `MoveInFlight` neben `TabSend`, drei `ReturnPending`-Flags, die Wurzel schreibt `Budget.SheetLine` direkt, `retryTargetToYnab` wird ohne Befehls-Id wiederholt, Kommentare mit „Toast“ und „live aus YNAB“ veraltet.
- Bestandsreview 2026-12-05, Gruppe G6: Tests (12 Befunde, mittel): Quelltext-Teilstrings in `CategoryPickerTests.fs` und `TargetsApplyClientTests.fs:293`, Zuweisen-Schlange ohne Aufzählung der Reihenfolgen, `markFlashMs` als Konstante statt `CmdTiming.expectAfter`, Wortlaut-Asserts auf Literale, doppelter Test zu `ynabErrorText`, Kennung `[tastatur]` an einem Mausklick.
- Bestandsreview 2026-12-05, Gruppe G7: Kleinkram Server (5 Befunde, niedrig): `LocalReadFailed` für einen gescheiterten Schreibvorgang (`Categories.fs:192`), `logReadFailure` für Schreibfehler, `ApplicationId = string Guid.Empty` als Sonderwert, veraltete Kommentare an `budgetApiWith` und `MovePlan`.
- Bestandsreview 2026-12-05, verworfen mangels Regel, zur Erinnerung: stille Rückfälle ohne Log (`Categories.fs:328`, `QueryHandlers.fs:69`, `YnabClient.fs:313`), neuer `HttpClient` je PATCH (`YnabClient.fs:469`), doppelte Helfer (`ReferenceWorker.fs:106`, `Pause.fs:42`, `State.fs:641`), ungenutztes `previewDetailText`.
