# Protocol

Chronological log of everything that happens in this project.
Newest entries on top.

---

## 2027-01-02 17:12 -- Work session ended

**Type:** Work / Session end
**Duration:** 5h24m
**Completed:** 3 (first-try PASS: 1, nach Nachbesserung durch den Conductor: 2, skipped: 0)
**Bounced:** 0
**Failed:** 0
**Escalated after verification:** 0
**Lost-result re-dispatches:** 0
**Lost-result escalations:** 0
**Dispatches:** a008q: 1, k57rh: 1, gkrpn: 1
**Commits:** 20
**Reviews:** je Task ein Lauf. a008q und k57rh mit fünf Agents, gkrpn mit vier (ohne Backend). Ergebnisse in den drei Einträgen „Review-Lauf“, alle Funde behoben, begründet verworfen oder in der Kann-Sammlung categorization-fh9yx
**Vision-conformance:** none — batch aligns with vision
**Batch mix:** 100% product-facing (3 tasks)
**Carry-over:** none — working tree clean

---

## 2027-01-02 17:12 -- Review-Lauf: categorization-gkrpn

**Type:** Review / Review-Lauf
**Bereich:** 14c157fb..f33b8042 (categorization-gkrpn)
**Agents:** review-frontend, review-design, review-tests, review-complexity (kein Backend: weder src/Server noch src/Shared geändert)
**Funde:** behoben 25, verworfen 6, Rückfrage 0, Ticket 0, Kann-Sammlung 2, Prüfliste 2
**Commits:** b66df0f0
**Verworfen:** eigener Fehlerweg ohne „Erneut“ (ändert sichtbares Verhalten, das Kriterium will den Satz des Servers), zweizeilige Regelnamen (weicht von der Skizze ab), umbrechendes Angebot bei 320 px (nichts abgeschnitten), mehr Beispiele auf /styleguide (kein Fehler), Auswahl am Feld beim Speichern sperren (Muster gab es schon), zwei weitere Invarianten in den Zwischenständen des Sweeps (der Zustand selbst misst sie)
**Verifikation:** VERIFY: PASS (dotnet 8461 grün, node 617 grün), Sweeps 64/64 grün, Skizzenvergleich ohne Unterschiede in neun Ansichten

---

## 2027-01-02 16:30 -- Task verified and completed: categorization-gkrpn - "Durchgehen zeigt zwei passende Regeln zur Wahl und merkt den Vorrang; weicht nur der Betrag einer Regel ab, bietet BB an, ihn anzupassen"

**Type:** Work / Task completion
**Task:** categorization-gkrpn - "Durchgehen zeigt zwei passende Regeln zur Wahl und merkt den Vorrang; weicht nur der Betrag einer Regel ab, bietet BB an, ihn anzupassen"
**Summary:** Passen im Durchgehen mehrere Regeln, wählt Roman auf der Karte, welche gewinnt, und BB merkt den Vorrang; weicht nur der Betrag einer Regel ab, bietet BB an, ihn zu ändern
**Duration:** 1h10m
**Verification:** PASS (iteration 1)
**Result source:** sidecar · layout both+sentinel · sidecar present
**Files changed:** 31
**Tests added:** 44
**ADRs written:** none

---

## 2027-01-02 16:02 -- Brainstorm: Sparrate

**Type:** Brainstorm
**Outcome:** vision extended
**BCs identified:** none (gehört zu budgeting)
**Summary:** BB soll zeigen, wie viel die Familie spart. Jede Kategorie bekommt eine Verwendung (Vermögensaufbau, gebunden, frei), unabhängig von ihrer Gruppe, dazu „davon Vermögen“ für die Kreditrate und ein Monatsbetrag für das, was außerhalb von BB läuft. Gezeigt wird es in einem vierten Tab unter „Reports“, letzte zwölf Monate neben dem Jahr davor, vorerst ohne Ziel und ohne Kachel auf der Übersicht. Drei offene Fragen stehen in der Vision.
**ADRs written:** none
**Foundation tasks emitted:** skipped, das Projekt hat seine Grundlagen

---

## 2027-01-02 15:20 -- Batch started: [categorization-gkrpn]

**Type:** Work / Batch start
**Tasks:** categorization-gkrpn - "Durchgehen zeigt zwei passende Regeln zur Wahl und merkt den Vorrang; weicht nur der Betrag einer Regel ab, bietet BB an, ihn anzupassen"
**Parallel:** scoped — builder named a008q, k57rh, gkrpn; die ersten beiden sind fertig

---

## 2027-01-02 15:20 -- Modeling / Promoted: categorization-gkrpn - "Durchgehen zeigt zwei passende Regeln zur Wahl und merkt den Vorrang; weicht nur der Betrag einer Regel ab, bietet BB an, ihn anzupassen"

**Type:** Modeling / Promote
**BC:** categorization
**From → To:** backlog → todo

---

## 2027-01-02 15:20 -- Review-Lauf: categorization-k57rh

**Type:** Review / Review-Lauf
**Bereich:** aeddbb6f..82616f5d (categorization-k57rh)
**Agents:** review-frontend, review-design, review-backend, review-tests, review-complexity
**Funde:** behoben 41, verworfen 4, Rückfrage 0, Ticket 0, Kann-Sammlung 2, Hinweise in categorization-gkrpn 7
**Commits:** 04222091, 88332fab, 66b56757, c5697074
**Verworfen:** Hover für „Umkehren“ und „Alle in …“ (Skizze freigegeben), Kontrast der Antwortränder auf Gelb (Skizze freigegeben), weniger Rechnen je Tastendruck (nicht spürbar, nicht gemessen), Kennungen der DS-Bausteine als Parameter (ein Aufrufer)
**Verifikation:** VERIFY: PASS (dotnet 8398 grün, node 616 grün), Sweeps 64/64 grün

---

## 2027-01-02 14:25 -- Task verified and completed: categorization-k57rh - "Regeln nach Kategorie: eine Zeile je Kategorie mit Mustern, letztem Treffer und Anzahl, Suche nach Händler, Vorrang für ein Paar statt der Prioritätenliste mit Pfeilen, genauer Betrag als Zusatzbedingung"

**Type:** Work / Task completion
**Task:** categorization-k57rh - "Regeln nach Kategorie: eine Zeile je Kategorie mit Mustern, letztem Treffer und Anzahl, Suche nach Händler, Vorrang für ein Paar statt der Prioritätenliste mit Pfeilen, genauer Betrag als Zusatzbedingung"
**Summary:** Die Seite „Regeln“ zeigt je Kategorie eine aufklappbare Zeile mit Mustern, letztem Treffer und Anzahl, dazu Suche, Betrag, Vorrang und die Frage beim Speichern
**Duration:** 1h13m
**Verification:** PASS (iteration 2)
**Result source:** sidecar · layout both+sentinel · sidecar present
**Files changed:** 38
**Tests added:** 64
**ADRs written:** none

---

## 2027-01-02 14:24 -- Verification failed: categorization-k57rh - Regeln nach Kategorie

**Type:** Work / Verification failure
**Task:** categorization-k57rh - Regeln nach Kategorie
**Iteration:** 1 of 3
**Reasons:** „Rückgängig“ fehlte, wenn die Suche die gelöschte Regel nicht zeigt, gescheitertes Wiederherstellen in zugeklappter Kategorie nicht zu sehen, Styleguide-Eintrag an falscher Stelle
**Iteration hint:** likely-fixable
**Next:** vom Conductor im Worktree behoben (CLAUDE.md, kleine Funde), Verifier prüft die geänderten Stellen

---

## 2027-01-02 13:14 -- Batch started: [categorization-k57rh]

**Type:** Work / Batch start
**Tasks:** categorization-k57rh - "Regeln nach Kategorie: eine Zeile je Kategorie mit Mustern, letztem Treffer und Anzahl, Suche nach Händler, Vorrang für ein Paar statt der Prioritätenliste mit Pfeilen, genauer Betrag als Zusatzbedingung"
**Parallel:** scoped — builder named a008q, k57rh, gkrpn; a008q fertig, gkrpn wartet auf k57rh

---

## 2027-01-02 13:14 -- Modeling / Promoted: categorization-k57rh - "Regeln nach Kategorie: eine Zeile je Kategorie mit Mustern, letztem Treffer und Anzahl, Suche nach Händler, Vorrang für ein Paar statt der Prioritätenliste mit Pfeilen, genauer Betrag als Zusatzbedingung"

**Type:** Modeling / Promote
**BC:** categorization
**From → To:** backlog → todo

---

## 2027-01-02 13:14 -- Review-Lauf: categorization-a008q

**Type:** Review / Review-Lauf
**Bereich:** bc27663b..da830c7b (categorization-a008q)
**Agents:** review-backend, review-frontend, review-design, review-tests, review-complexity
**Funde:** behoben 33, verworfen 2, Rückfrage 0, Ticket 0, Kann-Sammlung 2, in Folge-Tasks 3
**Commits:** 28653a46, aaee04d2, 2282b54b, 97756683
**Verworfen:** Meldung außerhalb des Bilds (Bestand, categorization-k57rh verlangt sie im Bild), Vorrang gegen gelöschte Regel stillschweigend annehmen (meldete Erfolg für nichts)
**Verifikation:** VERIFY: PASS (dotnet 8332 grün, node 610 grün), Sweeps 64/64 grün

---

## 2027-01-02 12:44 -- Task verified and completed: categorization-a008q - "Regeln auf dem Server: Vorrang je Paar statt Priorität, genauer Betrag als Bedingung, Treffer aus den Ereignissen, Umstieg der bestehenden Regeln; die Pfeile entfallen"

**Type:** Work / Task completion
**Task:** categorization-a008q - "Regeln auf dem Server: Vorrang je Paar statt Priorität, genauer Betrag als Bedingung, Treffer aus den Ereignissen, Umstieg der bestehenden Regeln; die Pfeile entfallen"
**Summary:** Regeln haben auf dem Server einen Vorrang je Paar statt einer Priorität und optional einen genauen Betrag; bei offenem Konflikt rät BB nicht
**Duration:** 56m
**Verification:** PASS (iteration 2)
**Result source:** sidecar · layout both+sentinel · sidecar present
**Files changed:** 51
**Tests added:** 69
**ADRs written:** none

---

## 2027-01-02 12:41 -- Verification failed: categorization-a008q - Regeln auf dem Server: Vorrang je Paar und genauer Betrag

**Type:** Work / Verification failure
**Task:** categorization-a008q - Regeln auf dem Server: Vorrang je Paar und genauer Betrag
**Iteration:** 1 of 3
**Reasons:** README-Satz über das Setzen des Vorrangs ohne Aufrufer in der Produktion, Datenbankfehler in setPrecedence und undoPrecedence ohne Test
**Iteration hint:** likely-fixable
**Next:** vom Conductor im Worktree behoben (CLAUDE.md, kleine Funde), Verifier prüft die geänderten Stellen

---

## 2027-01-02 11:49 -- Batch started: [categorization-a008q]

**Type:** Work / Batch start
**Tasks:** categorization-a008q - "Regeln auf dem Server: Vorrang je Paar statt Priorität, genauer Betrag als Bedingung, Treffer aus den Ereignissen, Umstieg der bestehenden Regeln; die Pfeile entfallen"
**Parallel:** scoped — builder named a008q, k57rh, gkrpn; die anderen beiden warten auf ihren Vorgänger

---

## 2027-01-02 11:44 -- Modeling / Promoted: categorization-a008q - "Regeln auf dem Server: Vorrang je Paar statt Priorität, genauer Betrag als Bedingung, Treffer aus den Ereignissen, Umstieg der bestehenden Regeln; die Pfeile entfallen"

**Type:** Modeling / Promote
**BC:** categorization
**From → To:** backlog → todo

---

## 2027-01-02 11:43 -- Modeling / Refined: categorization-k57rh - Regeln nach Kategorie mit Vorrang und Betrag

**Type:** Modeling / Refine
**BC:** categorization
**Status after:** backlog (wartet auf categorization-a008q)
**Summary:** Skizze samt Betrag von Roman freigegeben. Kriterien je Ansicht geschrieben, Server und Durchgehen als eigene Tasks abgetrennt.
**Split into:** categorization-a008q, categorization-gkrpn
**ADRs written:** 0128

---

## 2027-01-02 11:43 -- Modeling / Captured: categorization-gkrpn - "Durchgehen zeigt zwei passende Regeln zur Wahl und merkt den Vorrang; weicht nur der Betrag einer Regel ab, bietet BB an, ihn anzupassen"

**Type:** Modeling / Capture
**BC:** categorization
**Filed to:** backlog
**Summary:** Konflikt zweier Regeln und neuer Preis auf der Karte im Durchgehen, nach der freigegebenen Skizze.

---

## 2027-01-02 11:43 -- Modeling / Captured: categorization-a008q - "Regeln auf dem Server: Vorrang je Paar statt Priorität, genauer Betrag als Bedingung, Treffer aus den Ereignissen, Umstieg der bestehenden Regeln; die Pfeile entfallen"

**Type:** Modeling / Capture
**BC:** categorization
**Filed to:** backlog
**Summary:** Server-Teil nach ADR 0128: Engine mit drei Ausgängen, Vorrang je Paar, Betrag, Treffer, Umstieg.

---

## 2027-01-02 11:34 -- Modeling / Refined: categorization-k57rh - Regeln nach Kategorie mit Vorrang und Betrag

**Type:** Modeling / Refine
**BC:** categorization
**Status after:** backlog
**Summary:** Skizze zweite Fassung: der Betrag gehört jetzt in diese Task (Liste, Formular, aus einer Buchung, neuer Preis). Roman hat Übersicht und Vorrang freigegeben und die offenen Fragen zu „Regeln prüfen“ entschieden, die Ansichten dazu liegen in einer eigenen Task.
**Split into:** categorization-xy7vk

---

## 2027-01-02 11:34 -- Modeling / Captured: categorization-xy7vk - "Regeln prüfen: eigene Seite mit gerechneten Vorschlägen „Neue Regel?“, „Anpassen?“ und „Löschen?“, erreichbar über eine Zeile auf der Seite „Regeln“"

**Type:** Modeling / Capture
**BC:** categorization
**Filed to:** backlog
**Summary:** Eigene Seite mit gerechneten Vorschlägen, aus der Skizze zu categorization-k57rh herausgelöst. Ort und Gedächtnis hat Roman entschieden.

---

## 2027-01-02 11:24 -- Modeling / Captured: categorization-k57rh - "Regeln nach Kategorie: eine Zeile je Kategorie mit Mustern, letztem Treffer und Anzahl, Suche nach Händler, Vorrang für ein Paar statt der Prioritätenliste mit Pfeilen"

**Type:** Modeling / Capture
**BC:** categorization
**Filed to:** backlog
**Summary:** Regeln nach Kategorie mit Vorrang für ein Paar statt der Prioritätenliste. Skizze in neun Ansichten, Freigabe offen, dazu zwei Varianten für den Ort von „Regeln prüfen“.

---

## 2027-01-02 10:48 -- Work session ended

**Type:** Work / Session end
**Duration:** 41m
**Completed:** 1 (first-try PASS: 1, re-dispatched: 0, skipped: 0)
**Bounced:** 0
**Failed:** 0
**Escalated after verification:** 0
**Lost-result re-dispatches:** 0
**Lost-result escalations:** 0
**Dispatches:** categorization-sr0zs: 1
**Commits:** 7
**Review:** review-backend und review-tests, 17 Funde behoben, 0 verworfen, 1 in der Kann-Sammlung. Endstand: VERIFY: PASS (dotnet 8297, node 611), keine sichtbare UI-Änderung, daher keine Sweeps
**Vision-conformance:** none — batch aligns with vision
**Batch mix:** 100% product-facing / 0% harness / 0% bookkeeping (1 task)
**Carry-over:** none — working tree clean

---

## 2027-01-02 10:48 -- Review-Lauf: categorization-sr0zs

**Type:** Review / Review-Lauf
**Bereich:** 9293bc19 (categorization-sr0zs)
**Agents:** review-backend, review-tests
**Funde:** behoben 17, verworfen 0, Rückfrage 0, Ticket 0, Kann-Sammlung 1
**Commits:** 9293bc19 61dd209f 9f56ffb2
**Verworfen:** keine
**Verifikation:** VERIFY: PASS (dotnet 8297 grün, node 611 grün, dotnet build, npm run build, guard:classes, guard:tokens grün)

---

## 2027-01-02 10:21 -- Task verified and completed: categorization-sr0zs - "Regeln prüfen beim Abruf einen anderen Text, als BB anzeigt: aus dem Memo kopierte Muster greifen nie, das Formular sagt trotzdem „Greift auf diese Buchung“"

**Type:** Work / Task completion
**Task:** categorization-sr0zs - "Regeln prüfen beim Abruf einen anderen Text, als BB anzeigt: aus dem Memo kopierte Muster greifen nie, das Formular sagt trotzdem „Greift auf diese Buchung“"
**Summary:** Regeln prüfen beim Abruf denselben Text, den BB anzeigt
**Duration:** 11m33s
**Verification:** PASS (iteration 1)
**Result source:** sidecar · layout both+sentinel · sidecar present
**Files changed:** 10
**Tests added:** 18
**ADRs written:** none

---

## 2027-01-02 10:07 -- Batch started: [categorization-sr0zs]

**Type:** Work / Batch start
**Tasks:** categorization-sr0zs - "Regeln prüfen beim Abruf einen anderen Text, als BB anzeigt: aus dem Memo kopierte Muster greifen nie, das Formular sagt trotzdem „Greift auf diese Buchung“"
**Parallel:** scoped — builder named categorization-sr0zs; no other ready tasks

---

## 2027-01-01 22:52 -- Modeling / Promoted: categorization-sr0zs - "Regeln prüfen beim Abruf einen anderen Text, als BB anzeigt: aus dem Memo kopierte Muster greifen nie, das Formular sagt trotzdem „Greift auf diese Buchung“"

**Type:** Modeling / Promote
**BC:** categorization
**From → To:** backlog → todo

---

## 2027-01-01 22:52 -- Modeling / Refined: categorization-sr0zs - Regeln prüfen beim Abruf einen anderen Text, als BB anzeigt

**Type:** Modeling / Refine
**BC:** categorization
**Status after:** todo
**Summary:** Zeilennummern der Comdirect werden an ihrer festen Position erkannt (37 Zeichen je Zeile, an 324 Memos belegt), Leerraum wird vor der Regelprüfung zusammengezogen, das Formular prüft ohne den Zusatz Ref. Muster mit Komma bleiben außerhalb der Task und werden von Hand bereinigt.

---

## 2027-01-01 22:48 -- Brainstorm: Regeln sichtbar machen

**Type:** Brainstorm
**Outcome:** vision extended
**BCs identified:** none (categorization besteht)
**Summary:** Die Regeln bekommen einen eigenen Abschnitt in der Vision: Übersicht nach Kategorie, Vorrang je Paar statt Prioritätenliste, Betrag als Zusatzbedingung, „Regeln prüfen“ mit gerechneten Vorschlägen ohne LLM. Eine Auswertung der Sicherung vom selben Tag zeigte, dass ein Teil der Regeln nie greift, weil BB beim Abruf einen anderen Text prüft, als es anzeigt; das ist als Bug erfasst.
**ADRs written:** none
**Foundation tasks emitted:** skipped, Grundlagen bestehen; erfasst: categorization-sr0zs (Regeln prüfen beim Abruf einen anderen Text, als BB anzeigt), Backlog

---

## 2027-01-01 19:18 -- Work session ended

**Type:** Work / Session end
**Duration:** 3h 40m
**Completed:** 2 (first-try PASS: 1, re-dispatched: 0, skipped: 0), budgeting-wht0m PASS in Iteration 2, die zwei kleinen Funde hat der Conductor selbst behoben
**Bounced:** 0
**Failed:** 0
**Escalated after verification:** 0
**Lost-result re-dispatches:** 0
**Lost-result escalations:** 0
**Dispatches:** budgeting-sctz7: 1, budgeting-wht0m: 1
**Commits:** 14
**Review:** nach jeder Task review-backend, review-frontend, review-design, review-tests und review-complexity. budgeting-sctz7: 19 behoben, 3 verworfen. budgeting-wht0m: 17 behoben, 0 verworfen, 1 Rückfrage in der Prüfliste. Nichts Kritisches. Endstand 27b676cb: VERIFY: PASS (dotnet 8277, node 611), Sweeps 64/64
**Bestandsreview:** seit Bestandsreview: budgeting (2026-12-22) zwölf erledigte Tasks des BC, /architecture-review budgeting vorgeschlagen
**Vision-conformance:** none — batch aligns with vision
**Batch mix:** 100% product-facing / 0% harness / 0% bookkeeping (2 tasks)
**Carry-over:** none — working tree clean

---

## 2027-01-01 19:15 -- Review-Lauf: budgeting-wht0m

**Type:** Review / Review-Lauf
**Bereich:** f10ba577 (70 Dateien, 510 neue Zeilen Produktivcode)
**Agents:** review-backend, review-frontend, review-design, review-tests, review-complexity
**Funde:** behoben 17, verworfen 0, Rückfrage 1 (Prüfliste), Ticket 0, Kann-Sammlung 4
**Commits:** 88c1bd10 cdc61085 27b676cb
**Verworfen:** keine
**Rückfrage:** ob „Minus ausgleichen“ Summe und Rest nennt, wenn die erwarteten Einnahmen nur teilweise reichen
**Verifikation:** VERIFY: PASS (dotnet 8277, node 611), Sweeps 64/64. Davor zwei rote Läufe: `Money.coveredWord` als Wert auf Modulebene (aus den Review-Fixes), dann ein Fokus-Wettlauf aus budgeting-sctz7, beide behoben

---

## 2027-01-01 18:16 -- Task verified and completed: budgeting-wht0m - "Ein Minus in Zu verteilen, das erwartete Einnahmen decken, ist gelb statt rot: Buddy, „Zu tun“, Budget-Kopf, „Minus ausgleichen“ und „Targets anwenden“"

**Type:** Work / Task completion
**Task:** budgeting-wht0m - "Ein Minus in Zu verteilen, das erwartete Einnahmen decken, ist gelb statt rot: Buddy, „Zu tun“, Budget-Kopf, „Minus ausgleichen“ und „Targets anwenden“"
**Summary:** Ein Minus in Zu verteilen, das die offenen erwarteten Einnahmen decken, steht überall gelb statt rot. Reicht die Summe nicht, bleibt es rot, und „Zu tun“ nennt Summe und Rest
**Duration:** 1h 6m
**Verification:** PASS (iteration 2)
**Result source:** sidecar · layout both+sentinel · sidecar present
**Files changed:** 70
**Tests added:** 24
**ADRs written:** none

---

## 2027-01-01 18:13 -- Verification failed: budgeting-wht0m - "Ein Minus in Zu verteilen, das erwartete Einnahmen decken, ist gelb statt rot: Buddy, „Zu tun“, Budget-Kopf, „Minus ausgleichen“ und „Targets anwenden“"

**Type:** Work / Verification failure
**Task:** budgeting-wht0m - "Ein Minus in Zu verteilen, das erwartete Einnahmen decken, ist gelb statt rot: Buddy, „Zu tun“, Budget-Kopf, „Minus ausgleichen“ und „Targets anwenden“"
**Iteration:** 1 of 3
**Reasons:** Skizzenvergleich für „Minus ausgleichen“ scheitert manchmal, weil er nicht auf „Zuletzt verwendet“ wartet, kein Test für „Zu verteilen danach“ beim Zuweisen und die Zeile „von“
**Iteration hint:** likely-fixable
**Next:** kleine Funde, der Conductor behebt sie im Worktree (CLAUDE.md, „Wann was läuft“)

---

## 2027-01-01 17:11 -- Batch started: [budgeting-wht0m]

**Type:** Work / Batch start
**Tasks:** budgeting-wht0m - "Ein Minus in Zu verteilen, das erwartete Einnahmen decken, ist gelb statt rot: Buddy, „Zu tun“, Budget-Kopf, „Minus ausgleichen“ und „Targets anwenden“"
**Parallel:** no (1 worker), zweite Welle des Laufs, hängt an budgeting-sctz7

---

## 2027-01-01 17:11 -- Modeling / Promoted: budgeting-wht0m - "Ein Minus in Zu verteilen, das erwartete Einnahmen decken, ist gelb statt rot: Buddy, „Zu tun“, Budget-Kopf, „Minus ausgleichen“ und „Targets anwenden“"

**Type:** Modeling / Promote
**BC:** budgeting
**From → To:** backlog → todo

---

## 2027-01-01 17:11 -- Review-Lauf: budgeting-sctz7

**Type:** Review / Review-Lauf
**Bereich:** d704cfb2 (50 Dateien, 1520 neue Zeilen Produktivcode)
**Agents:** review-backend, review-frontend, review-design, review-tests, review-complexity
**Funde:** behoben 19, verworfen 3, Rückfrage 0, Ticket 0, Kann-Sammlung 6
**Commits:** c5106731 9d07548d 
**Verworfen:** zweiter Typ für dieselbe Einnahme (ändert das Verhalten, Muster der Steckbriefe), Hinweis zum ersetzten Entwurf der Karte (ein Formularplatz ist gewollt), Satz „Keine weiteren Eingänge.“ ohne jeden Eingang (steht so in der Task)
**Verifikation:** VERIFY: PASS (dotnet 8254, node 610), Sweeps 64/64

---

## 2027-01-01 16:39 -- Task verified and completed: budgeting-sctz7 - "Erwartete Einnahmen hinterlegen: „Jeden Monat erwarten“ an einer Buchung, Liste in den Einstellungen, BB erkennt am Payee, ob das Geld da ist"

**Type:** Work / Task completion
**Task:** budgeting-sctz7 - "Erwartete Einnahmen hinterlegen: „Jeden Monat erwarten“ an einer Buchung, Liste in den Einstellungen, BB erkennt am Payee, ob das Geld da ist"
**Summary:** Erwartete Einnahmen lassen sich an einer Buchung oder in den Einstellungen hinterlegen, BB erkennt am Payee, ob sie im laufenden Monat offen, gekommen oder ausgeblieben sind
**Duration:** 55m
**Verification:** PASS (iteration 1)
**Result source:** sidecar · layout both+sentinel · sidecar present
**Files changed:** 50
**Tests added:** 63
**ADRs written:** none

---

## 2027-01-01 15:43 -- Batch started: [budgeting-sctz7]

**Type:** Work / Batch start
**Tasks:** budgeting-sctz7 - "Erwartete Einnahmen hinterlegen: „Jeden Monat erwarten“ an einer Buchung, Liste in den Einstellungen, BB erkennt am Payee, ob das Geld da ist"
**Parallel:** no (1 worker), scoped: Roman nannte budgeting-sctz7, danach budgeting-wht0m (hängt davon ab, wird nach der Integration freigeschaltet)

---

## 2027-01-01 15:16 -- Modeling / Promoted: budgeting-sctz7 - "Erwartete Einnahmen hinterlegen: „Jeden Monat erwarten“ an einer Buchung, Liste in den Einstellungen, BB erkennt am Payee, ob das Geld da ist"

**Type:** Modeling / Promote
**BC:** budgeting
**From → To:** backlog → todo

---

## 2027-01-01 15:16 -- Modeling / Refined: budgeting-wht0m - Erwartete Einnahmen, freigegeben und geteilt

**Type:** Modeling / Refine
**BC:** budgeting
**Status after:** budgeting-sctz7 todo, budgeting-wht0m backlog (wartet auf budgeting-sctz7)
**Summary:** Roman hat die Skizze freigegeben. Geteilt in Hinterlegen und Erkennen (budgeting-sctz7) und die gelbe Anzeige (budgeting-wht0m), die darauf aufbaut. Entscheidungen in ADR 0127.
**Split into:** budgeting-sctz7, budgeting-wht0m
**ADRs written:** 0127

---

## 2027-01-01 15:10 -- Modeling / Refined: budgeting-wht0m - Erwartete Einnahmen, überall nur die Summe

**Type:** Modeling / Refine
**BC:** budgeting
**Status after:** backlog
**Summary:** Nach Romans Rückmeldung nennen Übersicht, Budget-Kopf, „Minus ausgleichen“ und „Targets anwenden“ nur die Summe der offenen Einnahmen, bei einer wie bei mehreren gleich. Aufgeschlüsselt wird nur in der Liste in den Einstellungen. Skizze dritte Fassung, Freigabe steht aus.
**ADRs written:** none

---

## 2027-01-01 14:55 -- Modeling / Refined: budgeting-wht0m - Erwartete Einnahmen, generisch und aus einer Buchung

**Type:** Modeling / Refine
**BC:** budgeting
**Status after:** backlog
**Summary:** Nach Romans Rückmeldung zur ersten Skizze: beliebig viele erwartete Einnahmen statt einer, angelegt aus einer Buchung („Jeden Monat erwarten“), Liste in den Einstellungen, Link aus „Minus ausgleichen“. Skizze jetzt dreizehn Ansichten, Freigabe steht aus.
**ADRs written:** none

---

## 2027-01-01 13:40 -- Modeling / Refined: budgeting-wht0m - Erwartete Einnahme, Kindergeld gelb statt rot

**Type:** Modeling / Refine
**BC:** budgeting
**Status after:** backlog
**Summary:** Skizze mit neun Ansichten unter design/skizzen/budgeting-wht0m/, Freigabe durch Roman steht aus. Geklärt: höchstens eine Einnahme, Erkennen am Payee, Hinterlegung als Zustand, offen und eingelöst aus dem Kassenbuch abgeleitet, jede Stelle urteilt über ihren eigenen Betrag. Vor dem Promoten in Server mit Karte und Anzeige teilen.
**ADRs written:** none, die ADR folgt nach der Freigabe

---

## 2027-01-01 12:52 -- Brainstorm: Geld, das zu einer anderen Zeit zählt (Kindergeld, Gehalt, Auslagen)

**Type:** Brainstorm
**Outcome:** vision extended
**BCs identified:** none (budgeting, ledger bestehen)
**Summary:** Die erwartete Einnahme aus Budget-Stufe 3 ist geschärft: nur das Kindergeld, ein spätester Tag, gelb statt rot, solange sie das Minus deckt, keine Buchung, Zu verteilen unverändert. Neu sind „Zählt ab“ für das früh gekommene Gehalt und die offene Auslage als Merker ohne Wirkung auf den Budgetstatus (nur eine Zeile im Fahrplan).
**ADRs written:** none
**Tasks captured (backlog):** budgeting-wht0m (erwartete Einnahme), ledger-j9a13 („Zählt ab“)
**Foundation tasks emitted:** skipped, das Projekt hat seine Grundlagen

---

## 2027-01-01 12:08 -- Work session ended

**Type:** Work / Session end
**Duration:** 50m
**Completed:** 2 (first-try PASS: 2, re-dispatched: 0, skipped: 0)
**Bounced:** 0
**Failed:** 0
**Escalated after verification:** 0
**Lost-result re-dispatches:** 0
**Lost-result escalations:** 0
**Dispatches:** banking-import-k8j3r: 1, banking-import-ckk0h: 1
**Commits:** 10
**Review:** review-backend, review-frontend, review-design und review-tests über beide Tasks, 11 Funde behoben (zwei echte Fehler mit Regressionstest), eine Rückfrage an Roman, Endstand db7202fc mit VERIFY: PASS und Sweeps 64/64
**Vision-conformance:** none — batch aligns with vision
**Batch mix:** 100% product-facing / 0% harness / 0% bookkeeping (2 tasks)
**Carry-over:** none — working tree clean

---

## 2027-01-01 12:08 -- Review-Lauf: banking-import-k8j3r, banking-import-ckk0h

**Type:** Review / Review-Lauf
**Bereich:** 3de82405..0b425a25 (19 Dateien, 43 neue Zeilen Produktivcode)
**Agents:** review-backend, review-frontend, review-design, review-tests
**Funde:** behoben 11, verworfen 0, Rückfrage 1, Ticket 0, Kann-Sammlung 2
**Commits:** ae65bdd4 (halb gelieferter Depotbestand galt im Sidecar als ganzer), ee2a7873 (Karte ING liest nach einem Speichern ohne Antwort nach), 2cb5d21b (Vertragsdatei, Consors-Test ohne Datenbank), db7202fc (Kommentare, README, Outcomes)
**Rückfrage:** Wort im Kartenkopf bei offener Wahl mit vorbelegten Häkchen (Prüfliste, Gruppe 97)
**Kann-Sammlung:** banking-import 20 und 21
**Verworfen:** keine
**Verifikation:** VERIFY: PASS (dotnet 8182, node 607), Sweeps 64/64, Sidecar 123 Tests im Docker-Image, alles auf db7202fc

---

## 2027-01-01 11:52 -- Task verified and completed: banking-import-ckk0h - "Karten ING und Consors: gelb statt „Eingerichtet“, solange nichts zum Abrufen gewählt ist"

**Type:** Work / Task completion
**Task:** banking-import-ckk0h - "Karten ING und Consors: gelb statt „Eingerichtet“, solange nichts zum Abrufen gewählt ist"
**Summary:** Karten ING und Consors sagen gelb „Nichts gewählt“, solange kein Importkonto oder Depot gewählt ist; Kopf und Untertitel von „Abrufen“ teilen sich die Bedingung
**Duration:** 31m
**Verification:** PASS (iteration 1)
**Result source:** sidecar · layout both+sentinel · sidecar present
**Files changed:** 10
**Tests added:** 2
**ADRs written:** none

---

## 2027-01-01 11:35 -- Task verified and completed: banking-import-k8j3r - "ING: ein Depotabruf ohne Dokument ist ein Fehler, kein leeres Depot"

**Type:** Work / Task completion
**Task:** banking-import-k8j3r - "ING: ein Depotabruf ohne Dokument ist ein Fehler, kein leeres Depot"
**Summary:** Schickt die ING zu einem Depot kein Dokument, ist das ein Fehler und kein leeres Depot; der letzte Bestand bleibt stehen, das Urteil gilt für beide Banken an einer Stelle
**Duration:** 14m
**Verification:** PASS (iteration 1)
**Result source:** sidecar · layout both+sentinel · sidecar present
**Files changed:** 9
**Tests added:** 3
**ADRs written:** none

---

## 2027-01-01 11:20 -- Batch started: [banking-import-k8j3r, banking-import-ckk0h]

**Type:** Work / Batch start
**Tasks:** banking-import-k8j3r - "ING: ein Depotabruf ohne Dokument ist ein Fehler, kein leeres Depot", banking-import-ckk0h - "Karten ING und Consors: gelb statt „Eingerichtet“, solange nichts zum Abrufen gewählt ist"
**Parallel:** scoped, Roman nannte beide Tasks; 2 Worker parallel (Server und Client, getrennter Code)

---

## 2027-01-01 11:20 -- Modeling / Promoted: banking-import-ckk0h - "Karten ING und Consors: gelb statt „Eingerichtet“, solange nichts zum Abrufen gewählt ist"

**Type:** Modeling / Promote
**BC:** banking-import
**From → To:** backlog → todo

---

## 2027-01-01 11:20 -- Modeling / Promoted: banking-import-k8j3r - "ING: ein Depotabruf ohne Dokument ist ein Fehler, kein leeres Depot"

**Type:** Modeling / Promote
**BC:** banking-import
**From → To:** backlog → todo

---

## 2027-01-01 11:06 -- Modeling / Captured: banking-import-ckk0h - "Karten ING und Consors: gelb statt „Eingerichtet“, solange nichts zum Abrufen gewählt ist"

**Type:** Modeling / Capture
**BC:** banking-import
**Filed to:** backlog
**Summary:** Antwort Romans aus der Prüfliste (C): Karten ING und Consors gelb, solange kein Konto oder Depot gewählt ist. Verfeinert, noch nicht promotet, das Wort bestätigt Roman.

---

## 2027-01-01 11:06 -- Modeling / Captured: banking-import-k8j3r - "ING: ein Depotabruf ohne Dokument ist ein Fehler, kein leeres Depot"

**Type:** Modeling / Capture
**BC:** banking-import
**Filed to:** backlog
**Summary:** Antwort Romans aus der Prüfliste (B): Eine Antwort der ING ohne MT535-Dokument gilt wie bei Consors als nicht geliefert. Verfeinert, noch nicht promotet.

---

