<!-- Bestehende Datei: der ganze Inhalt mit dem neuen Abschnitt „Nachtrag 2026-12-06, Schreibwege und Deaktivieren in BBs Kategorienliste umgesetzt (budgeting-w6s2a …)“ am Ende und budgeting-w6s2a in related_tasks. Nur dieser Abschnitt und related_tasks sind neu. -->
---
id: 0088
title: Kategorien verwalten: Anlegen und Umbenennen über YNAB, Deaktivieren und Reihenfolge nur in BB
scope: budgeting
status: accepted
date: 2026-11-08
supersedes: []
superseded_by: []
related_tasks: [budgeting-pscgb, budgeting-sn2sn, budgeting-t7dka, budgeting-nyx75, ledger-xeza9, budgeting-w6s2a]
related_adrs: [0083, 0084, 0086]
related_research: []
---

# ADR 0088: Kategorien verwalten

## Context
Etappe 2 des Fahrplans (ADR 0086): Kategorien sollen in BB angelegt, umbenannt, in eine andere Gruppe
verschoben und deaktiviert werden, nie gelöscht. Die Kategorienliste kommt heute aus YNAB (Kategorie-Spiegel,
`upsertCategories`). Die YNAB-API (OpenAPI-Spezifikation, `https://api.ynab.com/papi/open_api_spec.yaml`, gelesen
2026-11-08) kann Kategorien anlegen (`POST /plans/{id}/categories`, `name` und `category_group_id`), ändern
(`PATCH .../categories/{id}`: `name`, `note`, `category_group_id`, Goal-Felder) und Gruppen anlegen und umbenennen
(`POST`/`PATCH .../category_groups`, `name` bis 50 Zeichen). Sie kann eine Kategorie nicht ausblenden (kein
schreibbares `hidden`), nicht löschen und keine Reihenfolge setzen.

## Decision
Entschieden von Roman am 2026-11-08.

1. **Anlegen, Umbenennen, Gruppe wechseln, Gruppen anlegen und umbenennen** gehen über die YNAB-API. BB schreibt
   nach YNAB und zieht danach die Kategorienliste über den Kategorie-Spiegel nach. YNAB bleibt die Quelle der Liste
   und der Namen; BB hält dafür kein eigenes Ereignis (kein Geld, ADR 0083).
2. **Deaktivieren nur in BB.** Eine deaktivierte Kategorie verschwindet in BB aus Auswahl und Budget-Liste; ihre
   Buchungen und Historie bleiben. Deaktivieren geht nur, wenn sie im laufenden Monat kein verfügbares Geld hat und
   in keinem künftigen Monat Geld zugewiesen ist. Hat sie in einem Monat dennoch Aktivität oder Verfügbares (etwa
   durch eine spätere Buchung), zeigt BB sie in diesem Monat wieder, damit kein Geld unsichtbar wird. In YNAB bleibt
   sie sichtbar; BB zeigt den Hinweis, sie dort von Hand auszublenden. Blendet Roman sie in YNAB aus, übernimmt BB das
   wie bisher (`Hidden`). Zustand, kein Ereignis (ADR 0083).
3. **Eigene Reihenfolge in BB.** BB merkt sich je Gruppe eine eigene Reihenfolge der Kategorien und zeigt sie in
   Budget und Auswahl. YNAB behält seine eigene; beide laufen auseinander, das ist gewollt. Neue Kategorien aus YNAB
   stehen am Ende ihrer Gruppe. Zustand, kein Ereignis.
4. **Kein Löschen.**

## Consequences
- Deaktivieren und Reihenfolge sind die ersten Stellen, an denen BB bewusst anders aussieht als YNAB. Wer in YNAB
  nachsieht, findet dort eine andere Reihenfolge und Kategorien, die BB nicht zeigt.
- Ein Fehler beim Schreiben nach YNAB lässt die Liste unverändert; BB meldet ihn konkret und ändert nichts lokal.

## Alternatives considered
- **Deaktivieren weglassen**, nur in YNAB ausblenden: abgelehnt, Roman will es in BB.
- **Reihenfolge aus YNAB übernehmen**, Pfeile weglassen: abgelehnt, Roman will die eigene Reihenfolge in BB.
- **Kategorien als BB-eigene Ereignisse führen:** abgelehnt, YNAB bleibt Quelle der Liste, solange die API Anlegen
  und Umbenennen kann.

## Nachtrag 2026-11-08, Deaktivieren umgesetzt (budgeting-sn2sn)
Zu Punkt 2: Künftige Zuweisungen prüft BB über sein Soll in den übernommenen Monaten (Faltung aus `events`), nicht über weitere YNAB-Aufrufe; das Verfügbare des laufenden Monats kommt aus YNAB. Deaktiviert und in YNAB ausgeblendet bleiben getrennt: deaktivierte Kategorien fehlen im Picker ganz, ausgeblendete stehen weiter unter "Versteckt".

## Nachtrag 2026-11-09, Targets anwenden (budgeting-t7dka)
Zu Punkt 2: Targets anwenden lässt in BB deaktivierte Kategorien ganz weg, auch wenn sie im Monat wegen Aktivität oder Verfügbarem in der Liste stehen (Vorschau, Anwenden und das Feld der Leiste Monatserster, über `targetApplicationLines`). Ist BBs Deaktivieren-Zustand nicht lesbar, halten Vorschau und Anwenden an und es geht nichts nach YNAB; anders als die Budget-Seite gilt hier kein bestes Bemühen, weil es um Geld geht. Verschieben, Zuweisen und Pausieren bleiben unverändert.

## Nachtrag 2026-11-20, Gruppe deaktivieren (budgeting-nyx75, Roman 2026-11-20: alle Empfehlungen angenommen)
Zu Punkt 2 und 4: Roman will Kategoriegruppen loswerden ("Ich kann keine Budget-Gruppen löschen") und hat am 2026-11-20 "In BB ausblenden" gewählt. Die YNAB-API kann eine Gruppe weder ausblenden noch löschen: `SaveCategoryGroup` hat nur `name`, ein `DELETE` gibt es nur für Buchungen und geplante Buchungen (OpenAPI-Spezifikation Version 1.91.0, gelesen 2026-11-20, Bericht `.agentheim/knowledge/research/ynab-api-kategoriegruppen-ausblenden-2026-11-20.md`). Punkt 4 (kein Löschen) bleibt.

1. **Eigener Zustand je Gruppe.** BB merkt eine deaktivierte Gruppe in einer eigenen Tabelle (`budget_category_group_layout`), nicht als Flag an jeder ihrer Kategorien. Zustand, kein Ereignis (ADR 0083). Nach YNAB geht nichts; BB zeigt wie bei Kategorien den Hinweis, sie dort von Hand auszublenden.
2. **Wirksam deaktiviert** ist eine Kategorie, wenn sie selbst oder ihre Gruppe deaktiviert ist. Die Regel steht an einer Stelle (rein in `src/Shared`) und gilt überall, wo heute das Deaktivieren einer Kategorie gilt: Picker, Budget-Liste (mit derselben Ausnahme bei Aktivität oder Verfügbarem), Targets anwenden, angepinnte Kategorien, Seite Kategorien, seit ledger-xeza9 auch Bobs Kategorienliste, Vorschau und Commit (ADR 0097 Nachtrag 2026-12-06, ohne die Ausnahme der Budget-Liste). Eine Kategorie, die YNAB neu in der Gruppe anlegt oder in sie verschiebt, ist damit ohne Zutun deaktiviert; eine, die die Gruppe verlässt, gilt wieder nach ihrem eigenen Zustand.
3. **Aktivieren der Gruppe** bringt genau den Stand davor zurück: einzeln deaktivierte Kategorien bleiben deaktiviert, BBs Reihenfolge je Gruppe bleibt erhalten.
4. **Deaktivieren nur ohne Geld in der Gruppe:** jede nicht gelöschte Kategorie der Gruppe (auch einzeln deaktivierte und in YNAB ausgeblendete) hat im laufenden Monat kein Verfügbares und in keinem übernommenen künftigen Monat BB-Zuweisung. Sonst lehnt BB mit allen Gründen und Beträgen ab und schreibt nichts. Eine leere Gruppe lässt sich deaktivieren.
5. **In eine deaktivierte Gruppe** legt BB keine Kategorie an und verschiebt keine dorthin (Auswahl ohne sie, Prüfung an der API-Grenze).

## Nachtrag 2026-12-06, BB führt die Kategorienliste (ADR 0111)
Punkt 1 ändert sich: YNAB ist nicht mehr die Quelle der Liste und der Namen. BB hält eine eigene Kategorienliste als Zustand (budgeting-c4t7k), alle Leser lesen nur sie (budgeting-h5n8x, ledger-b3q6w). Bis zum Schalter aus Etappe 4 Punkt 7 bleibt YNAB Schreibziel: zuerst YNAB, bei Erfolg die Zeile in BBs Liste in derselben Anfrage; ohne YNAB-Ziel vergibt BB die Id (budgeting-w6s2a). „Kategorien als BB-eigene Ereignisse“ bleibt verworfen. In YNAB ausgeblendete Kategorien werden beim Schalter deaktiviert, YNABs Reihenfolge der Gruppen wird eingefroren (ADR 0111 Punkt 8 und 9).

## Nachtrag 2026-12-06, Schreibwege und Deaktivieren in BBs Kategorienliste umgesetzt (budgeting-w6s2a, ADR 0111 Punkt 7)
Zu Punkt 1: Anlegen, Umbenennen und Verschieben einer Kategorie und Anlegen und Umbenennen einer Gruppe prüfen gegen BBs Kategorienliste, nicht mehr gegen YNABs Liste, und sammeln alle Gründe einer Anfrage (Name nicht leer, Kategorie- und Gruppenname höchstens 50 Zeichen, eindeutig in der Gruppe bzw. unter den Gruppen ohne Unterschied der Schreibweise gegen jede nicht gelöschte Zeile, auch in YNAB ausgeblendete und in BB deaktivierte, nie in eine deaktivierte Gruppe; änderbar und Ziel nur, was die Seite zeigt). Ob ein YNAB-Ziel aktiv ist, entscheidet allein `Categories.ynabTarget` (bis Etappe 4 Punkt 7: Token und Budget gesetzt). Mit YNAB-Ziel geht zuerst der Aufruf zu YNAB; bei Erfolg schreibt der Befehl in derselben Anfrage die Zeile in die Liste (mit YNABs Id) und Name samt Gruppenname in `ledger_categories`, in einer Transaktion, ohne zweiten Abruf. Das Nachziehen über den Kategorie-Spiegel nach dem Schreiben (`RefreshMirror`) entfällt. Ohne YNAB-Ziel schreibt BB allein und vergibt eine Guid. Neue Kategorien stehen am Ende ihrer Gruppe, verschobene am Ende der neuen Gruppe, neue Gruppen am Ende der Gruppen (ADR 0111 Punkt 9). Scheitert das lokale Schreiben nach einem gelungenen YNAB-Aufruf, meldet BB „In YNAB gespeichert, in BB noch nicht sichtbar. Der nächste Spiegel-Lauf zieht es nach.“; der Spiegel-Lauf trägt die Zeile nach.

Zu Punkt 2 und zum Nachtrag vom 2026-11-08: Das Verfügbare des laufenden Monats beim Deaktivieren (Kategorie und Gruppe) kommt nicht mehr aus YNAB, sondern aus BBs gespeichertem Stand des laufenden Berliner Monats als BBs Zahl wie auf der Budget-Seite (`QueryHandlers.pickerFiguresWith`). Hat der laufende Monat keinen Stand oder ist er nicht lesbar, lehnt BB ab („Der laufende Monat hat in BB noch keinen Stand, nicht deaktiviert. Die Budget-Seite einmal öffnen.“) und fragt YNAB nicht. Eine Kategorie, die in der Liste steht, aber nicht im Stand, hat Verfügbar 0. Die Kategorien einer Gruppe für die Prüfung sind die nicht gelöschten der Liste.

### Alternatives considered
- **Ohne Stand YNAB fragen.** Verworfen bei der Verfeinerung: ein zweiter Lesepfad, der mit dem Schalter wieder entfiele; der Stand entsteht beim ersten Öffnen der Budget-Seite im Monat.
- **Liste und `ledger_categories` in zwei Transaktionen.** Verworfen: ein Wurf zwischen beiden ließe Liste und Kassenbuch-Namen auseinander laufen; eine Transaktion auf derselben Verbindung kostet nichts.
