---
id: categorization-gkrpn
title: "Durchgehen zeigt zwei passende Regeln zur Wahl und merkt den Vorrang; weicht nur der Betrag einer Regel ab, bietet BB an, ihn anzupassen"
status: backlog
type: feature
context: categorization
created: 2027-01-02
completed:
depends_on: [design-system-001, categorization-a008q, categorization-k57rh]
blocks: []
tags: [frontend, regeln, durchgehen]
related_adrs: [0087, 0098, 0128]
related_research: []
prior_art: [categorization-enp54]
---

## Why
Ein Konflikt fällt oft erst bei einer neuen Buchung auf, und ein Abo wird teurer. Beides merkt Roman beim Durchgehen (ADR 0128).

## What
Zwei neue Blöcke auf der Karte im Durchgehen, der zweite auch im Detail des Kassenbuchs. Der Server dafür ist `categorization-a008q`.

## Skizze
`design/skizzen/categorization-k57rh/`, Ansichten `durchgehen-konflikt` und `durchgehen-preis`, freigegeben von Roman am 2027-01-02.

## Acceptance criteria
Konflikt
- [ ] GIVEN eine Buchung ohne Kategorie, auf die Regeln mit verschiedenen Kategorien ohne Vorrang passen THEN steht im Feld Kategorie „Zwei Regeln
      passen“ in Gelb (bei mehr „<n> Regeln passen“), darunter je Regel ein Knopf mit Kategorie und Name, und „Erst Kategorie wählen“ ist gesperrt.
- [ ] WHEN eine Regel getippt wird THEN trägt die Buchung deren Kategorie, und BB merkt den Vorrang gegen die anderen gezeigten. Die Zeile nennt
      Gewinner und Verlierer mit „Rückgängig“.
- [ ] „Rückgängig“ nimmt die Kategorie zurück und stellt den Vorrang von davor wieder her, die Frage steht wieder da.
- [ ] Kategorie gesetzt, Vorrang nicht gespeichert: Die Kategorie bleibt, die Zeile sagt es mit Grund und „Erneut“. Kategorie gescheitert: kein
      Vorrang wird gespeichert, Meldung wie heute.
- [ ] Wählt Roman die Kategorie über das Feld, gilt das nur für diese Buchung, kein Vorrang.
- [ ] Warten in der Schlange weitere Buchungen ohne Kategorie mit demselben Paar, steht die Wahl auch dort, der Gewinner zuerst. Ein Tipp setzt
      die Kategorie. BB ordnet sie nicht von selbst zu.
- [ ] Die Konflikte laden mit der Schlange, die Karte springt nicht. Scheitert nur dieses Lesen, steht die Karte wie heute ohne Kategorie.

Neuer Preis
- [ ] GIVEN Roman wählt eine Kategorie, und genau eine Regel passt auf Muster und Kategorie, aber nicht auf den Betrag THEN steht „„Videoabo“ gilt nur
      bei 8,99 €. Auf 9,99 € ändern?“ mit „Ändern“ und ×.
- [ ] „Ändern“ ändert nur den Betrag der Regel, danach „„Videoabo“ gilt jetzt bei 9,99 €.“ mit „Rückgängig“. Ein Fehler steht an derselben Stelle.
- [ ] × blendet das Angebot aus. Es geht auch, wenn die Kategorie sich wieder ändert oder die Karte wechselt.
- [ ] Im Detail des Kassenbuchs steht dasselbe Angebot an der Stelle von „Regel für … anlegen?“ (`Detail.offerRow`), nie beide zugleich.
- [ ] GIVEN das Angebot „Auf 9,99 € ändern?“ steht offen WHEN sich der Betrag der Buchung ändert THEN verschwindet es, und eine späte Antwort zum
      alten Betrag zählt nicht (Review von categorization-a008q: `RuleOffer` bindet heute nur an Buchung, Kategorie und Payee).
- [ ] Das Preisangebot kommt auch, wenn die Buchung keinen Payee hat und die Regel auf das Memo passt. Das Angebot für eine neue Regel
      verlangt weiter einen Payee.
- [ ] GIVEN der neue Betrag stößt auf einen offenen Konflikt (`PrecedenceUndecided`) WHEN „Ändern“ oder „Rückgängig“ getippt wird THEN steht der
      Satz des Servers an derselben Stelle, der Betrag bleibt, wie er war, und BB entscheidet keinen Vorrang von selbst.
- [ ] Intakt: Gibt keine Regel die Kategorie und weicht kein Betrag ab, bleibt das Angebot „Regel für … anlegen?“ wie heute.

Rahmen
- [ ] `npm run skizze:vergleich -- categorization-k57rh` endet für alle neun Ansichten mit Exit 0, Abweichungen nur die genannten.
- [ ] Ein bestehender Zustand des Durchgehens im Layout-Sweep zeigt den Konflikt, kein zusätzlicher Zustand. `npm run test:sweeps` ist grün.
- [ ] READMEs von `categorization` und `ledger` nachgezogen, `./verify.sh` zeigt `VERIFY: PASS`.

## Notes
- Erst die Kategorie setzen, dann den Vorrang: Scheitert der zweite Schritt, ist die Entscheidung über Geld trotzdem da.
- Die gewählte Kategorie ist Romans Entscheidung und kein Treffer der Regel (`EntryRecategorized`).
- Aus dem Review von categorization-k57rh: `ruleOfferCheckFor` und `ruleOfferStays` verlangen heute `detailShows`. Auf der Karte ist das nur mit
  offenen „Details“ wahr, sie fragt sonst gar nicht. `RuleOfferChecked` wirft die Daten von `AdjustAmount` noch weg, `RuleOffer` braucht
  dafür einen eigenen Fall mit Regel, altem und neuem Betrag.
- `getRuleConflicts` stellt den Gewinner nach vorn. Die Antwort von `setRulePrecedence` ist das `Previous` für `undoRulePrecedence`.
- Nach „Ändern“ und nach einer Wahl ist der Stand der Seite „Regeln“ alt, bis sie neu lädt. Sie lädt bei jedem Betreten.
- `Form.conflictQuestion` passt hier nicht: Die Skizze zeigt Knöpfe ohne Kreis, die sofort wirken (`ReviewCard.conflict`).
- Außerhalb dieser Task: nach einer Korrektur die Regel nennen und ihre Änderung anbieten (Vision, „Dazu an der Buchung“).
