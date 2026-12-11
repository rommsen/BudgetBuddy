---
id: ADR-0110
title: Die Duplikatprüfung des Abrufs läuft gegen das Kassenbuch, zuerst im Schatten neben YNAB
scope: banking-import
status: accepted
date: 2026-12-05
related_tasks: [banking-import-sw1zc, banking-import-rw1j5]
related_adrs: ["0093", "0106", "0083", "0021"]
---

# ADR-0110: Die Duplikatprüfung des Abrufs läuft gegen das Kassenbuch, zuerst im Schatten neben YNAB

## Context
Ab dem 2. Februar 2027 gibt es YNAB nicht mehr (ADR 0106, Etappe 4 Punkt 3). Heute liest jeder Abruf die
YNAB-Buchungen des Importkontos und prüft neue Umsätze dagegen. Scheitert das Lesen, bucht der Abruf nichts
(ADR 0093 Punkt 8). Auch der Kategorie-Vorschlag über die Order-ID liest diese YNAB-Liste.

Das Kassenbuch spiegelt YNAB vollständig und kennt zusätzlich, was YNAB nicht hat: wartende Buchungen, Buchungen mit
gescheitertem Push und in BB erfasste, noch nicht gesendete. Nur YNAB kennt Buchungen, die der Spiegel noch nicht
geholt hat. Solange YNAB läuft, lässt sich ein Urteil gegen das Kassenbuch mit dem heutigen vergleichen.

## Decision
1. Die Duplikaterkennung des Abrufs läuft gegen die Buchungen des Kassenbuch-Kontos des Ziels, die im Kontostand
   zählen: nicht gelöscht oder verworfen, nicht zusammengelegt, auch wartende, nicht gesendete und in BB erfasste
   (Roman, 2026-12-05). Stufen und Rangfolge bleiben wie in `detectDuplicate`: Reference im Memo (nur Comdirect),
   `import_id`, dann Betrag, Tag ±1 und Payee. Als Übertrag gilt jede Buchung mit Übertragsbezug im Kassenbuch.
2. Bis zum Umstieg läuft sie im Schatten neben der YNAB-Erkennung (banking-import-sw1zc). Gebucht wird weiter nach dem YNAB-Urteil.
   Jede Abweichung steht als Zustand in der Tabelle `import_duplicate_comparisons` und als Zahl in einer Log-Zeile,
   ohne Anzeige in BB (Roman, 2026-12-05).
3. Umgestiegen wird nach Durchsicht der Vergleichsliste mit Roman, Ziel erste Januarhälfte 2027, vor dem Probelauf
   aus Etappe 4 Punkt 7 (banking-import-rw1j5). Mit dem Umstieg ist ADR 0093 Punkt 8 aufgehoben: Ohne YNAB wird gebucht, der Push
   scheitert und der nächste Abruf sendet erneut (ADR 0093 Punkt 7).
4. Vor der Prüfung läuft kein Spiegel-Lauf. Roman und Lena erfassen auf den Importkonten nichts mehr direkt in der
   YNAB-App (Roman, 2026-12-05). Die Klasse „Spiegel zurück“ des Vergleichs zeigt, ob das trägt.
5. Mit dem Umstieg liest auch der Order-ID-Vorschlag das Kassenbuch.

## Consequences
### Positive
- Der Abruf hängt nach dem Umstieg nicht mehr an YNABs Erreichbarkeit.
- Eine Buchung mit gescheitertem Push wird als möglicher Treffer gesehen, heute nicht.
- Der Umstieg stützt sich auf etwa drei Wochen Vergleich mit echten Abrufen.

### Negative
- Etwas mehr wartende Buchungen („doppelt?“), weil mehr Kandidaten geprüft werden.
- Bis zum Umstieg rechnet jeder Abruf zwei Urteile und liest einmal mehr aus dem Kassenbuch.
- Der Grund der Wartemarke („In YNAB steht eine Buchung …“) braucht mit dem Umstieg einen neuen Wortlaut. Der steht
  in banking-import-rw1j5 und kommt in die Prüfliste.

### Neutral
- `changedAtIng` („Bei der ING geändert?“) bleibt unverändert und behält den Vorrang.
- `Resolve` braucht weiter die YNAB-Einstellungen, das löst erst der Schalter aus Etappe 4 Punkt 7.

## Alternatives considered
- **Dauerhaft gegen YNAB prüfen:** geht ab Februar nicht mehr.
- **Gegen beide Quellen prüfen und vereinigen:** zwei Wahrheiten, und nach dem Termin fiele eine weg.
- **Ohne Schatten sofort umsteigen:** verworfen, widerspricht der Regel aus ADR 0106 (was YNAB als Vergleich braucht,
  kommt zuerst).
- **Rücktest über alle früheren Importe:** verworfen, der Stand des Kassenbuchs zum Zeitpunkt eines alten Imports
  lässt sich nicht billig herstellen.

## Nachtrag 2026-12-11: Umstieg (banking-import-rw1j5)
Umgestiegen am 11.12.2026 nach der Durchsicht der Schattenprüfung mit Roman (Fall d11, Übertrag 5 € ING nach
Comdirect: je Abruf beide Urteile unsicher, Klasse „gleich“; die Tabelle war sonst leer). Roman: Umstieg jetzt, nicht
erst im Januar. Seitdem urteilt der Abruf (Comdirect, ING Girokonto, ING Extra-Konto) nur gegen das Kassenbuch und
liest keine YNAB-Buchungen mehr, auch der Order-ID-Vorschlag liest das Kassenbuch (Punkt 5). ADR 0093 Punkt 8 ist
aufgehoben: Ohne YNAB wird gebucht, der Push scheitert und der nächste Abruf sendet erneut (ADR 0093 Punkt 7). Der
Grund der Wartemarke lautet „Im Kassenbuch steht schon eine Buchung mit gleichem Betrag am <Tag> bei <Payee>.“, bei
einem Übertrag „Im Kassenbuch steht ein Übertrag mit gleichem Betrag am <Tag>.“; schon geschriebene Wartemarken
behalten ihren Satz. Die Schattenprüfung ist ausgebaut. Die Tabelle `import_duplicate_comparisons` bleibt in der
Datenbank stehen (das Schema legt sie weiter an), nichts schreibt mehr hinein; sie fällt mit dem Rückbau.
