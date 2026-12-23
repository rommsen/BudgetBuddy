---
id: design-system-b4k7r
title: "Die Zurücktaste am Handy schließt das offene Sheet, statt die Seite zu verlassen"
status: doing
type: bug
context: design-system
created: 2026-12-23
completed:
depends_on: [design-system-001-styleguide, infrastructure-wk8wp]
blocks: []
tags: [bottomsheet, modal, handy, navigation, client]
related_adrs: [0005]
related_research: []
prior_art: [design-system-m4e7q]
---

## Why
Roman geht am Handy Buchungen durch, öffnet bei PayPal die Details und drückt die Zurücktaste, um das Sheet zu schließen. BB verlässt stattdessen das Durchgehen und zeigt die Übersicht. Das passiert ihm auch an anderen Stellen. Styleguide §7.15 verlangt schon „die Zurück-Geste schließt das Sheet“, gebaut ist es nicht: Ein offenes Sheet ist nur Zustand im Model, die Zurücktaste geht im Verlauf einen Schritt zurück, und der ist die Seite davor.

## What
Unter 1024 px schließt die Zurücktaste (oder Zurück-Geste) die oberste offene Ebene und sonst nichts. Das gilt für jedes `BottomSheet` und jeden `Modal`, gelöst im Design-System und nicht je Seite.

- **Wirkung:** dieselbe wie der Schließen-Weg der Ebene (`OnClose`). Ersetzt eine Auswahl den Inhalt des Sheets (Kategorie, Payee, Betrag, Regel-Formular), führt Zurück erst ins Sheet zurück, der nächste Druck schließt es. Eine Rückfrage über dem Sheet (`AboveSheet`) und die Rückfrage im Sheet (`ConfirmBlock`) brechen zuerst ab.
- **Ohne offene Ebene** bleibt Zurück, wie es ist.
- **Ab 1024 px** ändert sich nichts, auch nicht an Esc.
- **Technik (Vorschlag):** `CloseWatcher`. Das ist die Browser-Schnittstelle für „Schließen“ und reagiert auf Androids Zurücktaste, ohne den Verlauf anzufassen. Einträge per `history.pushState` sind die schlechtere Wahl: Sie stören `UrlRouter` und `trailAfter`, und nach × bliebe ein Eintrag übrig. Fehlt `CloseWatcher` im Browser, bleibt es beim heutigen Verhalten, ohne Fehler.
- **Eine gemeinsame Liste der offenen Ebenen** mit genau einem Watcher für die oberste. Mehrere Watcher ohne Nutzeraktion dazwischen fasst der Browser zusammen, ein Druck schlösse dann mehrere Ebenen. Ein Watcher ist nach dem Schließen verbraucht: Bleibt danach eine Ebene offen, auch dieselbe (Inhalt gewechselt, `OnClose` hat eine Rückfrage geöffnet oder nichts getan), braucht es einen neuen. Schließt die Ebene anders (×, Abdunklung, Speichern, Seitenwechsel), wird er mit `destroy()` entfernt.

## Acceptance criteria
- [ ] GIVEN im Durchgehen sind bei 412 px die Details offen WHEN eine Schließen-Anforderung des Browsers kommt THEN ist das Sheet zu, dieselbe Karte steht da und die Route ist weiter `#/review`.
- [ ] Steht im Detail-Sheet die Kategorie-Auswahl, führt die erste Anforderung ins Detail zurück, die zweite schließt es.
- [ ] Liegt eine Rückfrage über dem Sheet, schließt die erste Anforderung nur sie, das Sheet bleibt.
- [ ] Zweimal nacheinander öffnen und mit Zurück schließen geht, ebenso nach einem Schließen per ×. Nach × bleibt kein Watcher übrig: Der nächste Druck geht im Verlauf zurück.
- [ ] Lehnt `OnClose` das Schließen ab (laufendes Speichern), bleibt das Sheet offen und der nächste Druck trifft wieder das Sheet.
- [ ] Ein Sheet, das ohne Tipp aufgeht (Sheet „Minus ausgleichen“ aus „Zu tun“, nach dem Laden), schließt mit Zurück ebenso.
- [ ] Ist im Kassenbuch das Detail über seine Route `#/ledger/entry/<id>` offen, führt ein Druck zurück zur Liste, kein zweiter ist nötig und kein weiterer Druck öffnet das Detail wieder.
- [ ] Ab 1024 px entsteht kein Watcher. Mit Esc an einer Tastatur schließt unter 1024 px genau eine Ebene, nicht zwei.
- [ ] Ohne `CloseWatcher` im Browser läuft alles wie heute, ohne Fehler in der Konsole.
- [ ] Der Worker geht alle Aufrufer von `BottomSheet` und `Modal` durch und nennt im OUTCOME jeden, bei dem Zurück und der sichtbare Schließen-Weg verschieden wirken.
- [ ] Ein Browser-Test mit Kennung nach Test-Doktrin, vor dem Fix rot. Wie er die Anforderung auslöst, steht im OUTCOME.
- [ ] Styleguide §7.1 und §7.15 und die README von design-system beschreiben das Verhalten.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`, Sweeps einmal am Endstand.
- [ ] Auf Romans Handy schließt die Zurücktaste in der installierten BB-App das Sheet im Durchgehen und im Budget. [human-eye]

## Notes
- Fundstellen: `BottomSheetInternal` und `ConfirmBlock` in `DesignSystem/BottomSheet.fs`, `ModalInternal` mit der Liste `openDialogs` in `DesignSystem/Modal.fs`, `UrlRouter.fs`, `trailAfter` in `src/Client/State.fs`.
- `BottomSheet.view` ist immer im DOM, offen heißt `IsOpen`. `viewBelowLg` ist ab 1024 px ausgeblendet.
- Geprüft an der WICG-Erklärung und MDN zu CloseWatcher (2026-12-23): Androids Zurücktaste und Zurück-Geste lösen ihn aus, Esc ebenso. Offen: ob `preventDefault()` auf der Taste Esc den Watcher aufhält (HTML-Standard, Abschnitt „Close requests and close watchers“). Die Stufen aus §7.8 nehmen Esc heute per `preventDefault`.
- Unterstützung: Chrome für Android ja. Für Samsung Internet nennen die gefundenen Tabellen Version 28. In welchem Browser Roman BB installiert hat, ist nicht bekannt, das zeigt die Prüfung am Handy (Punkt in der Prüfliste).
- Die Zurücktaste lässt sich im Desktop-Chromium von Playwright nicht drücken. Esc bei 412 px löst denselben Watcher aus, sofern kein Handler die Taste vorher nimmt.
- `design-system-cz7w7` (Bausteine ohne Aufrufer) ändert dasselbe Verzeichnis: nicht in derselben Welle bauen.
