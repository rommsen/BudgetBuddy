---
id: ADR-0128
title: Zwei Regeln haben Vorrang als Paar, ein genauer Betrag ist Teil einer Regel, die Priorität entfällt
scope: categorization
status: accepted
date: 2027-01-02
supersedes: []
superseded_by: []
related_tasks: [categorization-a008q, categorization-k57rh, categorization-gkrpn, categorization-xy7vk]
related_adrs: [0021, 0082, 0083, 0093, 0094]
related_research: []
---
# ADR-0128: Vorrang je Paar und Betrag statt Priorität

Von Roman freigegeben am 2027-01-02, mit der Skizze `design/skizzen/categorization-k57rh/`.

## Context
Die Regeln tragen eine Priorität, die erste passende gewinnt. Bei rund 100 Regeln sagt die Reihenfolge nichts, echte Konflikte sind selten
(2026 wenige Paare). „Die speziellere Regel gewinnt“ taugt nicht: Ein Muster für den Zahlungsweg kann länger sein als das für den Händler
und wäre trotzdem falsch. Läuft vieles über denselben Händler (App-Store, Bezahldienst), trennt nur der Betrag.

## Decision
1. **Ergebnis der Engine:** kein Treffer, eine Regel oder ein Konflikt. Geprüft werden alle aktiven Regeln, die auf Muster und Betrag
   passen.
2. **Gewinner:** die Regel, die jede andere passende Regel mit anderer Kategorie schlägt. Gibt es keine, ist es ein Konflikt, auch bei einem
   Kreis aus drei Regeln. BB rät nicht, die Buchung kommt ohne Kategorie ins Kassenbuch.
3. **Wer schlägt wen:** Bei gleichem Muster (Art, Suchen in, Text ohne Groß- und Kleinschreibung) schlägt die Regel mit Betrag die ohne.
   Sonst gilt der gespeicherte Vorrang des Paars. Haben alle passenden Regeln dieselbe Kategorie, ist es kein Konflikt: Es gewinnt die mit
   Betrag, dann die ältere.
4. **Betrag:** optional, genau auf den Cent, verglichen ohne Vorzeichen.
5. **Vorrang ist Zustand** (ADR 0083), eine Zeile je Paar mit Gewinner und Verlierer, höchstens eine Richtung. Beim Löschen einer Regel bleiben
   ihre Zeilen stehen und gelten nicht, solange die Regel fehlt. „Rückgängig“ bringt die Regel mit derselben Id zurück, der Vorrang gilt wieder.
6. **Fragen beim Speichern:** Anlegen und Ändern lehnen ab, solange ein Konflikt ohne Antwort offen ist. Ein Konflikt ist ein Paar aktiver
   Regeln mit verschiedenen Kategorien, das keine der beiden Arten aus Punkt 3 entscheidet und auf mindestens eine gezählte Buchung im
   Kassenbuch gemeinsam passt. Die Antwort kommt mit dem nächsten Speichern mit.
7. **Umstieg:** Beim ersten Start schreibt BB für jedes Paar bestehender Regeln, das nach Punkt 6 kollidiert, den Vorrang nach der bisherigen
   Reihenfolge. Die Spalte `priority` bleibt in der Datenbank und wird nicht mehr gelesen.
8. **Der Konflikt einer Buchung wird nicht gespeichert.** Das Durchgehen rechnet ihn an Buchungen ohne Kategorie nach.
9. **Treffer** kommen aus den Ereignissen `EntryCategorizedByRule`, nichts wird extra gezählt.

## Consequences
- `reorderRules`, die Pfeile, `Priority` in `Rule` und `RuleChange` und `Position` in `RuleRestore` entfallen. ADR 0094 gilt sonst weiter.
- Die Frage beim Anlegen sieht nur Paare, die schon eine gemeinsame Buchung haben. Den Rest fängt das Durchgehen.
- Buchungen von vor `categorization-sr0zs` tragen Zeilennummern der Bank im Memo, ein Muster kann dort fehlen. Das kostet höchstens eine
  spätere Frage.
- Ein Rückweg auf den alten Stand bleibt möglich, `priority` ist noch da. Neue Regeln und Beträge kennt der alte Stand nicht.
