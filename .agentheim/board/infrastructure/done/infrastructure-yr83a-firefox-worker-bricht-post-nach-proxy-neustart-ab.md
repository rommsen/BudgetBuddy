---
id: infrastructure-yr83a
title: "Firefox-Worker bricht nach Proxy-Neustart POST-Anfragen ab, nur Abmelden hilft"
status: done
type: bug
context: infrastructure
created: 2026-12-11
completed:
depends_on: []
blocks: []
tags: [netzwerk, firefox, tailscale, service-worker, pwa]
related_adrs: [0010, 0057]
related_research: []
prior_art: [infrastructure-g4wy8, infrastructure-y6atr, infrastructure-bnbdc]
---

## Why
Der Fall aus infrastructure-g4wy8 (Spike Verbindungsabbrüche) ist nach einem Deploy zurück. Laut Spike ist das der
Anlass für einen eigenen Bug mit Abhilfe in der Worker-Konfiguration. Roman sah im Kassenbuch und auf der Budget-Seite
wiederholt „… konnte nicht geladen werden“, bis er den Worker in Firefox von Hand abmeldete. Das darf nach einem
Deploy nicht nötig sein.

## Befund 2026-12-11 (Produktion, Logs vom Conductor gelesen)
- Der Deploy um 14:55 (budgeting-m4r3z) hat `tailscale_budgetbuddy` neu erstellt (StartedAt 13:55:15Z).
- Danach meldete der Proxy in Wellen `GOAWAY` und `context canceled`: 13:59Z (45 / 91), 14:04Z (65 / 91), 15:37Z
  (156 / 283). Die letzte Welle kam 1 h 40 min nach dem Neustart, ohne neuen Neustart.
- Die App sah bei POST `Unexpected end of request content` (Fehler 500) quer über alle Bereiche: `getLedgerEntriesPage`,
  `getSyncHistory`, `getBudgetMonth`, `syncBudgetMonth`, `YnabApi/getCategories`. Alle GET-Anfragen in derselben Zeit
  endeten mit 200. Der Server hatte keinen eigenen Fehler.
- 15:37Z: 120 Anfragen, 16 mit 500, Mittel 501 ms. Nach dem Abmelden des Workers in Firefox (`about:serviceworkers`,
  „Abmelden“, neu laden): 15:39Z bis 15:40Z 111 Anfragen, alle 200, kein GOAWAY, Mittel 227 bis 283 ms.
- Der abgemeldete Worker war erst seit dem 2026-12-05 registriert (Abmelden im Spike). Die Vermutung des Spikes, ein
  Worker altere erst nach Wochen in diesen Zustand, trägt damit nicht.
- Schon nach dem Deploy um 12:13 gab es um 11:26Z vier abgebrochene POST bei `syncBudgetMonth`. Das Proxy-Log dazu ist
  mit dem Neustart um 13:55Z verloren.

## Ursache (Hypothese, Verfeinerung 2026-12-11)
Der erzeugte Worker (`dist/public/sw.js`, Workbox `generateSW`) hat einen `fetch`-Handler. Firefox schickt deshalb jede
Anfrage im Scope `/` durch ihn, auch `POST /api/`. Workbox hat für `/api/` keine Route, ruft kein `respondWith` auf, und
Firefox schickt die Anfrage selbst ans Netz („network fallback“). Auf diesem Weg hat Firefox bekannte Fehler mit dem
Anfragerumpf (Bugzilla 1383518, 1320796, 1134372, 1329911: Rumpf beim Fallback ausgetauscht oder geklont, erneutes Senden
scheitert). Bricht die HTTP/2-Verbindung beim Proxy-Neustart weg, muss Firefox den POST erneut senden, und der Rumpf
kommt unvollständig an. Das passt zu `Unexpected end of request content` nur bei POST. Nicht erklärt: warum der Zustand
1 h 40 min anhielt und warum ein frisch registrierter Worker fehlerfrei lief.

`/api/` am Worker vorbeizuschicken geht in Firefox nicht: die Static-Routing-API (`addRoutes`) gibt es nur in Chrome
(Firefox Bug 1855580 offen).

## What
Der Worker beantwortet Anfragen an `/api/` selbst mit einem reinen Netzabruf (Workbox-Strategie `NetworkOnly`, also
`respondWith(fetch(request))`), statt sie an Firefox zurückzugeben. Damit entfällt der Fallback-Weg. Nichts wird gecacht,
Shell-Precache, `offline.html` und das Update-Verfahren aus ADR 0057 bleiben unverändert.

Entscheidung Roman (2026-12-11): mit diesem Weg (Option C) starten. Scheitert die Gegenprobe nach dem Deploy, folgt Option B
als eigene Task: Worker ohne `fetch`-Handler, `Cache-Control: immutable` für `/assets/*` und eine Versionsprüfung gegen den
Server als Ersatz für ADR 0057 (ohne Precache merkt ein lange offener Tab einen neuen Stand sonst nicht, und ein geänderter
Remoting-Vertrag bricht zur Laufzeit).

## Acceptance criteria
- [ ] `vite.config.js`: `workbox.runtimeCaching` hat für Anfragen, deren Pfad mit `/api/` beginnt, je einen Eintrag mit
      `handler: 'NetworkOnly'` für `POST` und für `GET` (Workbox-Routen gelten sonst nur für GET). Kein Eintrag mit
      Cache-Strategie, kein `cacheName` für `/api/`. Der Kommentar über `runtimeCaching` nennt den Grund (Firefox-Fallback,
      diese Task).
- [ ] Regressionstest in `scripts/pwa-update.test.mjs` oder einer eigenen Datei unter `scripts/`, rot vor der Änderung:
      der gebaute `sw.js` registriert für `/api/` eine Route mit `NetworkOnly` für `POST` und eine für `GET`, und er enthält
      keine Cache-Strategie (`CacheFirst`, `StaleWhileRevalidate`, `NetworkFirst`) für `/api/`.
- [ ] Browser-Test (`[fable]` oder passende Kennung, Chromium reicht) gegen den gebauten Stand mit installiertem Worker:
      ein Remoting-Aufruf per POST an `/api/` kommt vollständig beim Server an, die Antwort stammt aus dem Worker
      (`response.fromServiceWorker()` ist `true`), und kein Eintrag landet in einem Cache (`caches.keys()` enthält nur den
      Precache). Steht der Server nicht, endet der Aufruf mit Netzfehler (Status 0), damit das Retry aus infrastructure-y6atr
      weiter greift.
- [ ] Nachtrag in ADR 0010 Punkt 2: `/api/*` hat eine `NetworkOnly`-Route ohne Cache, Grund Firefox-Fallback, Verweis auf
      diese Task. Die Regel „keine API-Antwort im Cache“ bleibt.
- [ ] Gegenprobe nach dem Deploy (Conductor mit Roman, nicht im Worker): Firefox mit dem neuen Worker offen, Proxy
      `tailscale_budgetbuddy` neu starten, Kassenbuch und Budget öffnen und eine Weile nutzen. Proxy-Log ohne `GOAWAY`,
      App-Log ohne `Unexpected end of request content`. [human-eye]
- [ ] Ein Deploy mit offener Seite in Firefox führt zu keiner Meldung „… konnte nicht geladen werden“. [human-eye]

## Notes
- Prior art: infrastructure-g4wy8 (Spike, Ursache Proxy-Neustart plus Firefox-Worker, Gegenproben vom 2026-12-04),
  infrastructure-y6atr (Retry bei Status 0), infrastructure-bnbdc (Worker übernimmt neuen Stand, ADR 0057).
- `compose.yaml` bleibt unverändert. Chrome (Handy, Galaxy S25 Ultra) geht nach der Änderung ebenfalls über die
  `NetworkOnly`-Route; der Browser-Test deckt das ab.
- Der neue Worker kommt über das Update-Verfahren aus ADR 0057 an. Für die Gegenprobe in Firefox vorher prüfen, dass
  `about:serviceworkers` den neuen Stand zeigt.
- Bis zum Deploy: nach einem Deploy in Firefox `about:serviceworkers`, BudgetBuddy „Abmelden“, neu laden.
- Quellen der Recherche: Bugzilla 1383518, 1320796, 1134372, 1329911, 1855580; Chrome-Blog „Revisiting Chrome's
  installability criteria“ (Installation über das Menü ohne `fetch`-Handler seit Chrome 108, für Option B).

## Outcome

Der Worker beantwortet Anfragen an `/api/` jetzt selbst mit einem reinen Netzabruf (Workbox `NetworkOnly`), statt sie an den Browser zurückzugeben. Damit entfällt in Firefox der Fallback-Weg, auf dem POST-Rümpfe nach einem Proxy-Neustart unvollständig ankamen. Nichts wird gecacht; Shell-Precache, `offline.html` und das Update-Verfahren aus ADR 0057 sind unverändert.

- `vite.config.js`: `workbox.runtimeCaching` hat zwei Einträge, `urlPattern: ({ url }) => url.pathname.startsWith('/api/')` mit `handler: 'NetworkOnly'`, einmal `method: 'POST'`, einmal `method: 'GET'`. Kein `cacheName`, keine Cache-Strategie. Der Kommentar über `runtimeCaching` nennt den Grund (Firefox-Fallback, diese Task); der Kopfkommentar über `VitePWA` ist angepasst. Im gebauten `sw.js` steht `registerRoute(({url:e})=>e.pathname.startsWith("/api/"),new e.NetworkOnly,"POST")` und dasselbe mit `"GET"`.
- `scripts/pwa-update.test.mjs` (ohne Browser, zwei neue Tests): der gebaute `sw.js` registriert für `/api/` genau die Routen `NetworkOnly POST` und `NetworkOnly GET`, keine davon mit `cacheName`, und enthält keine Cache-Strategie (`CacheFirst`, `StaleWhileRevalidate`, `NetworkFirst`, `CacheOnly`). Die statischen Tests stehen hier, weil der Gate jeden Test in einer Datei mit Browser nach einer Kennung fragt.
- `scripts/pwa-api-route.test.mjs` (neu, `[fable]`, Chromium): ein eigener Node-Server liefert den Build samt `sw.js` und beantwortet `/api/` (Playwright fängt Anfragen eines Workers nicht ab, `page.route` geht hier nicht). Von `/offline.html` aus wird der Worker installiert, bis er die Seite steuert. Ein XHR-POST wie Fable.Remoting mit 200 KB JSON-Rumpf kommt byte-gleich beim Server an, die Antwort hat `fromServiceWorker() === true`, `caches.keys()` enthält nur den Precache und keinen `/api/`-Eintrag. Ein POST, bei dem der Server die Verbindung abbricht, endet mit Status 0 (Retry aus infrastructure-y6atr greift weiter).
- Rot vor der Änderung (Build ohne Routen): `sw.js registriert für /api/ …` mit „gefundene /api/-Routen: []“, `[fable] POST an /api/ …` mit „die Antwort muss aus dem Worker stammen (respondWith)“ (`false !== true`). Nach der Änderung beide grün. `sw.js enthält keine Cache-Strategie` ist ein Wächter für das Kriterium und war schon vorher grün.
- `./verify.sh`: `VERIFY: PASS` (dotnet 7024 grün, node 463 grün). `npm run check:readme-delta -- --bc infrastructure` mit dem Delta: Exit 0, „Ganz nachlesen: keine Einträge“.

### ADR-Nachtrag 0010 (vom Conductor auf `main` einzufügen)

In `.agentheim/knowledge/decisions/0010-pwa-installable-no-offline-data-cache.md` in `## Decision` Punkt 2 direkt nach dem bestehenden Absatz (nach „… niemals die Shell/Offline-Seite serviert bekommt.“) einfügen:

```
   **Nachtrag 2026-12-11 (infrastructure-yr83a):** `runtimeCaching` ist nicht mehr leer.
   Es enthält für Anfragen, deren Pfad mit `/api/` beginnt, je eine Route
   `handler: 'NetworkOnly'` für `POST` und für `GET`, ohne `cacheName`. Der Worker
   beantwortet `/api/` damit selbst per `respondWith(fetch(request))`. Grund: ohne eigene
   Route ruft der Worker kein `respondWith` auf, und Firefox schickt die Anfrage selbst ans
   Netz („network fallback“). Auf diesem Weg kamen POST-Rümpfe nach einem Proxy-Neustart
   unvollständig an („Unexpected end of request content“, Bugzilla 1383518, 1320796,
   1134372, 1329911). `/api/` am Worker vorbeizuschicken (Static-Routing-API `addRoutes`)
   geht in Firefox nicht (Bug 1855580). Die Regel „keine API-Antwort im Cache“ bleibt:
   `NetworkOnly` legt nichts im Cache ab, und keine Route mit Cache-Strategie darf auf
   `/api/*` zeigen.
```

Optional zusätzlich in `## Consequences` unter „Folge-Verpflichtung“ den Satz „Insbesondere darf **keine** Workbox-`runtimeCaching`-Route auf `/api/*` zeigen.“ ersetzen durch „Insbesondere darf **keine** Workbox-`runtimeCaching`-Route mit Cache-Strategie auf `/api/*` zeigen (die `NetworkOnly`-Routen aus infrastructure-yr83a cachen nichts).“

### Offen für Conductor und Roman ([human-eye])

- Gegenprobe nach dem Deploy: Firefox mit dem neuen Worker offen (vorher in `about:serviceworkers` den neuen Stand prüfen), Proxy `tailscale_budgetbuddy` neu starten, Kassenbuch und Budget öffnen und eine Weile nutzen. Proxy-Log ohne `GOAWAY`, App-Log ohne `Unexpected end of request content`.
- Ein Deploy mit offener Seite in Firefox führt zu keiner Meldung „… konnte nicht geladen werden“.
- Den Rumpf-Verlust in Firefox kann kein Wächter nachstellen; der Browser-Test belegt nur den neuen Weg (Antwort aus dem Worker, Rumpf vollständig, kein Cache, Status 0 bei Abbruch) in Chromium. Scheitert die Gegenprobe, folgt laut Task Option B als eigene Task.

Vom Conductor auf main angewendet: Nachtrag in ADR 0010 Punkt 2 und der Satz unter „Folge-Verpflichtung“ (Hinweis des Verifiers).
