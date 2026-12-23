---
id: ledger-xh9mz
title: "Rückfragen und Historie nach Romans Prüfung: ein Hauptknopf, Kasten beim Durchgehen, Kürzel nur mit Namen"
status: done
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

## Outcome

Die vier Punkte aus der Prüfliste sind umgesetzt.

**Was sich ändert**
1. Kürzel: `Shared.Domain.decidedInBbLabel` liefert nur den Namen, ohne Namen weiter „BB“. Das gilt für die Historien von Kassenbuch und Budget. Über dieselbe Funktion ändern sich auch die Zeile „Herkunft: Lena“ im Detail und die Kopfzeile der Karte beim Durchgehen („Heute · Girokonto · Lena“). Kriterium 1 verlangt „nirgends „Lena in BB““.
2. „Geprüft“ ist ein Rahmenknopf, solange eine Frage an den Nutzer des Geräts offen ist (`detailReviewButtonFor`). Text und Nachricht sind dieselben, Tasten und Sperre hängen nicht an der Füllung. Der Knopf hat ab `md` jetzt fest 40 px: mit Rand war er 42 px hoch, gefüllt 40 px. „Als ungeprüft markieren“ wird dadurch am PC 2 px niedriger.
3. Beim Durchgehen steht „<Name> fragt dich“ im Kasten mit Flagge, der Link „Erledigt“ dahinter, gesperrt während des Speicherns. Am Handy ist der Kasten 50 px hoch, der Link 48 px.
4. „Fragen an dich“ am PC mit offenen Details: „Erledigt“ fehlt im Detail (`detailResolveMsg`, `detailBesideQuestionCard`), „<Name> fragt dich“ mit Zeitpunkt bleibt. Am Handy steht „Erledigt“ im Sheet.

**Entscheidungen**
- Kein neues Aussehen im Design-System. `ReviewCard.questionNote` fasst den bisherigen Kasten (`note`, Flagge, Name) für beide Richtungen zusammen, der Link ist der Knopf aus `Feedback.stateNote`, herausgezogen als `Feedback.stateAct`. `Detail.question` bekommt „Erledigt“ als Option.
- Neben der Karte „Fragen an dich“ bleibt „Geprüft“ auch dann Rahmenknopf, wenn die Frage gerade erledigt ist (etwa während „Rückgängig“ läuft). Grund: Dort soll „Erledigt, weiter“ der einzige gefüllte Knopf sein.
- Beim normalen Durchgehen am PC mit offenen Details bleibt „Erledigt“ im Detail neben der Karte gefüllt. Die Task nennt dafür keine Änderung.

**Belege**
- Rot vor der Änderung: 7 Tests, alle wegen der erwarteten Werte (4 mit angepasstem Kürzel, 3 neue in `LedgerQuestionClientTests` und `LedgerQuestionWalkTests`).
- Gate: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-xh9mz.gate.log`, `VERIFY: PASS (dotnet 7219 grün, node 558 grün, dotnet build, npm run build, guard:classes, guard:tokens grün)`. Danach keine Datei im Worktree geändert.
- `npm run skizze:vergleich -- ledger-p2hd0` und `-- ledger-g6jy5`: Exit 0, keine Unterschiede. Die geänderten Stellen liegen außerhalb der verglichenen Kennungen und Zustände, der Vergleich belegt die vier Punkte also nicht. Das tun Tests und Bilder.
- Der Kasten mit Link ist nur per Bild und Zustand geprüft, für die Sperre des Links gibt es keinen eigenen Test (gleicher Knopf wie zuvor).
- Sweeps nicht gelaufen (nach dem Review-Lauf fällig, sichtbare UI-Änderung). Der Zustand `durchgehen-karte` trägt jetzt zusätzlich eine Frage an mich, kein neuer Zustand. Einzeln bei beiden Breiten gelaufen: ohne Befund.
- Bilder vorher und nachher, 412 und 1440 px, erfundene Daten: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-xh9mz-shots/`.

**READMEs**
- Weitere Deltas, beide Exit 0: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-xh9mz.delta-budgeting.iter-1.json`, `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-xh9mz.delta-design-system.iter-1.json`. Infrastructure nennt weder Kürzel noch Knöpfe.
- Das ledger-Delta braucht `--hand` mit dem Paar unten, geprüft mit Exit 0. `ledger-fkbqw` ändert vermutlich denselben Eintrag „Rückfrage“ (Satz zu ntfy).
- Ganz nachlesen (ledger): EntryQuestionAsked, `EntryDetailsChangeObservedInYnab`, `EntryFlagChangedInBb`, `ValuationRecorded`: alle „passt“, sie nennen weder Kürzel noch Knöpfe.

**Handänderungen ledger-README**
- ALT: Anzeigename „<Name> in BB“ mit dem heutigen Namen des Nutzers (`ReadModel.userNameOf`, infrastructure-hndrc), für `QuickAdd` Romans Name.
  NEU: Anzeigename ist der heutige Name des Nutzers (`ReadModel.userNameOf`, infrastructure-hndrc, ledger-xh9mz), für `QuickAdd` Romans Name.
- ALT: (Actor `UserInBb`, Herkunft "Roman in BB")
  NEU: (Actor `UserInBb`, Herkunft: der Name des Nutzers, ledger-xh9mz)
