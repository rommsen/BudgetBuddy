## ADRs scoped to this BC

<!-- adr-local:start -->
- **0109** — Der Remoting-Wächter ruft den Proxy aus dem Bündel über `src/Client/RemotingProbe.fs`, aktiv nur mit `window.__bbRemotingProbe === true`; eine neue Typform braucht dort einen Aufruf (nur Prosa) — 2026-12-05 — `../../decisions/0109-remoting-waechter-ruft-den-proxy-aus-dem-buendel.md`
- **0108** — Client-Bau mit vite-plugin-fable 0.6.1, Fable 5 und Feliz 3 ohne Installationsskripte; eigener UrlRouter statt React.router, Patch für Fable.SimpleJson im Bau — 2026-12-05 — `../../decisions/0108-client-bau-fable5-feliz3-ohne-installskripte.md`
- **0100** — DB-Testlisten laufen als eine Expecto-Gruppe parallel zum Rest, große DB-Aufzählungen auf eigener Datenbank, ein Wächter verlangt den Grund über jeder Markierung — 2026-11-20 — `../../decisions/0100-db-testlisten-als-expecto-gruppe.md`
- **0081** — Das Gate startet Expecto direkt über die Tests.dll mit JUnit-Bericht statt über dotnet test; USE_MEMORY_DB und TZ setzt der Aufruf selbst, ein Wächter hält sie fest — 2026-11-05 — `../../decisions/0081-gate-startet-expecto-direkt.md`
- **0057** — PWA übernimmt neuen Stand: registerType prompt, neu laden nur beim Öffnen, sonst Hinweis — 2026-10-24 — `../../decisions/0057-pwa-neuer-stand-register-type-prompt-und-neu-laden-nur-beim-oeffnen.md`
- **0034** — Backend-Port kommt aus ASPNETCORE_URLS statt aus einem Literal in app.Run, mechanisch abgesichert durch Wächter-Tests — 2026-09-19 — `../../decisions/0034-backend-port-ueber-aspnetcore-urls-statt-literal.md`
- **0033** — DB-Setup in [<Tests>]-Bindings nur in testCase-Closures, mechanisch durchgesetzt statt nur dokumentiert — 2026-09-19 — `../../decisions/0033-db-setup-nur-in-testcase-closures-mechanisch-durchgesetzt.md`
- **0030** — dotnet test erzwingt die In-Memory-DB über test.runsettings (VSTest ruft nie main auf) — 2026-09-12 — `../../decisions/0030-dotnet-test-erzwingt-in-memory-db-ueber-runsettings.md`
- **0010** — PWA installierbar, aber bewusst kein Offline-Daten-Cache — `/api` immer network-only — 2026-06-19 — `../../decisions/0010-pwa-installable-no-offline-data-cache.md`
- **0008** — SQLite: feste Versions-Pins (9.0.13) + frische Connection pro Operation (kein geteiltes Connection-Objekt) — 2026-06-18 — `../../decisions/0008-sqlite-per-operation-connection-and-version-pin.md`
- **0005** — Mobile Sheets ankern am Visual Viewport, Auswahl committet auf Click — 2026-06-12 — `../../decisions/0005-visual-viewport-sheets-click-commit.md`
<!-- adr-local:end -->

## Research touching this BC

<!-- research-local:start -->
<!-- research-local:end -->

## Concepts (opt-in synthesis pages)

<!-- concepts:start -->
<!-- concepts:end -->


## Pointers

- BC README (ubiquitous language, invariants): `README.md`
- Task board (tasks by status) for this BC: `../../../board/infrastructure/INDEX.md`
