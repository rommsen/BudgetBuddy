---
id: ledger-xh9mz
title: "Rückfragen und Historie nach Romans Prüfung: ein Hauptknopf, Kasten beim Durchgehen, Kürzel nur mit Namen"
status: doing
type: feature
context: ledger
created: 2026-12-23
completed:
depends_on: []
blocks: []
tags: [frontend, multi-user, rueckfrage, historie, durchgehen]
related_adrs: [0121, 0122]
related_research: []
prior_art: [ledger-p2hd0, ledger-g6jy5]
---

## Why
Roman hat am 2026-12-23 die Prüfliste (Gruppe 84) beantwortet. Bei vier Fragen hat er sich für eine Änderung entschieden, alles andere passt.

## What
1. **Kürzel in der Historie (`w23-hndrc-kuerzel`, B):** Kassenbuch und Budget zeigen nur den Namen („LENA“), ohne „IN BB“. Heute setzt `src/Shared/Domain.fs:967` „<Name> in BB“ für beide. Die übrigen Kürzel (YNAB, REGEL, BOB) und Sätze wie „In BB als geprüft markiert“ bleiben. Ohne Namen bleibt das heutige Kürzel.
2. **„Geprüft“ als Rahmenknopf (`w23-p2hd0-zwei-knoepfe`, B):** Solange im Detail eine Frage an den Nutzer dieses Geräts offen ist, ist „Geprüft“ ein Rahmenknopf und „Erledigt“ der einzige gefüllte. Ohne offene Frage an ihn ist „Geprüft“ wieder gefüllt. Eine Frage an jemand anderen ändert nichts.
3. **„<Name> fragt dich“ beim Durchgehen (`w23-p2hd0-durchgehen`, B):** Statt der grauen Zeile (`ReviewCard.stateNote`, `Ledger/View.fs`, `review-question`) derselbe Kasten mit Flagge wie bei einer Frage an andere (`ReviewCard.note`, `review-question-note`). „Erledigt“ bleibt ein Link darin, „Passt, weiter“ der einzige Hauptknopf.
4. **„Fragen an dich“ mit offenen Details (`w23-g6jy5-details`, B):** Steht das Detail am PC neben der Karte, fehlt dort „Erledigt“; „<Name> fragt dich“ mit Zeitpunkt bleibt. „Geprüft“ ist Rahmenknopf nach Punkt 2. Am Handy verdeckt das Sheet die Karte, dort bleibt „Erledigt“.

## Acceptance criteria
- [ ] GIVEN eine Entscheidung von Lena THEN zeigen Kassenbuch- und Budget-Historie das Kürzel „Lena“ (Großbuchstaben per CSS wie heute), nirgends „Lena in BB“.
- [ ] GIVEN eine ungeprüfte Buchung mit offener Frage an mich THEN ist im Detail nur „Erledigt“ gefüllt; nach „Erledigt“ ist „Geprüft“ gefüllt, nach „Rückgängig“ wieder Rahmenknopf. GIVEN eine Frage an andere oder keine THEN ist „Geprüft“ gefüllt.
- [ ] „Geprüft“ behält als Rahmenknopf Verhalten, Tastenkürzel, Sperren und Größe.
- [ ] GIVEN eine Frage an mich beim normalen Durchgehen THEN steht sie im Kasten mit Flagge samt Link „Erledigt“; während des Speicherns ist der Link gesperrt wie heute.
- [ ] GIVEN „Fragen an dich“ am PC mit offenen Details THEN ist „Erledigt, weiter“ der einzige gefüllte Knopf und im Detail fehlt „Erledigt“. Am Handy steht „Erledigt“ im Detail-Sheet.
- [ ] Kein neuer DS-Baustein, wo ein vorhandener reicht. Styleguide (Seite und `standards/frontend/styleguide.md`) nachgezogen, dort steht heute „ROMAN IN BB“.
- [ ] `npm run skizze:vergleich -- ledger-p2hd0` und `-- ledger-g6jy5`: neue Unterschiede nur aus diesen vier Punkten, im Outcome genannt.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`.

## Notes
Die Skizzen von `ledger-p2hd0` und `ledger-g6jy5` bleiben als Beleg unverändert, Romans Antworten gelten vor ihnen. Eine neue Skizze braucht es nicht. Keine Änderung an Ereignissen, gespeicherten Daten oder Remoting-Feldern.
