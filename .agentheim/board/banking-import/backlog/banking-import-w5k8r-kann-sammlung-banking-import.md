---
id: banking-import-w5k8r
title: "Kann-Sammlung banking-import"
status: backlog
type: chore
context: banking-import
created: 2026-12-23
completed:
depends_on: []
blocks: []
tags: [review]
related_adrs: [0124]
related_research: []
prior_art: [banking-import-r9tfx]
---

## Why
Sammelstelle für Befunde, die stimmen, aber die Schwelle der Backlog-Disziplin (CLAUDE.md) nicht erfüllen. Nichts davon wird automatisch gebaut.

## Kann

1. Lässt sich das Ende eines Verlusts der Bankverbindung nicht speichern (`LossLog.Resolved` in `BankConnectionLoss.fs`), holt BB es nicht nach. Dann kommt nach 5 Minuten „Bankverbindung verloren“, obwohl die Verbindung steht oder Roman getrennt hat, oder der nächste echte Verlust bleibt ungemeldet. Bei bestehender Verbindung heilt das der nächste Refresh, nach „Bank trennen“ erst die nächste TAN. Unwahrscheinlich, weil kurz davor in dieselbe Datenbank geschrieben wurde (Review banking-import-r9tfx).
2. Karte „Nachrichten“ mit zwei offenen Tabs: Zeigt die Karte nur einen Schalter an, der andere wurde inzwischen in einem anderen Tab eingeschaltet, dann löscht Ausschalten das ganze Abo samt der anderen Nachricht. Die Karte zeigt danach richtig beide aus. Vorher beim Server zu lesen würde das Ausschalten ohne Serverantwort schwächen (`disableWith` in `PushDevice.fs`, Review banking-import-r9tfx).
3. FinTS-Sidecar, nur ING: Lehnt die Bank das Ende der Synchronisierung mit 9010 ab, bricht python-fints ab, und der Dienst antwortet mit einer leeren Kontenliste oder `depotFound` `false` statt mit einem Fehler. Nie beobachtet, bei Consors behoben (banking-import-x8aj9, Verifier).
4. FinTS-Sidecar, nur ING: Bricht die Verbindung erst beim Dialogende ab, gehen Kontenliste oder Bestand verloren und BB meldet ein Zeitlimit oder „nicht erreichbar“. Das kostet einen neuen Abruf. Bei Consors behoben, weil es dort eine TAN kosten kann (Review zu banking-import-x8aj9).
5. FinTS-Sidecar, Consors: Gelingt der Login, schickt die Bank aber keine Kontenliste (UPD), antwortet der Dienst mit null Konten statt mit einem Fehler. Nie beobachtet (Review zu banking-import-x8aj9).
6. Consors: Scheitert das Speichern von „TAN nötig“, fragt der nächste Lauf die Bank noch einmal. Ein Fehlversuch ist das nicht. Anders als bei der Sperre merkt sich BB den Zustand nicht im Speicher (banking-import-khyrs, Worker).
7. ING und Consors: Speichert Roman neue Zugangsdaten, während ein Aufruf mit den alten läuft, setzt dessen Ablehnung danach wieder die Sperre (banking-import-khyrs, Worker).
8. Consors: Eine neue Kennung lässt das gewählte Depot und die gespeicherte Depotliste stehen. „Mit TAN anmelden“ fragt dann das alte Depot unter dem neuen Zugang ab und verbraucht die TAN dafür. Abwählen und neu verbinden hilft (banking-import-khyrs, Verifier).
9. FinTS-Sidecar: Wartet ein Aufruf hinter einem hängenden Aufruf der anderen Bank, gibt BB nach 5 Minuten auf, die wartende Anfrage läuft im Dienst aber noch los. Tippt Roman inzwischen erneut, gehen zwei Logins raus. Abhilfe: Wartezeit an der Sperre in `app.py`, danach Fehler ohne Bankkontakt (Review zu banking-import-khyrs).
10. Erledigt mit banking-import-k8j3r (ING-Depotabruf ohne Dokument ist ein Fehler, 2027-01-01).
11. Karte ING: Die offene Kontenwahl und ein laufender Aufruf halten das automatische Neuladen nach einem Deploy nicht auf (`isInputActive`), bei Consors schon (banking-import-nqgt0, Worker).
12. ING und Consors: Ist die Sperre unlesbar gespeichert, nennt der Satz des Servers im Sheet „Abrufen“ „Code 9942“, die Karten nicht (banking-import-nqgt0, Worker).
13. Einstellungen: „Abbrechen“ in der Depotwahl von Consors schließt auch ein offenes Formular der Karte ING samt Eingabe, und umgekehrt (`CancelEditing` gilt für alle Karten, zwischen ING und Comdirect schon vorher so). Ebenso „Bearbeiten“ (`StartEditing`): Es schließt die offene Konten- oder Depotwahl der anderen Karte, zurück führt nur ein neuer Verbindungstest. Trifft nur zwei zugleich offene Karten (banking-import-nqgt0, Verifier).
14. Karte Consors: Speichert Roman bei „TAN nötig“ das Formular mit leeren Feldern, fehlt „✓ Zugangsdaten gespeichert“, weil die TAN-Ansicht die Zeile nicht zeigt (banking-import-nqgt0, Verifier).
15. Sheet „Abrufen“: Scheitert ein Konto der ING und liefert das andere nur Umsätze mit Datum in der Zukunft, steht unter „Nichts abgerufen“ oder „Keine Umsätze abgerufen“ der Satz „2 mit Datum in der Zukunft folgen beim nächsten Abruf.“. Mit „Nichts abgerufen“ schon vor Consors so (banking-import-nqgt0, Verifier).
16. Sheet „Abrufen“: Nach einem Lauf ohne Erfolg liest es die Sitzung über einen eigenen Weg (`FetchReadingBanks`, `runFailed`, `failureRead`). `recoverFrom` und `recover` können das mit einem dritten Grund auch, rund 25 Zeilen weniger. Verschiebt aber, wann die Seiten nachladen, und liest auch nach internen Fehlern (Review zu banking-import-nqgt0).
17. Karte ING: Kommt die Antwort auf „Verbindung testen“, während die Einstellungen laden, öffnet die Wahl ohne die gespeicherten Konten und Depots. „Konten speichern“ wählte sie dann ab. Bei Consors öffnet in dem Fall keine Wahl (Review zu banking-import-nqgt0).
18. Karte ING: Häkchen und Ziel eines Kontos bleiben bedienbar, solange „Konten speichern“ läuft, eine Änderung geht dann still verloren. Bei den Depots beider Karten behoben (Review zu banking-import-nqgt0).
19. Einstellungen: `RevealIngCard` und `RevealConsorsCard` können zugleich gesetzt sein, wenn ein Sprung nicht ausgeführt wurde. Dann rollen beide Karten. Ein Feld für beide genügte (Review zu banking-import-nqgt0).
20. Sheet „Abrufen“: Ohne gewähltes Konto oder Depot steht bei ING und Consors „übersprungen“ mit „nicht eingerichtet“, die Karte sagt dazu „Nichts gewählt“. Dasselbe Wort bräuchte einen neuen Fall neben `NotSetUp` und einen neuen gespeicherten Wert (Review zu banking-import-ckk0h).
21. Karte ING ohne Auswahl: Der Satz „… wählst du hier, welche Konten BB abruft.“ nennt nur Konten, wählbar sind auch Depots (Review zu banking-import-ckk0h).
22. `extractReference` nimmt das erste `Ref:` im Memo. Steht schon im Text der Bank eines, erkennt die Duplikatprüfung die Buchung nicht über die Reference, aber weiter über die `import_id` (categorization-sr0zs, Worker).
23. `ComdirectDecoderTests.fs`: Die Listen „Comdirect Decoder Tests“ und „Comdirect Transaction Field Validation“ prüfen nur selbst geschriebene Strings und rufen den Decoder nie auf. Löschen oder auf `transactionsDecoderWith` umstellen (Review zu categorization-sr0zs).
