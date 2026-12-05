---
id: infrastructure-g4wy8
title: "Spike: Warum brechen Anfragen zwischen Browser und Tailscale-Proxy mit Http error (0) ab?"
status: done
type: spike
context: infrastructure
created: 2026-10-31
completed: 2026-12-05
depends_on: []
blocks: []
tags: [laufend, netzwerk, firefox, tailscale, service-worker, pwa]
related_adrs: [0010, 0057]
related_research: []
prior_art: [infrastructure-y6atr, infrastructure-awstw, infrastructure-bnbdc]
---

## Why

Das Retry fängt die Abbrüche ab, beseitigt sie aber nicht. Roman sieht sie 2026-10-31 ständig, in Import und Kassenbuch. Der erste Befund stammt vom 2026-10-24.

Stop-Loss: Ist die Abhilfe während des Spikes schon bekannt und billig, wird sie festgehalten und der Spike endet.

## What

Die Ursache bestimmen und entweder die Abhilfe als Task anlegen oder begründet festhalten, dass das Retry reicht.

Befunde bisher:

- Die App läuft stabil und antwortet mit 200. `tailscale_budgetbuddy` protokolliert zu den Reloads `http2: received GOAWAY` und `http: proxy error: context canceled`. Der GOAWAY kommt am HTTP/2-Server des Proxys an, also von der Client-Seite.
- infrastructure-y6atr: Mit Cmd+Shift+R (am Service Worker vorbei) ging es. Das ist die stärkste Spur. Der Worker läuft im Modus `prompt` (`vite.config.js`, `src/Client/Pwa.fs`, ADR 0057).
- Roman, 2026-10-31: Nach Cmd+Shift+R laden im Import Konten und Kategorien wieder. Das bestätigt die Spur Service Worker, ist aber eine einzelne Beobachtung. Ein Vergleich über mehrere Reloads steht noch aus.
- Roman, 2026-10-31: Kurz nach den harten Reloads kam der Fehler gar nicht mehr.
- **Stärkste Hypothese, nicht bewiesen:** Nach einem Deploy findet die Seite beim Laden einen neuen Worker. `onNeedRefresh` setzt `UpdateWaiting`, `Pwa.decide` antwortet ohne laufende Eingabe mit `ReloadNow`, und das Neuladen bricht die gerade laufenden Anfragen ab (Status 0, `context canceled`). Sobald der neue Worker aktiv ist, endet das. Bis dahin liefert der alte Worker außerdem das alte Client-Bundle aus dem Precache. Ein alter Client gegen den neuen Server könnte `getSettings` nicht lesen (seit 504cb2e `AppSettingsView`), dann blieben Kategorien und Konten leer, das Kassenbuch mit `getBudgetAccounts` aber nicht. Gegenprobe: beim nächsten Deploy Network-Log und Tailscale-Log mitlaufen lassen. Abhilfe wäre dann, das Neuladen nicht während laufender Abfragen auszulösen.
- Der Befund vom 2026-10-24 entstand nach einem Deploy. Zu klären ist, ob ein wartender Worker oder ein Neuladen durch `updateSW` laufende Anfragen abbricht.
- Firefox-Konsole: "Lokaler Netzwerkzugriff erkannt" je Anfrage, `auto_allow`. Ein Zusammenhang ist nicht belegt.
- `tailscale_budgetbuddy` läuft als `latest` (1.102.3), die meisten anderen Tailscale-Container auf 1.104.1.
- **Wiederkehr 2026-12-04** nach dem Deploy um 16:53 (Container neu erstellt). Abbrüche von 16:57 bis 17:16, danach nicht mehr nachstellbar, weder in Firefox noch in Chrome. Zahlen aus den Docker-Logs:
  - App: alle GET-Anfragen 200. Rund ein Drittel der POST-Anfragen 500 mit `BadHttpRequestException: Unexpected end of request content` (Rumpf unvollständig, Client hat abgebrochen). Kein fachlicher Fehler.
  - Proxy: rund 1100 Mal `received GOAWAY` plus `context canceled`, etwa eine je Anfrage, in Schüben je Reload. Dazu `TLS handshake error ... EOF` und `CreateEndpoint error ... connection was refused` (Netstack weist Verbindungen ab, zu viele gleichzeitige Verbindungsversuche eines Clients). Alles vom MacBook (100.90.91.122). Go protokolliert `received GOAWAY` laut nur bei Fehlercode ungleich NO_ERROR: der Browser kündigt die Verbindungen.
  - Gegenprobe vom Mac während der Störung (17:13 bis 17:15): curl mit 60 parallelen Anfragen über getrennte Verbindungen und gebündelt über eine HTTP/2-Verbindung, alle 200. Ein frisch gesteuertes Chrome (DevTools-MCP) lud ohne Fehler, allerdings mit altem Bundle aus seinem eigenen Precache.
  - Andere Tailscale-Container auf dem Host (souls, paperless, dashboard, bb-bot): 0 GOAWAY in 48 h.
  - Der Weg zum Mac wechselte dreimal kurz von LAN (192.168.178.132) auf WAN (92.252.95.74) und nach etwa einer Minute zurück (17:01, 17:07, 17:15). Ein Zusammenhang ist nicht belegt, der erste Schub um 16:57 lag ohne Wechsel.
  - Gegen die Hypothese Service Worker: die Abbrüche trafen über rund 20 Minuten praktisch jede Anfrage über viele Reloads, das neue Bundle wurde schon um 16:57 geladen. Ein einmaliges Neuladen durch `updateSW` erklärt das nicht. Das Muster (viele kurz aufgebaute und vom Client gekündigte Verbindungen, nur in den ersten etwa 20 Minuten nach dem Neuerstellen des Tailscale-Containers) zeigt eher auf das Zusammenspiel von Browser und frisch gestartetem Proxy.

## Acceptance criteria

- [x] Gegenproben sind im Outcome festgehalten: Firefox normal, Firefox mit Cmd+Shift+R, Firefox mit deregistriertem Service Worker, ein zweiter Browser. (Statt Cmd+Shift+R das private Fenster, das ebenfalls am Service Worker vorbeigeht.)
- [x] Das Outcome nennt die Ursache mit Beleg oder die verworfenen Kandidaten samt Beleg.
- [x] Bei gefundener Ursache liegt ein Task mit der Abhilfe vor, oder das Outcome begründet, warum das Retry reicht.

## Notes

Liegt im Backlog, weil die Gegenproben Roman im echten Browser und Zugriff auf die Produktion brauchen. Ein Worker im Worktree kann das nicht.

Ruht seit 2026-11-01: Roman hat den Fehler seit den harten Reloads nicht mehr gesehen. Der Spike wird erst wieder aufgenommen, wenn er zurückkehrt, und das Retry bleibt stehen. Kommt er zurück, zuerst die Gegenprobe beim nächsten Deploy.

**Gegenproben 2026-12-04 ab 17:24**, jeweils nach `docker restart tailscale_budgetbuddy` ohne Deploy (Proxy 1.102.3, gleiches Bundle):

| Firefox am Mac | Ergebnis |
|---|---|
| normal, alter Service Worker | sofort wieder GOAWAY-Schübe, 16 abgebrochene POSTs bei 262 Anfragen |
| privates Fenster | fehlerfrei, spürbar schneller |
| Chrome | fehlerfrei |
| normal, Worker über `about:serviceworkers` abgemeldet, dann Proxy-Neustart | fehlerfrei (17:28) |
| normal, frisch registrierter Worker (`clientsClaim`), dann Proxy-Neustart | fehlerfrei, 82 Anfragen ohne GOAWAY (18:05) |

Schluss daraus: Auslöser ist der Neustart des Tailscale-Proxys, nicht das neue Bundle und nicht das Update des Workers (die Hypothese oben ist damit widerlegt). Betroffen war nur der alte, lang laufende Worker im normalen Firefox-Profil; ein frisch registrierter Worker übersteht den Neustart. Warum der alte Worker die Verbindungen mit Fehler kündigt, ist offen. Je eine Beobachtung pro Zeile, also kein Beweis. Prüfstein ist der nächste Deploy: treten die Abbrüche mit dem heute registrierten Worker wieder auf, altert jeder Worker in diesen Zustand, und die Abhilfe gehört in die Worker-Konfiguration oder den Update-Ablauf (`src/Client/Pwa.fs`). Die Version 1.104.1 ist als Ursache nicht nötig und bleibt ungetestet.

Das Zeitfenster ist kurz (2026-12-04: rund 20 Minuten ab Deploy). Die Gegenproben deshalb direkt nach dem nächsten Deploy machen, in dieser Reihenfolge: Firefox normal, Firefox privat, Firefox mit abgemeldetem Service Worker (`about:serviceworkers`), Chrome. Parallel `docker logs -f tailscale_budgetbuddy` auf docker-host mitlesen. Billiger Kandidat vorab: `tailscale_budgetbuddy` auf `tailscale/tailscale:v1.104.1` festlegen wie die anderen Container; tritt es danach nicht mehr auf, ist das der Beleg.

Offen für diese Gegenprobe: `checkForUpdate` läuft nicht nur beim Laden, sondern höchstens alle fünf Minuten beim Wechsel in den Vordergrund. Ein Neuladen kann also auch mitten in der Nutzung kommen. Es erklärt außerdem nur einen kurzen Abbruch, denn die abgebrochene Seite ist danach weg. Dass Konten und Kategorien dauerhaft leer blieben, bis Roman hart neu lud, braucht eine zweite Erklärung, etwa das alte Bundle aus dem Precache.

## Outcome

**Ursache (belegt durch die Gegenproben vom 2026-12-04, Tabelle unter „Befunde bisher“):** Ein Neustart des Tailscale-Proxys (bei jedem Deploy, weil `compose up -d` `tailscale_budgetbuddy` neu erstellt) lässt einen alten, lang laufenden Service Worker in Firefox die HTTP/2-Verbindungen mit Fehlercode kündigen. Der Proxy meldet dann `received GOAWAY` und `context canceled`, die App bei POST `Unexpected end of request content`, der Browser Status 0. Privates Fenster, Chrome und ein frisch registrierter Worker liefen beim selben Neustart fehlerfrei. Warum der alte Worker in diesen Zustand kam, ist nicht geklärt.

**Verworfen:**
- Neuladen durch das Worker-Update (`updateSW`): Ein Proxy-Neustart ohne Deploy und ohne neuen Worker löste die Abbrüche aus.
- Altes Bundle aus dem Precache: Das neue Bundle war um 16:57 geladen, die Abbrüche liefen bis 17:16 weiter.
- Server: alle GET-Anfragen 200, kein fachlicher Fehler, nur abgebrochene Rümpfe.
- Tailscale 1.102.3 gegenüber 1.104.1: für die Erklärung nicht nötig, nicht getestet, `compose.yaml` bleibt unverändert.

**Warum das Retry reicht:** Nach dem Abmelden des alten Workers gab es beim Proxy-Neustart um 18:05 und nach dem Deploy vom 2026-12-05 03:16 keinen GOAWAY und keine abgebrochene Anfrage (126 API-Anfragen). Das Retry aus infrastructure-y6atr bleibt für einzelne Abbrüche. Hilfe im Einzelfall: `about:serviceworkers`, BudgetBuddy „Abmelden“, neu laden.

**Offen:** Ob jeder Worker nach Wochen in diesen Zustand altert, zeigt erst die Zeit. Kommen die Abbrüche nach einem Deploy zurück, wird ein neuer Bug mit Verweis auf diesen Spike angelegt, Abhilfe dann in der Worker-Konfiguration (`vite.config.js`) oder in `src/Client/Pwa.fs`.
