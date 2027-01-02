---
id: categorization-gkrpn
title: "Durchgehen zeigt zwei passende Regeln zur Wahl und merkt den Vorrang; weicht nur der Betrag einer Regel ab, bietet BB an, ihn anzupassen"
status: done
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

## Outcome

Beide Blöcke stehen nach der Skizze auf der Karte im Durchgehen, der neue Preis auch im Detail des Kassenbuchs. Der Sweep-Lauf (`npm run test:sweeps`) steht noch aus, den macht der Conductor.

**Was wo liegt**
- `src/Client/Components/Ledger/EntryRules.fs` (neu, rein): Typen, Texte, Knöpfe der Frage, Gewinner zuerst, Betrag der Regel.
- `src/Client/Components/Ledger/State.fs`: Abläufe und die vier Aufrufe (`setRulePrecedenceCmd`, `undoRulePrecedenceCmd`, `setRuleAmountCmd`, `reviewQueueCmd`). Der Server kommt als Funktion hinein, Tests lassen die echten Cmds laufen.
- `Ledger/Types.fs`: `cardConflictFor` (wann die Karte fragt), `ruleOfferStays` (wann ein Angebot bleibt), `categoryBusy` (Sperre bis zum Ende des Vorrangs).
- Neue DS-Bausteine: `ReviewCard.conflict`, `ReviewCard.offerRow`, `Feedback.outcomeNote`, `Feedback.offerContent`, `Feedback.KeepFocus`, in Styleguide-Text und Route `/styleguide`. Der kleine Knopf in `Feedback.stateAct` ist am Handy jetzt auch 48 px breit („Erneut“ maß 46 px).

**Verlorene Antworten**
- BB liest vor dem Speichern, was zwischen den Regeln gilt (`getRulePrecedences`), und behält das über „Erneut“ hinweg. Die Antwort von `setRulePrecedence` allein reicht nicht: Kam der erste Versuch an und ging nur seine Antwort verloren, nennt der zweite schon dessen Wirkung als Stand davor. Lässt sich der Stand nicht lesen, speichert BB keinen Vorrang und sagt es rot.
- „Rückgängig“ nimmt erst den Vorrang, dann die Kategorie zurück. Scheitert es dazwischen, steht an der Buchung weiter die gewählte Kategorie.
- „Rückgängig“ führt immer zu „ohne Kategorie“. Was der Server als Kategorie davor meldet, kann von einem eigenen Versuch ohne Antwort stammen.
- Verlässt Roman die Seite nach der Kategorie, geht der Vorrang trotzdem hinaus.

**Skizze**
- `npm run skizze:vergleich -- categorization-k57rh` endet für alle neun Ansichten mit Exit 0.
- Die Zeile nach der Wahl nennt die Skizze `ReviewCard.stateNote`. Gebaut ist `Feedback.outcomeNote`, weil sie auch Fehler zeigt und vorgelesen wird. Der Aufbau folgt dem Markup der Skizze (Knopf im Textfluss).
- Im Bild `preis` steht über dem Angebot die heutige Bestätigung am Feld („Streaming · Rückgängig“). Die Skizze zeigt sie nicht, gestrichen ist sie nirgends.
- Bilder (erfundene Daten, nach der letzten Änderung), je bei 412 und 1440 px: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/gkrpn-<name>-<breite>.png` mit `konflikt`, `konflikt-gewaehlt`, `preis`, `preis-geaendert`, `preis-detail`, `preis-detail-geaendert`.

**Selbst entschieden**
- Nach der Wahl einer Regel fehlt „84,20 € verfügbar“: An der Stelle steht wie in der Skizze nur, wer gewinnt.
- „Vorgeschlagen“ bleibt unter der Frage stehen. Ein Vorschlag gilt wie das Feld nur für diese Buchung.
- Bei mehr als zwei Regeln heißt die Frage „… für diese 3.“, die Zeile „„A“ gewinnt ab jetzt gegen „B“ und „C“.“. Gemerkt wird der Vorrang gegen alle gezeigten, auch gegen eine mit derselben Kategorie (Wortlaut des Kriteriums).
- Steht der Gewinner schon fest und Roman tippt auf die andere Regel, dreht das den Vorrang um.
- Während eine Wahl läuft, sind „Passt, weiter“, „Später“ und die Knöpfe gesperrt, bis der Vorrang gespeichert ist. In der Zeile steht so lange „Vorrang wird gespeichert …“.
- Ändern sich Payee, Memo oder Betrag der Buchung, fragt die Karte nicht mehr: der Konflikt galt für den alten Stand.
- „Fragen an dich“ stellt die Konflikt-Frage nicht, zeigt aber das Preisangebot. Dort lässt sich dieselbe Kategorie wählen.
- „Ändern“ läuft: × ist gesperrt. Nach einem offenen Konflikt steht nur der Satz des Servers mit ×, ohne „Erneut“, ein zweiter Versuch gäbe dasselbe.
- „Rückgängig“ am Betrag zeigt das Angebot wieder (so in der Skizze).
- Taste Z nimmt nach „Ändern“ zuerst den Betrag der Regel zurück, nach einer Wahl die ganze Wahl.
- Scheitert eine Änderung, deren Karte schon weg ist, steht das in der Zeile unter „Passt, weiter“, im Kassenbuch als Toast, beide ohne „Erneut“.
- Fokus: Verschwindet ein Block, während die Tastatur darin steht, geht der Fokus ans Feld „Kategorie“, sonst hieße ein zweites Enter „Passt“. Nach einem Klick bleibt er wie überall auf der Seite, und Enter bestätigt. Geht die Karte weiter, bekommt die nächste keinen Fokus.

**Tests**
- Vor der Logik geschrieben, gegen leere Funktionen: 31 von 55 rot (`/Users/romansachse/src/BudgetBuddy/.worktrees/.results/categorization-gkrpn.red.log`). Die Texte und die Reihenfolge der Regeln in `EntryRules.fs` standen da schon, ihre Tests waren von Anfang an grün. Der Fokus-Test und der Rundlauf kamen nach dem Code.
- Neu: `src/Tests/LedgerRuleChoiceClientTests.fs` (27), 16 in `LedgerRuleOfferClientTests.fs`, ein `[fokus]`-Test in `scripts/durchgehen.test.mjs`. Eine Aufzählung geht jede Kombination aus Erfolg, Ablehnung und verlorener Antwort für beide Schritte und „Rückgängig“ durch, mit zweitem Tipp, neu ladender Schlange und verlassener Seite dazwischen.
- Zwei Tests haben neue Erwartungen, weil die Task das Verhalten ändert: BB fragt jetzt auch ohne Payee und auf der Karte nach dem Urteil, und ein abweichender Betrag bietet keine neue Regel mehr an.
- Gegenprobe mit 21 Mutanten, 20 sofort rot (darunter Gewinner und Verlierer vertauscht, Knopf wählt eine andere Regel, zweiter Versuch vergisst den Stand davor, laufende Wahl sperrt nicht, alter und neuer Betrag vertauscht, Fokus nicht weitergegeben). Einer überlebte: eine späte Antwort zum alten Betrag mit „neue Regel“. Der Test ist ergänzt und damit rot.
- `getRuleConflicts` geht im Rundlauf gegen den echten Server.
- Sweep: `durchgehen-karte` zeigt jetzt die Karte mit drei passenden Regeln und langen Namen und misst unterwegs Zeile, Fehler und Preisangebot; kein Zustand kam dazu. Einzeln grün: alle `durchgehen*`, die neuen Blöcke zusätzlich bei 320, 360, 768 und 1024 px, das Angebot im Detail bei 320, 412 und 1440 px.
- Gate: `VERIFY: PASS` (8450 .NET-Tests, 617 Node-Tests), Protokoll `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/categorization-gkrpn.verify.log`. Danach ist keine Datei geändert.

**READMEs**
- `categorization` im Block README_DELTA (gleich `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/categorization-gkrpn.delta-categorization.iter-1.json`).
- `ledger`: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/categorization-gkrpn.delta-ledger.iter-1.json`
- `design-system`: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/categorization-gkrpn.delta-design-system.iter-1.json`
- `npm run check:readme-delta -- --bc <bc> --delta <datei>` mit den beiden anderen als `--also` endet für alle drei mit Exit 0. Keine Handänderungen. „Ganz nachlesen“ in `ledger`: *WartendeVerwerfen* passt.

**Kann-Sammlung** (categorization)
- Ist eine Regel zwischen Laden und Tipp gelöscht, nennt der Fehler ihre Id statt ihres Namens (`rulesErrorToString`, wie auf der Seite „Regeln“).

**Nach dem Review (Conductor, b66df0f0)**
- Solange der Betrag der Regel läuft, nimmt weder Z noch „Rückgängig“ am Feld die Kategorie zurück. Vorher ging die Kategorie zurück, und die
  Regel galt still beim neuen Betrag.
- Hat sich die Buchung nach der Wahl geändert, fragt die Karte nach „Rückgängig“ nicht wieder. Z gilt nach „Lena fragen“ der nächsten Karte.
  „Erneut“ am Vorrang wartet auf einen laufenden Übertrag.
- Bei einem offenen Konflikt steht „Betrag nicht geändert.“ vor dem Satz des Servers, und der Fokus geht ans Feld „Kategorie“.
- Ein Betrag im Satz bricht nicht vor dem € um, zwischen den beiden „Rückgängig“ liegen 8 px.
- Was die Karte von den Regeln zeigt, entscheidet `cardRulesFor`. Gegenprobe mit neun Mutanten, alle rot.

**Nachtrag (Roman, 2027-01-02)**
- Gewinnt eine der gezeigten Regeln schon, steht an ihrem Knopf „gewinnt zurzeit“, damit ein Tipp auf die andere den Vorrang nicht aus
  Versehen umdreht. Die Skizze zeigt das nicht, sie kennt nur den Fall ohne Vorrang.
