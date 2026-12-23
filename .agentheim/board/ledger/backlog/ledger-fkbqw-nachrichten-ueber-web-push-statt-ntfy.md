---
id: ledger-fkbqw
title: "Nachrichten bei neuen Fragen über Web-Push statt ntfy"
status: backlog
type: feature
context: ledger
created: 2026-12-23
completed:
depends_on: []
blocks: [banking-import-r9tfx]
tags: [backend, frontend, multi-user, pwa, web-push, benachrichtigung, secrets]
related_adrs: [0010, 0057, 0071, 0121, 0122, 0123]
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
Freigabe des Umbaus: Roman, 2026-12-23. Skizze: `design/skizzen/ledger-fkbqw/` (`einstellungen`, mit Umschalter für die Zustände), Freigabe steht aus. Erst danach nach `todo/`.

**Beim Integrieren (Conductor):** Ausnahme für das ntfy-Thema und der Satz zur Rückfrage in `CLAUDE.md`; `vision.md` (Zeilen 5, 180, 218), `context-map.md` und factsheets-README („Erinnerung per ntfy“) auf den neuen Kanal; `banking-import-r9tfx` auf diese Task umhängen; Punkte `w23-g47hp-*` in der Prüfliste ersetzen.

**Grenzen:** Empfang ohne Tailscale ist in Souls recherchiert (`web-push-tailscale-reachability-2026-06-01`), für BB auf dem Gerät noch nicht belegt. Zum Öffnen braucht das Handy Tailscale. Roman und Lena haben nur Android (Roman, 2026-12-23), für das iPhone baut BB nichts. Der Push-Dienst sieht Zeitpunkt und Größe, nicht den Text. Mit `npm run dev` gibt es keinen Service Worker, geprüft wird am Build.
