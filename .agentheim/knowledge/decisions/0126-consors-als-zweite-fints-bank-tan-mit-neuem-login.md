---
id: ADR-0126
title: Consors als zweite FinTS-Bank, die TAN geht mit einem neuen Login mit
scope: global
status: accepted
date: 2026-12-31
supersedes: []
superseded_by: []
amends: [0102, 0103, 0117]
related_tasks: [banking-import-krjey, banking-import-x8aj9, banking-import-khyrs, banking-import-nqgt0, banking-import-k8j3r]
related_adrs: [0071, 0102, 0103, 0114, 0117]
related_research: [consors-depot-und-kursquellen-2026-12-18]
---
# ADR-0126: Consors als zweite FinTS-Bank, die TAN geht mit einem neuen Login mit

Von Roman freigegeben am 2026-12-31.

## Context
Roman will sein Consors-Depot in BB, nur das Depot, außerhalb des Budgets (2026-12-31). Die Sonde banking-import-krjey hat gezeigt: Der
Bestand kommt per HKWPD, BBs MT535-Leser versteht ihn. Beim ersten Login verlangt die Bank eine TAN, die Roman in der
Consorsbank-App erzeugt und abtippt. Fünf Minuten später ging der Login mit derselben Kundensystem-ID ohne TAN, 54 Minuten später auch mit
einer neuen. Wie lange das hält, ist nicht gemessen. Der Sidecar kennt heute nur die ING und ist zustandslos (ADR 0102 Punkt 2). ADR 0117 Punkt 10 verlangt für eine zweite Bank ein eigenes ADR.

## Decision
1. **Bank per Schlüssel.** Jede Anfrage an `/v1/accounts` und `/v1/holdings` trägt `bank` mit `ing` oder `consors`, ein anderer Wert ist 400. URL, BLZ und
   Verfahren stehen je Bank fest im Sidecar und kommen nie aus der Anfrage. `/v1/statements` bleibt der ING vorbehalten.
2. **Kein offener Dialog.** Der Sidecar bleibt zustandslos, ein Aufruf ist ein Dialog. Verlangt Consors eine TAN und die Anfrage trägt keine, beendet er
   den Dialog und antwortet mit `tanRequired`. Mit der TAN ruft BB neu auf, der Sidecar meldet sich an, schickt sie auf die 0030 und liest im selben
   Dialog weiter. Das geht, weil die App die TAN ohne Bezug zu einer Anfrage erzeugt. **Noch nicht belegt:** dass eine TAN gilt,
   die vor dem Login erzeugt wurde. Die Probe am 2026-12-31 (`consors.sh --tan-vorab`) kam ohne TAN durch und sagt dazu nichts. Belegt wird es, sobald
   die Bank wieder eine verlangt. Scheitert es, gilt die erste Alternative unten; betroffen ist nur der Sidecar und der Aufruf mit TAN.
3. **Keine gespeicherte Kundensystem-ID.** Der Sidecar synchronisiert bei jedem Aufruf wie bei der ING. Die Ausnahme von der TAN hängt laut Messung nicht
   an ihr. BB hat damit ein Geheimnis weniger.
4. **„TAN nötig“ ist ein gespeicherter Zustand.** Nach `tanRequired` fragt BB Consors nicht mehr an, weder automatisch noch über „Abrufen“, bis Roman
   eine TAN eingibt oder die Zugangsdaten neu speichert. Damit braucht es keinen Schalter zwischen Abruf im Hintergrund und von Hand: Hält die
   Ausnahme Monate, läuft Consors im automatischen Abruf mit. Hält sie einen Tag, steht nach dem nächsten Lauf „TAN nötig“.
5. **Abgelehnte Anmeldung** wie bei der ING (ADR 0102 Punkt 6), mit eigener Sperre je Bank. Eine abgelehnte TAN ist keine abgelehnte PIN: der Zustand
   bleibt „TAN nötig“, BB wiederholt nichts.
6. **Reihenfolge im Lauf:** ING, Consors, Comdirect. Consors bucht nichts, es liefert einen Depotbestand. Ein Problem dort beendet den Lauf der
   anderen nicht (ADR 0103 Punkt 3).
7. **Depot:** `DepotBank` bekommt Consors. Bestand, Auffangkonto und Bewertung laufen wie beim Direkt-Depot der ING (ADR 0117).
8. **Egress:** Der Proxy lässt genau `fints.ing.de:443` und `brokerage-hbci.consorsbank.de:443` durch.
9. **Eigenheiten der Bank** (Signaturkopf mit PIN:2, HKWPD ohne HKTAN, Depot aus der UPD) gelten im Sidecar nur für Consors. Der Weg der ING bleibt, wie er ist.

## Consequences
### Positive
- Kein Dialogzustand, kein Ablauf von Handles, kein Pickle mit PIN zwischen zwei Aufrufen.
- Die offene Frage nach der Dauer der Ausnahme blockiert den Bau nicht.
### Negative
- Eine TAN kostet einen Login mehr: der erste endet mit `tanRequired`, der zweite trägt die TAN.
- Der Vertrag des Sidecars ändert sich auch für die ING (Pflichtfeld `bank`). App und Sidecar gehen immer zusammen in die Produktion.
- Die Korrektur am Signaturkopf greift in python-fints ein, bis PR 214 dort veröffentlicht ist.

## Alternatives considered
- **Dialog offen halten und die TAN nachreichen:** Zustand im Sidecar oder ein Blob von python-fints, das die PIN enthält und per Pickle gelesen wird. Nur
  nötig, falls die Prüfung zu Punkt 2 scheitert, dann im Speicher des Sidecars mit kurzer Frist.
- **Kundensystem-ID speichern** und die Synchronisierung sparen: ein Dialog weniger je Aufruf, dafür ein weiteres Geheimnis in den Einstellungen und im
  Vertrag. Kommt dazu, falls sich zeigt, dass die Ausnahme doch an ihr hängt.
- **Schalter „automatisch abrufen“ je Bank:** Punkt 4 entscheidet dasselbe von selbst.
- **Zweiter Sidecar für Consors:** doppelte Abhängigkeiten und Netze für zwei abweichende Stellen.
- **Eigener Port `BankPort` wie Comdirect (ADR 0071):** dort geht es um Push-TAN und Token, nichts davon passt.

## Nachtrag 2026-12-31 (banking-import-khyrs, im Bau entschieden)
- **Zu Punkt 5, von Roman am 2027-01-01 bestätigt:** „Abrufen“ von Hand hebt bei Consors keine Sperre auf, auch keine ohne 9942. Bei der ING hebt es eine Sperre ohne 9942 auf. Grund:
  „Abrufen“ fragt alle Banken und schickte sonst jedes Mal dieselbe abgelehnte PIN mit. Aufheben können die Sperre ein gelungener Verbindungstest, eine gelungene Anmeldung mit TAN
  (beides nicht nach 9942) und neue Zugangsdaten.
- **Zu Punkt 2 und 7:** Ist ein Depot gewählt, holt der Aufruf mit TAN den Bestand, die Depots zur Auswahl kommen aus der gespeicherten Liste. Ein zweiter Aufruf bräuchte eine zweite TAN oder
  die Ausnahme. Aus demselben Grund ist genau ein Depot wählbar.
- **Zu Punkt 4 und 5 (Review):** Sperre und „TAN nötig“ schließen sich aus. Verlangt die Bank eine TAN, fällt eine Sperre ohne 9942, lehnt sie die Anmeldung ab, fällt „TAN nötig“. Vorher
  standen beide, und der Satz zur Sperre („tippe auf Verbindung testen“) half nicht, weil der Test bei „TAN nötig“ nicht anruft.
- **Zu Punkt 7 (Review):** Eine Antwort ohne ein einziges MT535-Dokument gilt bei Consors als nicht geliefert, nie als leeres Depot. BB setzte das Depot sonst auf 0 und buchte beim nächsten
  Bewerten den ganzen Wert ab. Bei der ING gilt seit banking-import-k8j3r dasselbe (Entscheidung Roman, 2027-01-01). Ein leeres Depot ist bei beiden Banken
  ein Dokument ohne Position.
