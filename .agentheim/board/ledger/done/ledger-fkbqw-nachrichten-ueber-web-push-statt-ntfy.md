---
id: ledger-fkbqw
title: "Nachrichten bei neuen Fragen über Web-Push statt ntfy"
status: done
type: feature
context: ledger
created: 2026-12-23
completed:
depends_on: []
blocks: [banking-import-r9tfx]
tags: [backend, frontend, multi-user, pwa, web-push, benachrichtigung, secrets]
related_adrs: [0010, 0057, 0071, 0121, 0122, 0123, 0124]
related_research: []
prior_art: [ledger-g47hp, ledger-g6jy5]
---

## Why
Roman, 2026-12-23: ntfy war die falsche Wahl. Er will keine zweite App installieren, die Nachricht soll von BB selbst kommen, und ein Tipp soll direkt zu den Fragen führen. ntfy (`ledger-g47hp`, ADR 0123) ist gebaut, aber nicht deployt und auf keinem Gerät eingerichtet. Die Produktion kennt die Tabellen nicht, es gibt nichts zu übernehmen.

## What
Der Transport wechselt von ntfy auf Web-Push. Umbau, kein Zurückdrehen von e2ca341e: spätere Commits bauen darauf auf.

**Bleibt:** Fälligkeit (5 Minuten nach der letzten, höchstens 30 nach der ältesten Frage), der Satz mit Name und Zahl, `question_notifications`, erst senden, dann eintragen, Pausen bei Störungen (1, 5, 15, 60 Minuten), Testnachricht, Takt von einer Minute, ohne `BB_PUBLIC_URL` sendet BB nichts.

**Entfällt:** ntfy.sh, das Thema samt Kopieren, Erneuern und Abonnieren, der Endpoint dazu, die Tabelle `user_notifications`, die Ausnahme für das Thema in `CLAUDE.md`.

### Server
- **Abo je Gerät:** Tabelle `push_subscriptions` mit `endpoint` als Schlüssel, Nutzer, `p256dh`, `auth`, `enabled_since`. Erneutes Speichern desselben Endpoints aktualisiert die Zeile. Wechselt der Nutzer des Geräts, gehört das Abo danach ihm, mit neuem `enabled_since`.
- **Wem gesendet wird:** an alle Geräte des Gefragten, je Gerät nur Fragen seit dessen `enabled_since`. Eine Frage gilt als gemeldet, sobald ein Gerät angenommen hat. Störungen und Pausen gelten je Gerät.
- **404 und 410** löschen das Abo. Andere 4xx außer 429: kein neuer Versuch, bis das Gerät neu einschaltet oder eine Testnachricht durchgeht.
- **Paket:** `Lib.Net.Http.WebPush` mit eingespeistem `HttpClient`. Nicht `WebPush` 1.0.13 wie in Souls: Die DLL enthält nur `aesgcm`, nicht `aes128gcm` (RFC 8291), am 2026-12-23 an den Zeichenketten der DLL geprüft. Eignung für .NET 10 zuerst prüfen. Passt es nicht, ist `WebPush` 1.0.13 der zweite Weg, dann mit `aesgcm` und angepasstem Kriterium: Souls nutzt es für Android. Keine eigene Kryptografie.
- **VAPID-Schlüssel** erzeugt BB beim ersten Bedarf und speichert den privaten verschlüsselt (`Persistence.Encryption`). Scheitert die Entschlüsselung, entstehen keine neuen, das würde alle Abos entwerten; Fehler ins Log. Subject ist `BB_PUBLIC_URL`, keine Mailadresse. Nur der öffentliche Schlüssel geht an den Client.
- **Endpoint prüfen:** nur HTTPS und nur bekannte Push-Dienste (`fcm.googleapis.com` für Chrome auf Android und PC, `updates.push.services.mozilla.com` für Firefox), keine Umleitungen. Der Server schickt sonst Anfragen an beliebige Adressen.
- Endpoint, `p256dh` und `auth` stehen nie in Log oder Fehlertext.

### Service Worker
- Eine Zusatzdatei unter `src/Client/public/`, eingebunden über `workbox.importScripts`. `generateSW`, Precache, `/api`-Regeln und der Ablauf aus ADR 0057 bleiben. Kein `fetch`-Listener in der Zusatzdatei. Sie und `sw.js` gehen mit `Cache-Control: no-cache` hinaus.
- `push`: zeigt den Satz als Titel, mit BBs Icon. Eine neuere Nachricht ersetzt die ältere (`tag`).
- `notificationclick`: öffnet `#/fragen`. Vorbild `handleNotificationClick` in `~/src/souls/src/Client/public/sw.js`: offene App in den Vordergrund und per `postMessage` mit Bestätigung hinführen, ohne Bestätigung `navigate`, ohne offene App `openWindow("/#/fragen")`. In der offenen App läuft das über die normale Navigation, damit eine angefangene Eingabe geschützt bleibt wie bei jedem Seitenwechsel.
- Dreht der Browser das Abo (`pushsubscriptionchange`), zieht der nächste Start der App es nach.

### Client
Karte „Nachrichten an <Name>“ nach der Skizze. Der Zustand kommt aus dem Browser (Unterstützung, Erlaubnis, Abo) und der Bestätigung des Servers für genau diesen Endpoint; „an“ nur, wenn beide zustimmen (Vorbild `parsePushStatus` und `reconcilePushStatus` in Souls, ADR 0009 dort). Einschalten bestellt ein altes Abo zuerst ab, dann neu. Die Erlaubnis fragt BB nur nach dem Tipp auf den Schalter. Ausschalten löscht das Abo auf beiden Seiten.

Zustände: aus, an, vom Browser blockiert, Abo verloren, dazu wie heute „auf diesem Server nicht eingerichtet“ und Rückmeldung am Ort. Ein Browser ohne Push: Schalter gesperrt mit einem Satz.

## Acceptance criteria
- [ ] Die Fälle zu Fälligkeit, Zahl, Neustart und Pausen aus `NotificationTests.fs` bestehen weiter, mit dem neuen Transport.
- [ ] GIVEN zwei Geräte von Lena THEN bekommen beide die Nachricht. GIVEN eines nimmt an, das andere antwortet mit 500 THEN gilt die Frage als gemeldet, keine zweite Nachricht an das erste.
- [ ] GIVEN 404 oder 410 THEN ist das Abo gelöscht und die Karte zeigt auf dem Gerät „Abo verloren“.
- [ ] GIVEN ein Gerät wechselt von Roman zu Lena THEN gehen Nachrichten an Lena dorthin, die an Roman nicht mehr, und ältere Fragen an Lena meldet BB dort nicht.
- [ ] GIVEN ein Endpoint ohne HTTPS oder außerhalb der Liste THEN lehnt BB das Abo mit konkreter Meldung ab.
- [ ] Die Anfrage an den Push-Dienst trägt `Content-Encoding: aes128gcm` und einen VAPID-Header; ein Test entschlüsselt den Rumpf und findet nur den Satz und das Ziel, nichts aus der Buchung.
- [ ] GIVEN die Entschlüsselung des privaten Schlüssels scheitert THEN keine neuen Schlüssel, Fehler im Log. Der private Schlüssel geht nie an den Client (Vorbild `SettingsSecretsTests.fs`), Endpoint und Abo-Schlüssel stehen in keinem Log.
- [ ] `RemotingEndpointNegativeTests.fs` hat eine Zeile je neuem Endpoint. Ohne bekannten Nutzer antwortet jeder Aufruf mit `Error`.
- [ ] Reine Tests für den Zustand aus Browser und Server: „an“ nie ohne Bestätigung des Servers, auch nicht, wenn die Antwort fehlt.
- [ ] Prüfung am Build: `sw.js` importiert die Zusatzdatei, sie hat keinen `fetch`-Listener, keine Route cacht `/api`; der Server liefert beide mit `no-cache`.
- [ ] Browser-Test mit echtem Service Worker: Klick auf die Nachricht führt eine offene App zu `#/fragen` und öffnet ohne offene App ein Fenster dort.
- [ ] Kein Test ruft einen Push-Dienst auf, Netz- und Verdrahtungs-Wächter sind umgestellt, je mit Gegenbeweis.
- [ ] `git grep -i ntfy` findet nur noch ADRs, erledigte Tasks, Protokoll, Fahrplan und die Skizze von `ledger-g47hp`.
- [ ] `npm run skizze:vergleich -- ledger-fkbqw` endet mit Exit 0, Abweichungen nur die genannten.
- [ ] Ein ADR (global) löst 0123 ab und übernimmt daraus, was bleibt; ADR 0071 Punkt 9 bekommt einen Nachtrag.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`.
- [ ] Nach dem Deploy: Testnachricht auf Romans Handy bei geschlossener App, einmal ohne Tailscale; ein Tipp mit Tailscale öffnet „Fragen an dich“. [human-eye]

## Notes
Freigabe des Umbaus: Roman, 2026-12-23. Skizze: `design/skizzen/ledger-fkbqw/` (`einstellungen`, mit Umschalter für die Zustände), von Roman freigegeben am 2026-12-23.

**Beim Integrieren (Conductor):** Ausnahme für das ntfy-Thema und der Satz zur Rückfrage in `CLAUDE.md`; `vision.md` (Zeilen 5, 180, 218), `context-map.md` und factsheets-README („Erinnerung per ntfy“) auf den neuen Kanal; `banking-import-r9tfx` auf diese Task umhängen; Punkte `w23-g47hp-*` in der Prüfliste ersetzen.

**Grenzen:** Empfang ohne Tailscale ist in Souls recherchiert (`web-push-tailscale-reachability-2026-06-01`), für BB auf dem Gerät noch nicht belegt. Zum Öffnen braucht das Handy Tailscale. Roman und Lena haben nur Android (Roman, 2026-12-23), für das iPhone baut BB nichts. Der Push-Dienst sieht Zeitpunkt und Größe, nicht den Text. Mit `npm run dev` gibt es keinen Service Worker, geprüft wird am Build.

## Outcome

Wer in den Einstellungen Nachrichten für ein Gerät einschaltet, bekommt neue Fragen dort als Benachrichtigung von BudgetBuddy: „Roman hat dir 3 Fragen gestellt“. Ein Tipp öffnet „Fragen an dich“. ntfy ist aus dem Code entfernt.

- **Server:** `src/Server/Notifications.fs` (Versand, Abos, Schlüsselpaar), `src/Server/NotificationWorker.fs` (vorher `NtfyWorker.fs`, Takt je Nutzer und Gerät), `Validation.validateDeviceSubscription`, `src/Server/StaticFiles.fs` (`no-cache` für `sw.js` und `push-sw.js`), Paket `Lib.Net.Http.WebPush` 3.3.1.
- **Service Worker:** `src/Client/public/push-sw.js`, eingebunden über `workbox.importScripts` in `vite.config.js`.
- **Client:** `src/Client/PushDevice.fs` (Zustand aus Browser und Server, Ein- und Ausschalten, Nachziehen beim Start), Karte in `src/Client/Components/Settings/{Notifications,NotificationsView}.fs`, `State.NotificationTapped`.

### Belege

- Gate: `VERIFY: PASS`, Protokoll `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-fkbqw.gate.log`. Danach ist keine Datei im Worktree geändert.
- `npm run skizze:vergleich -- ledger-fkbqw`: Exit 0, keine Unterschiede bei neun Breiten (`/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-fkbqw.vergleich.log`). Er misst den Zustand „An“; dem Knopf nimmt `vergleich.mjs` die Klassen `disabled:` und `aria-disabled:`, wie bei infrastructure-hndrc. „Aus“, „Blockiert“ und „Verloren“ liegen in der Skizze in `<template>` und sind nur über die Screenshots verglichen.
- Paket geprüft auf .NET 10: sendet `Content-Encoding: aes128gcm` und `Authorization: vapid`, nimmt einen eigenen `HttpClient`, wartet mit `AutoRetryAfter = false` nach 429 nicht selbst. Der zweite Weg (`WebPush` 1.0.13) war nicht nötig.
- `NotificationTests.fs` entschlüsselt den Rumpf mit dem Schlüssel eines erfundenen Browsers und findet genau Satz und Ziel, auch von einer echten Buchung aus, und prüft die Unterschrift des VAPID-Ausweises.
- Browser: `scripts/nachrichten.test.mjs` mit dem gebauten Service Worker. Einen echten Klick auf eine Benachrichtigung kann Playwright nicht auslösen: Der Test stellt dem Worker `push` und `notificationclick` als Ereignisse zu, mit der wirklich gezeigten Benachrichtigung. `openWindow` verlangt einen echten Klick, dort hält der Test nur die Adresse fest. Er braucht das ganze Chromium (`channel: "chromium"`, wie es `playwright install chromium` mitbringt), die Headless-Shell verweigert Benachrichtigungen.
- Layout-Zustände `einstellungen` und `einstellungen-fehler` bei 412 und 1440 px und das Popover „Bank trennen?“ einzeln ohne Verletzung gemessen. Die Sweeps liefen nicht.
- Screenshots je Zustand (412 und 1440 px, erfundene Daten): `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-fkbqw-shots/` (13 Zustände).
- Kein Versand an einen echten Push-Dienst, weder in Tests noch von Hand. Der Netz-Wächter meldet `Notifications.liveSend` und einen `PushServiceClient` ohne eingespeisten Client. Die Hosts der Push-Dienste zählen dort nicht als Netzaufruf, weil sie in jedem erfundenen Abo stehen.
- Die Tests entstanden zusammen mit dem Code, nicht davor. Eine Gegenprobe mit Mutanten gab es nur in den Struktur- und Netz-Wächtern.
- `git grep -i ntfy` findet außerhalb von `.agentheim/` noch `CLAUDE.md` (Conductor) und die Skizze von `ledger-g47hp`.

### Offen: auf Romans Handy (nach dem Deploy, Kriterium [human-eye])

1. BB am Handy öffnen, Einstellungen, Karte „Nachrichten an Roman“, Schalter ein, die Frage des Browsers erlauben.
2. „Testnachricht senden“, BB schließen. Es kommt „Testnachricht von BudgetBuddy“.
3. Dasselbe mit ausgeschaltetem Tailscale: Dafür am PC „Lena“ wählen und Roman zu einer Buchung fragen, nach 5 bis 6 Minuten kommt „Lena hat dir eine Frage gestellt“.
4. Tailscale an, auf die Nachricht tippen: „Fragen an dich“ steht da, einmal mit offener und einmal mit geschlossener App.

### Entscheidungen, die Skizze und Task offenließen

1. **Der Schalter zeigt „an“ erst mit der Bestätigung des Servers.** Bis dahin steht „Wird eingeschaltet …“ darunter. Vorher sprang er sofort um.
2. **Kein Handler für `pushsubscriptionchange`.** Der Start der App vergleicht das gemerkte Abo (`bb-push` in `localStorage`) mit dem im Browser und meldet ein ersetztes nach. Hat der Browser das Abo ganz verworfen und steht die Erlaubnis noch, legt der Start ein neues an.
3. **„Abo verloren“** steht nur bei einem Gerät, das eingeschaltet war. Hat BB das Abo gelöscht (404, 410), meldet der Start es nicht von selbst neu an, der Nutzer schaltet wieder ein.
4. **Ausschalten beginnt im Browser.** Antwortet der Server nicht, ist das Gerät trotzdem aus, mit gelbem Satz. Das übrige Abo löscht BB beim nächsten Versuch, wenn der Push-Dienst 404 oder 410 meldet.
5. **Fälligkeit je Nutzer** über die Geräte, die gerade senden dürfen, damit alle im selben Takt benachrichtigt werden und ein abgelehntes Gerät das Bündeln der anderen nicht stört.
6. **Browser ohne Push:** Schalter gesperrt, „Dieser Browser kann keine Nachrichten empfangen.“ Edge benutzt einen anderen Push-Dienst als Chrome und bekommt eine Ablehnung mit Grund.
7. **`BB_PUBLIC_URL` gilt nur noch mit https**, weil sie als Absender an den Push-Dienst geht.
8. **Tipp, während „Fragen an dich“ schon offen ist:** BB liest die Fragen neu, außer mitten in einer Eingabe.
9. **Dringlichkeit „high“** für den Versand, sonst hält Android Nachrichten im Ruhezustand zurück.
10. **`design/skizzen/ledger-g47hp/vergleich.mjs` ist gelöscht**, die Karte dort gibt es nicht mehr. Die Skizze selbst bleibt.

### Für den Conductor

- **ADR-Nummer 0124 ist vorläufig.** Bei einer Umnummerierung auch `grep -rn "ADR 0124"` in Code, Tests, `compose.yaml`, `.env.example` und den Deltas. ADR 0123 bekommt `status: superseded` und `superseded_by: [0124]`.
- **CLAUDE.md:** Die Ausnahme zum ntfy-Thema entfällt ersatzlos. An den Client geht nur BBs öffentlicher Schlüssel; der private liegt verschlüsselt in `push_keys`, Endpoint und Abo-Schlüssel stehen nie im Log. Satz zur Rückfrage: auf Wunsch meldet BB neue Fragen über Web-Push auf jedem Gerät, das sie eingeschaltet hat (ADR 0124).
- **vision.md, context-map.md, factsheets-README:** Kanal ist Web-Push aus BB selbst, je Gerät eingeschaltet, ein Tipp öffnet BB. Heute nur für neue Fragen. Für weitere Anlässe (banking-import-r9tfx, Erinnerung vor Fristende) sind Abo, Schlüssel, Versand und Pausen da; das Ziel des Tipps ist in `Notifications.questionsTarget` heute fest.
- **Produktion:** Neue Tabellen `push_subscriptions` und `push_keys`. Eine lokale Datenbank kann noch eine unbenutzte Tabelle `user_notifications` haben.
- **Ein Lauf von `vite build` hing** unter Last (Load 48) nach dem Fable-Schritt ohne CPU-Verbrauch, von mir beendet und neu gestartet, danach nicht wieder aufgetreten.

### README-Deltas

- ledger: Block `README_DELTA` mit `--hand /Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-fkbqw.hand-ledger.md`, Exit 0. „Ganz nachlesen“: `EntryFlagChangedInBb` passt, `ValuationRecorded` passt.
- infrastructure: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-fkbqw.delta-infrastructure.iter-1.json` mit `--keep "AppSettingsView"`, Exit 0. Grund: Der Begriff stand im Bullet zum Thema nur als Beispiel, die andere Stelle beschreibt den Typ selbst und stimmt weiter.
- design-system: kein Delta, die Karte nutzt vorhandene Bausteine.

Kann-Sammlung: keine Einträge.

### Nachtrag ADR 0071

**Nachtrag 2026-12-23 (ledger-fkbqw, ADR 0124):** Der Nachtrag zu ledger-g47hp gilt nicht mehr, ntfy ist verworfen. Punkt 9 gilt wieder in der Form von ADR 0124: ein Web-Push-Kanal in `infrastructure` mit VAPID-Schlüsseln und Abos je Gerät in SQLite und einer Zusatzdatei im Service Worker. Der Text bleibt fest und nennt keine Beträge oder Bankdaten. Gemeldet werden heute nur neue Fragen. Den Verlust der Bankverbindung meldet BB weiterhin nicht, das baut banking-import-r9tfx auf diesem Kanal. Die iOS-Eignung ist kein Ziel mehr, Roman und Lena haben nur Android.
