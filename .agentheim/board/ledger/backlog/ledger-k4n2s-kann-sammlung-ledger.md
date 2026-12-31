---
id: ledger-k4n2s
title: "Kann-Sammlung ledger"
status: backlog
type: chore
context: ledger
created: 2026-11-06
completed:
depends_on: []
blocks: []
tags: [ledger, review, design, test]
related_adrs: [0020, 0049, 0075]
related_research: []
prior_art: []
---

## Why
Sammelstelle für Befunde, die stimmen, aber die Schwelle der Backlog-Disziplin (CLAUDE.md) nicht erfüllen. Nichts davon wird automatisch gebaut.
Am 2026-12-23 am Code durchgesehen und neu geschrieben. Die früheren Einträge stehen im Git-Verlauf dieser Datei.

## Kann

**Handy und Lesbarkeit**
1. Trefferflächen unter 48 px: „×“ am aktiven Filter-Chip, 24 px breit (`ChipBar.fs`, zwei Ausnahmen in `scripts/layout-states.mjs` verweisen auf diesen Punkt), Betrag und Memo im Split-Editor (`Input.Small`).
2. Auswahl-Leiste am Handy: `.safe-area-pb` überschreibt `pb-[22px]`, ohne Inset fehlt unten der Abstand (`MultiSelect.barMobile`). Erst am Galaxy ansehen, der Befund folgt nur aus dem CSS.
3. Der Sperrgrund des Payees bei einem Übertrag steht nur als Hinweis am Pfeil, am Handy nicht lesbar. Als Text unter dem Feld zeigen (Styleguide §7.13).
4. Leertext in `Card.emptyState` in `text-muted/70` (im November 3,23:1 gemessen). `text-muted` ohne Abschwächung nehmen.

**Bedienung**
5. „Betrag“ am PC: Der Dialog öffnet ohne Fokus im Feld (`amountFormBody`), „Neue Buchung“ setzt ihn.
6. Ladefehler ohne „Erneut versuchen“: Kontoliste in „Neue Buchung“ und Ziele eines Übertrags im `CategoryPicker` (`accountsFailedText`).
7. Der Betragsfilter „Betrag von/bis“ schüttelt beim Tippen (`amountField`, `State = Input.Error`).

**Depot**
9. Ein Übertrag aus dem Wertpapierkonto, zu dem nie Stücke wegfallen (etwa eine Ausschüttung), hält ein Konto im Budget beim Kurseffekt, bis sich die Stückzahl passend ändert (`Ledger.Depot.valuationAmount`, ADR 0117). Das kann „Zu verteilen“ verschieben. Angehen, sobald es vorkommt.
10. Die Zeile „Übertrag ohne Änderung im Bestand“ enthält auch gewöhnliche Buchungen auf dem Konto.

**Tests und Werkzeuge**
11. Test fehlt: Kurseffekt einer ISIN, die in der letzten Bewertung nicht steht (`priceEffect` in `Depot.fs`).
12. Test fehlt: Eine gelöschte Bob-Buchung zählt weiter zur Tagesgrenze (ADR 0068). Der Code tut es.
13. `commitHandler` in `BotApi.fs` loggt einen gescheiterten Commit ohne Stack.
14. `scripts/screenshot-route.mjs` nimmt das Handy mit 390 statt 412 px auf.
15. `TODAY` in UTC in vier Browser-Tests (`ledger-memo`, `ledger-payee`, `ledger-split-cashback`, `ledger-split-editor`) und `layout-states.mjs`: kurz nach Mitternacht der Vortag. Vorbild `ledger-question.test.mjs`.
16. Property-Test zur Geld-Erhaltung je Monatsschritt, mit `getAccountBalancesAtMonthEnds` als Orakel. Ohne ihn hat die Funktion keinen Zweck und fällt weg.

**Umbau, wenn die Stelle ohnehin angefasst wird**
17. `updateCore` hat rund 3.640 Zeilen (November: 2.890). Erster Schnitt wäre das Durchgehen als eigene Komponente.
18. Die sechs Zeilenzustände (`ReviewMarkRowState` bis `PayeeRowState`) durch eine Menge laufender Befehle ersetzen; jeder schreibende Befehl gibt die geänderten Buchungen zurück, bisher nur Übertrag und Aufteilung (`ChangedEntries`).
19. `entryViewsOf` liest für jede Listenseite die Herkunft aller Buchungen. Vorher messen.
20. Kassenbuch und Regeln laden die Kategorien ohne Warten auf die Einstellungen (`CategoriesAwaitSettings` entfällt).

**Aufteilung**

21. Wird im selben Speichern eine Übertragszeile entfernt und eine andere auf ein drittes Konto umgestellt, ordnet BB die freien Gegenbuchungen nach Reihenfolge zu. Dann kann die Gegenbuchung der umgestellten Zeile samt eigenem Memo wegfallen. Ebenso geht bei zwei Zeilen auf einem Konto der Betrag vor dem Zeilen-Memo: Tauschen zwei Zeilen ihre Beträge, hängt ein eigenes Memo danach an der anderen Zeile. Die Salden stimmen in beiden Fällen (Worker und Review ledger-k5g7c).

**Nur noch von Tests benutzt**

23. `probeLedgerEventMigrationOn` und `LedgerEventMigrationProbe` (`src/Server/Ledger/Persistence.fs`) ruft in der Produktion niemand. Die Probe im Budget ist mit infrastructure-pdp2v entfallen (Worker infrastructure-pdp2v).

**Vereinfachen**

25. `KnownImportDecision` (`src/Server/Ledger/Domain.fs`) hat zwei Fälle mit derselben Wirkung, kein Ereignis. `planImport` fragt nur, ob die `import_id` bekannt ist. Der Typ und `knownImportDecision` können weg, `AlreadyImported` und `SkippedKnownImport` werden einer, `knownImports` liefert eine Menge (rund 20 Zeilen, sieben Testdateien). Bleiben muss: Eine nicht lesbare Buchung wird gemeldet statt übersprungen, und die Tests prüfen wartende, verworfene und zusammengelegte Buchungen weiter als bekannt (Review infrastructure-pdp2v).

**Tasten**

24. Am PC schließt Esc im Kassenbuch den Dialog „Abrufen“ nicht, weil die Seite die Taste nimmt (`KeyboardNavigation`). × und „Schließen“ gehen. Unter 1024 px ist es mit design-system-b4k7r behoben, `sheetOwnsEscape` müsste dafür „Abrufen“ auch ab 1024 px nennen (Conductor design-system-b4k7r, im Browser nachgestellt).

**Aus dem Bestandsreview vom 2026-12-24** (Fundstellen in `.agentheim/knowledge/reviews/2026-12-24-ledger.md`)

26. G5, Worte und Tasten: offene Split-Zeile heißt im Detail „kein Ziel“ statt „ohne Kategorie“, die Duplikat-Karte nennt am PC vier Tasten ohne Wirkung, „L Lena“ auch beim Zurücknehmen, fünf Schreibweisen für das Ziel eines Übertrags, „2 Split-Zeilen“ neben „Aufgeteilt“.
27. G6, Tests: Bobs Drosselung und Obergrenze an `liveDeps` ohne Test, `withChangedEntries` ohne Test für das gescheiterte Lesen, doppelte Fälle aus der Zeit mit YNAB streichen.
28. G7, Vereinfachen: `YnabError`-Fälle, `ByUser` und `PresetNeedsReview` ohne Erzeuger, Quick-Add-Konto auf zwei Wegen, Prüfvermerk und Rückfrage in vier fast gleichen Abläufen, `Loadable<'T>` statt acht Zählern, dazu drei Kleinigkeiten.
29. G4, Rückmeldung: Ein gescheiterter Prüfvermerk steht nach einem Wisch doppelt (die Farbe ist mit ledger-y73w7 richtig), dazu vier kleinere Punkte zu Fehlertexten und „Erneut versuchen“.
30. `QuestionCounts` nur vom Server nehmen, das Mitzählen im Client samt `questionRunning` und `recountAfterReread` entfällt (rund 60 Zeilen, geschätzt). Der Zähler zählte schon einmal doppelt.
31. `RunRefreshEntry`, `RunRereadQuestion` und `RunReviewRefresh` zu einem Weg zusammenlegen (rund 50 Zeilen, geschätzt, Risiko mittel).
32. Übertragsziele aus `model.Accounts` filtern, `getTransferTargets` und `TransferTargetView` streichen (rund 120 Zeilen, geschätzt). Die Ziele stünden dann nach Name, außer `getLedgerAccounts` liefert die heutige Reihenfolge.
33. Aufteilung mit Übertragszeile ändern und „Rückgängig“: BB legt die Gegenbuchung neu an, Frage und Prüfvermerk der alten fehlen, die Salden stimmen (`splitCounterpartEvents`). Beim ganzen Übertrag behebt es `ledger-w2gaw`.
34. `NotificationWorker` liest die offenen Fragen einmal je Takt. Hängt der Push-Dienst bei einem Gerät, kann das nächste eine eben erledigte Frage gemeldet bekommen. Vorbild für das Nachlesen ist `LossStillCurrent`.
35. Die Historie einer zurückgeholten Gegenbuchung sagt auch nach erneutem Setzen des Übertrags „die andere Seite des Übertrags ist wiederhergestellt“, obwohl der Übertrag neu gesetzt wurde (Verifier ledger-w2gaw).
36. „Rückgängig“ und „Erneut“ in der Zeile der letzten Aktion tun bei offener Eingabe nichts und sehen trotzdem frei aus (`reviewLastMessage`, Review ledger-qbt3r).
37. Kurz nach einem Deploy kann „Neue Version verfügbar.“ die Meldung „Seite nicht gewechselt“ ersetzen, „Ansehen“ ist dann weg (`applyPwaDecision`, Review ledger-qbt3r).
38. Lädt der Monat im Budget gerade zum ersten Mal, tut `QuietReloadRequested` nichts. Kommt in dem Moment die Antwort auf eine Änderung im Kassenbuch, bleibt der alte Betrag bis zum nächsten Lesen (Worker ledger-k479r).
39. „Fragen an dich“: Liegen „Rückgängig“, ein Tipp auf eine Nachricht und ein zweites „Erledigt“ alle vor der Antwort einer Abfrage, steht die erledigte Frage kurz wieder da. Das Neulesen der Karte überspringt sie (Verifier ledger-k479r).
40. „Jetzt durchgehen“ im Sheet „Abrufen“ verwirft eine offene Eingabe im Kassenbuch oder bei „Fragen an dich“ ohne Meldung. Nur auf der Seite Durchgehen hält sie (Review ledger-k479r). Anders als beim Tipp auf eine Nachricht wechselt hier der Nutzer selbst.
41. Scheitert das Nachladen der Übertragsziele nach „Neues Konto“, fehlt das neue Konto als Ziel bis zum Neuladen der App. Mit Punkt 32 fiele der Fall weg (Review ledger-k479r).
42. Scheitert ein Wisch und die Zeile bleibt stehen, wird die Seite in der Handy-Emulation breiter als 412 px (464 px), bis zum nächsten Neuzeichnen: `.tx-swipe-content` ragt heraus, `.tx-swipe-wrap` schneidet nicht ab. Am echten Gerät nicht geprüft (Worker ledger-y73w7).
43. Nach einem Abbruch bei Betrag, Übertrag oder Aufteilung starten Liste und Buchung gleichzeitig. Kommt die Buchung zuerst, lädt die Liste ein zweites Mal, bei geänderter Kategorie auch die Kategorien. Kein falscher Stand (Review ledger-y73w7). Ebenso nach dem zweiten Versuch einer Sammelaktion (Review ledger-v8ejy).
44. „Als ungeprüft markieren“ abgelehnt heißt rot „Prüfvermerk nicht gesetzt“, der Abbruch nennt die Richtung („aufgehoben“). Beim Wisch heißt dieselbe Ablehnung an der Zeile „Prüfvermerk nicht gesetzt“ und in der Leiste „Nicht geprüft“ (Review ledger-y73w7).
45. Am Depot steht über der Liste weiter der Filter „Ohne Kategorie“, obwohl dort keine Buchung eine Kategorie haben kann (Worker ledger-nhaa2).
46. `HistoryList` trennt jeden Text am Zeilenumbruch. Ein Memo von Bob kann einen enthalten (`/bot/` trimmt nur), dann steht „Memo geändert: …“ in zwei Blöcken. In den Memo-Sätzen von `Ledger/QueryHandlers.fs` Umbrüche durch Leerzeichen ersetzen (Review ledger-nhaa2).
47. Die Aufzählung `orderTests` (`LedgerBrokenCallClientTests.fs`) prüft Meldung und Hinweis an der Buchung mit ODER: Verschwindet nur einer zu früh, bleibt sie grün. Beide Orte getrennt gegen das Orakel prüfen (Review ledger-v8ejy).
48. „Diese Buchung steht schon im Kassenbuch“ kommt auch, wenn die Buchung unter dieser Id inzwischen gelöscht oder verworfen ist (`addLedgerBooking`): Abbruch, Buchung kam an, wird gelöscht, dasselbe offene Formular geht erneut hinaus. Bucht nichts doppelt, der Hinweis hilft auch dann. Eigener Satz bei gesetztem `Removal` (Review ledger-v8ejy).
49. Ist beim Eintreffen derselben Ablehnung kein Formular mehr offen (`model.Capture = None`), nennt die Meldung trotzdem „das Formular schließen und neu öffnen“. Dort nur den Titel zeigen (Review ledger-v8ejy).
50. „Regeln“ und zurück prüft der `[scroll]`-Test in `scripts/regeln-tab.test.mjs` nur bei 1440 px. Der Symbolknopf am Handy ruft `showRules` in einem eigenen Zweig auf, ein Verlust des Scrollstands dort fiele nicht auf. Denselben Test auch bei 412 px laufen lassen, rund 30 s mehr (Review ledger-s7chc).

## Fragen an Roman
- **Schreibweise eines Payees:** Aus „REWE“ lässt sich nicht „Rewe“ machen, die Auswahl schließt ohne Meldung. Früher ging das in YNAB. Stört es, wird es eine kleine Task.
- **Abgeglichene andere Seite eines alten Übertrags:** Löschen, Aufheben und Zielwechsel nehmen sie mit, obwohl BB sie an ihrem eigenen Konto sperrt. Bei einer Übertragszeile ändert auch das Bearbeiten der Aufteilung ihren Betrag oder ihr Konto (`planSplitCounterparts`). Nur Altbestand aus YNAB, „Rückgängig“ holt sie zurück. Sperren oder so lassen? Vorher in einer Sicherung zählen, ob es solche Paare gibt.
- **Alte Überträge ohne bekannte andere Seite** lassen sich nicht löschen oder ändern. In derselben Sicherung zählen, bei null Treffern streichen.
- **Alte YNAB-Rückschreib-Fehler** nur noch in der Historie zeigen (rund 300 Zeilen weniger, Nachtrag zu ADR 0119)?
- **Trefferzahl und Summe der Liste** immer vom Server (rund 100 Zeilen weniger, die Zahlen stimmen dann eine Antwort später)?
