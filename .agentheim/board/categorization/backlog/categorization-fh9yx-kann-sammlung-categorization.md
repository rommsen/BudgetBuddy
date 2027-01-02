---
id: categorization-fh9yx
title: "Kann-Sammlung categorization"
status: backlog
type: chore
context: categorization
created: 2027-01-02
completed:
depends_on: []
blocks: []
tags: [regeln, review]
related_adrs: []
related_research: []
prior_art: []
---

## Why
Sammelstelle für Befunde, die stimmen, aber die Schwelle der Backlog-Disziplin (CLAUDE.md) nicht erfüllen. Nichts davon wird automatisch gebaut.

## Kann
1. Liefert die Bank keinen Payee, prüft der Abruf einen leeren Payee, das Kassenbuch speichert „Unknown“. Regeln auf „Payee“ oder „Payee & Memo“ können im Formular dann anders urteilen als beim Abruf (categorization-sr0zs, Worker).
2. Ein Banktext ohne Zeilennummer, der mit „01“ vor einem Satzzeichen beginnt („01.12. Miete“), verliert die „01“. Bisher trägt jeder bekannte Text eine Nummer (categorization-sr0zs, Verifier).
3. `RulesEngine.samePattern` vergleicht auch Regex-Muster ohne Groß- und Kleinschreibung (so steht es in ADR 0128 Punkt 3). `\d` und `\D` gälten damit als gleiches Muster, und die Regel mit Betrag schlüge die andere ohne Rückfrage (categorization-a008q, Review).
4. Ohne Test: eine Antwort zum Vorrang gegen eine inzwischen gelöschte Regel entfällt (`precedencesOf`), eine fremde Währung passt auf keinen Regelbetrag (`amountMatches`), eine kaputte gespeicherte Regel hält das Speichern anderer nicht auf (`openCollisions`) (categorization-a008q, Review).
5. Die Trefferspalte zeigt Tag und Monat ohne Jahr (so in der Skizze). Sobald die Zählung älter als ein Jahr ist, wird das mehrdeutig (categorization-k57rh, Worker).
6. „Regel aktiv“ nimmt während des Speicherns keinen Tipp an, sieht aber nicht gesperrt aus: `Input.toggle` kennt keine Sperre (categorization-k57rh, Worker).
7. Ein Regel-Formular, das vor dem Ende des Ladens geöffnet wird, zeigt den alten Stand der Regel und überschreibt beim Speichern, was inzwischen jemand anders geändert hat (categorization-k57rh, Review, Bestand).
8. Wer während eines laufenden „Rückgängig“ die Seite verlässt und neu betritt, sieht den Vorrang der Regel erst nach dem nächsten Laden (categorization-k57rh, Review). Der Sonderfall `withPrecedenceOfRemoved` entfiele, wenn `getPrecedences` auch Zeilen gelöschter Regeln lieferte.
9. Passen drei Regeln, davon zwei mit gleichem Muster, eine mit und eine ohne Betrag, und Roman wählt die ohne Betrag, sagt die Karte „gewinnt ab jetzt gegen“ auch zur Regel mit Betrag. Die gewinnt in der Engine trotzdem (ADR 0128 Punkt 3), und die Frage kommt bei der nächsten Buchung wieder; weitere Karten derselben Schlange nennen die ohne Betrag dann „gewinnt zurzeit“. Zugeordnet wird nichts falsch. Der Client kann es nicht erkennen, `ConflictingRule` bräuchte ein Feld dafür (categorization-gkrpn, Verifier und Review).
10. Ist eine Regel zwischen Laden und Tipp gelöscht, nennt der Fehler ihre Id statt ihres Namens (`rulesErrorToString`) (categorization-gkrpn, Worker).
11. Kein Zustand im Layout-Sweep zeigt das Angebot im Detail („Auf 9,99 € ändern?“, „Regel für … anlegen?“); gemessen ist es einmal von Hand bei 320, 412 und 1440 px (categorization-gkrpn, Review).
