// Zusatzdatei des Service Workers (ledger-fkbqw, ADR 0124): zeigt eine Nachricht von BB und öffnet beim Tipp die Seite dazu.
// `sw.js` erzeugt Workbox und lädt diese Datei per importScripts (vite.config.js). Hier steht kein fetch-Listener: Netz und
// Cache gehören allein Workbox (ADR 0010, ADR 0057). Ersetzt der Browser das Abo, zieht der nächste Start der App es nach
// (src/Client/PushDevice.fs).
(() => {
  const DEFAULT_TARGET = "#/fragen";
  // Alle Nachrichten teilen eine Kennung: Eine neuere ersetzt die ältere.
  const NOTIFICATION_TAG = "bb-fragen";
  // Gleich lautend in src/Client/Pwa.fs.
  const openPageMessage = "bb-open-page";
  // So lange wartet der Worker auf die Bestätigung der offenen App.
  const CONFIRM_MS = 1500;

  const contentOf = (event) => {
    try {
      return event.data?.json() ?? {};
    } catch {
      return {};
    }
  };

  self.addEventListener("push", (event) => {
    const { sentence, target } = contentOf(event);
    // Ohne sichtbare Nachricht entzieht der Browser irgendwann die Erlaubnis, deshalb auch bei leerem Inhalt ein Satz.
    event.waitUntil(
      self.registration.showNotification(sentence || "Neue Nachricht von BudgetBuddy", {
        icon: "/icons/icon-192.png",
        tag: NOTIFICATION_TAG,
        // Auch die ersetzende Nachricht meldet sich mit Ton.
        renotify: true,
        data: { target: target || DEFAULT_TARGET },
      })
    );
  });

  /// Bittet die offene App um die Seite. `true`, wenn sie bestätigt.
  const askApp = (client, target) =>
    new Promise((resolve) => {
      const channel = new MessageChannel();
      channel.port1.onmessage = () => resolve(true);
      setTimeout(() => resolve(false), CONFIRM_MS);
      client.postMessage({ type: openPageMessage, target }, [channel.port2]);
    });

  /// Offene App nach vorn holen und um die Seite bitten, ohne Bestätigung ihr Fenster selbst dorthin schicken, ohne offene
  /// App ein Fenster öffnen.
  const openPage = async (target) => {
    // Nur Seiten von BB. Ein Hash allein zeigte auf den Worker statt auf die App.
    const url = `/${target.startsWith("#/") ? target : DEFAULT_TARGET}`;
    const [app] = await self.clients.matchAll({ type: "window", includeUncontrolled: true });
    if (app) {
      await app.focus().catch(() => {});
      if (await askApp(app, url.slice(1))) return;
      if (await app.navigate(url).catch(() => null)) return;
    }
    await self.clients.openWindow(url);
  };

  self.addEventListener("notificationclick", (event) => {
    event.notification.close();
    event.waitUntil(openPage(event.notification.data?.target ?? DEFAULT_TARGET));
  });
})();
