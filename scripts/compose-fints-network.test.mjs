// scripts/compose-fints-network.test.mjs
//
// Wächter für infrastructure-kdrft (ADR 0102 Punkt 2 und 5): Der FinTS-Sidecar
// `budgetbuddy-fints` hängt nur im Netz `fints`, nie im Standardnetz, das der
// Proxy `bb-bot` mitbenutzt, und veröffentlicht keinen Port. Die Produktnummer
// `FINTS_PRODUCT_ID` geht nur an den Sidecar, `FINTS_SIDECAR_URL` nur an die App.
// Außer am Sidecar gibt es weder `env_file` noch einen Wert mit `$FINTS_PRODUCT_ID`,
// und das Netz `fints` trägt kein `name:` oder `external:` (sonst wäre es ein Alias
// auf ein fremdes Netz). Das prüft kein Laufzeittest, weil der Gate keinen
// Compose-Stack startet; deshalb ein Strukturtest über `compose.yaml` mit
// Gegenbeweis (Test-Doktrin Punkt 7). Es gibt keine YAML-Bibliothek im Repo; der
// eigene Leser schlägt deshalb im Zweifel Alarm: eine Zeile unter `ports`,
// `environment`, `networks` oder `env_file`, die er nicht einordnen kann, ist ein
// Verstoß.
//
//   node --test scripts/compose-fints-network.test.mjs
//
// Braucht weder Docker noch einen Browser.

import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const here = path.dirname(fileURLToPath(import.meta.url));

const SIDECAR = "budgetbuddy-fints";
const APP = "budgetbuddy-app";

const NAME = /^[A-Za-z0-9._-]+$/;
const ENV_NAME = /^[A-Za-z_][A-Za-z0-9_]*$/;
// Schlüssel, deren Inhalt der Wächter prüft. Was darunter steht und nicht in die
// erwartete Form passt, ist ein Verstoß (im Zweifel Alarm), kein Überspringen.
const WATCHED = new Set(["ports", "environment", "networks", "env_file", "network_mode"]);

const unquote = (s) => s.trim().replace(/^["']|["']$/g, "");
const flowItems = (v) =>
  v
    .replace(/^\[|\]$/g, "")
    .split(",")
    .map(unquote)
    .filter((s) => s !== "");

/// Liest eine Compose-Datei so weit, wie der Wächter es braucht: die Dienste aus
/// `services:` und das Netz `fints` aus `networks:` auf oberster Ebene. Kennt die
/// Formen, die Compose erlaubt (Listen mit `- `, auch ohne Einrückung unter dem
/// Schlüssel, Listen in eckigen Klammern, `environment` als Liste oder Abbildung,
/// Netze mit Optionen). Jede Zeile in einem geprüften Schlüssel, die nicht in diese
/// Formen passt, landet in `unknown` und gilt als Verstoß.
/// Ergebnis: { services, topNetworks, unknown, owner } mit je Dienst
/// { networks, networkMode, ports, env, envFile, keys }.
export function parseCompose(text) {
  const raw = text.split(/\r?\n/);
  const lines = raw.map((l) => (/^\s*#/.test(l) ? "" : l.replace(/\s+#.*$/, "").replace(/\s+$/, "")));
  const indent = (l) => l.length - l.trimStart().length;
  const services = {};
  const topNetworks = {};
  const unknown = [];
  const owner = new Array(lines.length).fill(null); // Dienst je Zeile
  const flag = (i) => unknown.push(`Zeile ${i + 1}: ${lines[i].trim()}`);

  let section = null;
  // Zustand im Block services
  let svcIndent = null;
  let svcName = null;
  let svc = null;
  let keyIndent = null;
  let key = null;
  let childIndent = null;
  let lastChildIsMap = false;
  // Zustand im Block networks
  let netIndent = null;
  let net = null;
  let optIndent = null;

  const addKeyValue = (i, k, value) => {
    const v = value.trim();
    if (k === "network_mode") svc.networkMode = unquote(v);
    else if (k === "env_file") svc.envFile = true;
    else if (k === "ports") {
      if (v !== "" && v.replace(/\s/g, "") !== "[]") svc.ports.push(v);
    } else if (k === "networks" || k === "environment") {
      if (v === "") return;
      if (!(v.startsWith("[") && v.endsWith("]"))) return flag(i);
      for (const item of flowItems(v)) addItem(i, k, item, false);
    }
  };

  const addItem = (i, k, item, isMapEntry) => {
    if (k === "networks") {
      const name = isMapEntry ? item.replace(/:.*$/, "").trim() : item;
      if (!NAME.test(name)) return flag(i);
      svc.networks.push(name);
    } else if (k === "environment") {
      const name = unquote(item).replace(isMapEntry ? /:.*$/ : /=.*$/, "").trim();
      if (!ENV_NAME.test(name)) return flag(i);
      svc.env.push(name);
    }
  };

  const addChild = (i, ind, body) => {
    if (!WATCHED.has(key)) return; // Inhalt anderer Schlüssel prüft der Wächter nicht
    if (key === "ports") return void svc.ports.push(body);
    if (key === "env_file") return;
    if (key === "network_mode") return flag(i);
    if (childIndent === null) childIndent = ind;
    if (ind > childIndent && key === "networks" && lastChildIsMap) return; // Optionen eines Netzes
    if (ind !== childIndent) return flag(i);
    if (body.startsWith("- ")) {
      lastChildIsMap = false;
      return addItem(i, key, unquote(body.slice(2)), false);
    }
    const m = body.match(/^("?[A-Za-z0-9._-]+"?):(\s.*)?$/);
    if (!m) return flag(i);
    lastChildIsMap = true;
    if (key === "networks") {
      const v = (m[2] ?? "").trim();
      if (v !== "" && v !== "{}" && v !== "null" && v !== "~") return flag(i);
    }
    addItem(i, key, body, true);
  };

  lines.forEach((line, i) => {
    if (line.trim() === "") return;
    const ind = indent(line);
    const body = line.trim();

    if (ind === 0) {
      const m = body.match(/^([A-Za-z0-9._-]+):(\s.*)?$/);
      if (!m) return flag(i);
      section = m[1];
      if (section === "networks" && (m[2] ?? "").trim() !== "") topNetworks.__inline = m[2].trim();
      return;
    }

    if (section === "services") {
      if (svcIndent === null) svcIndent = ind;
      if (ind < svcIndent) return flag(i);
      if (ind === svcIndent) {
        const m = body.match(/^([A-Za-z0-9._-]+):$/);
        if (!m) return flag(i);
        svcName = m[1];
        svc = { networks: [], networkMode: null, ports: [], env: [], envFile: false, keys: [] };
        services[svcName] = svc;
        keyIndent = null;
        key = null;
        return;
      }
      owner[i] = svcName;
      if (keyIndent === null) keyIndent = ind;
      if (ind < keyIndent) return flag(i);
      if (ind === keyIndent) {
        // Liste ohne Einrückung unter dem Schlüssel: `ports:` und darunter `- "8080:8080"`
        if (body.startsWith("-") && key !== null) return addChild(i, ind, body);
        const m = body.match(/^([A-Za-z0-9._-]+):(\s.*)?$/);
        if (!m) return flag(i);
        key = m[1];
        childIndent = null;
        lastChildIsMap = false;
        if (svc.keys.includes(key)) flag(i); // doppelter Schlüssel
        svc.keys.push(key);
        if (WATCHED.has(key)) addKeyValue(i, key, m[2] ?? "");
        return;
      }
      return addChild(i, ind, body);
    }

    if (section === "networks") {
      if (netIndent === null) netIndent = ind;
      if (ind === netIndent) {
        const m = body.match(/^([A-Za-z0-9._-]+):(\s.*)?$/);
        if (!m) return flag(i);
        net = { options: [], inline: (m[2] ?? "").trim() };
        topNetworks[m[1]] = net;
        optIndent = null;
        return;
      }
      if (ind < netIndent || !net) return flag(i);
      if (optIndent === null) optIndent = ind;
      if (ind === optIndent) {
        const m = body.match(/^([A-Za-z0-9._-]+):/);
        if (!m) return flag(i);
        net.options.push(m[1]);
      }
    }
  });

  return { services, topNetworks, unknown, owner, raw };
}

/// Die Verstöße gegen die Netz-Invariante aus ADR 0102, als Sätze. Leer heißt gut.
export function fintsViolations(text) {
  const { services, topNetworks, unknown, owner, raw } = parseCompose(text);
  const problems = unknown.map((u) => `Zeile nicht lesbar, im Zweifel ein Verstoß: ${u}`);
  const sidecar = services[SIDECAR];
  const app = services[APP];

  if (!sidecar) problems.push(`Dienst ${SIDECAR} fehlt`);
  if (!app) problems.push(`Dienst ${APP} fehlt`);

  for (const [name, svc] of Object.entries(services)) {
    if (name !== SIDECAR && svc.env.includes("FINTS_PRODUCT_ID"))
      problems.push(`FINTS_PRODUCT_ID steht an ${name}, darf nur an ${SIDECAR}`);
    if (name !== APP && svc.env.includes("FINTS_SIDECAR_URL"))
      problems.push(`FINTS_SIDECAR_URL steht an ${name}, darf nur an ${APP}`);
    // Eine .env-Datei brächte die Produktnummer unbemerkt mit.
    if (name !== SIDECAR && svc.envFile) problems.push(`env_file an ${name}, erlaubt nur an ${SIDECAR}`);
  }

  // Die Produktnummer unter anderem Namen (`- PID=${FINTS_PRODUCT_ID}`) oder an
  // anderer Stelle der Datei. Kommentarzeilen zählen nicht.
  raw.forEach((line, i) => {
    if (/^\s*#/.test(line) || owner[i] === SIDECAR) return;
    if (/\$\{?FINTS_PRODUCT_ID\b/.test(line))
      problems.push(`Wert mit FINTS_PRODUCT_ID in Zeile ${i + 1} (${owner[i] ?? "außerhalb der Dienste"}), erlaubt nur an ${SIDECAR}`);
  });

  if (sidecar) {
    if (sidecar.networkMode !== null)
      problems.push(`${SIDECAR} hat network_mode ${sidecar.networkMode}`);
    if (sidecar.networks.length === 0)
      problems.push(`${SIDECAR} nennt kein Netz und landete damit im Standardnetz`);
    for (const net of sidecar.networks)
      if (net !== "fints") problems.push(`${SIDECAR} hängt im Netz ${net}, erlaubt ist nur fints`);
    if (sidecar.ports.length > 0) problems.push(`${SIDECAR} veröffentlicht einen Port`);
    if (!sidecar.env.includes("FINTS_PRODUCT_ID"))
      problems.push(`${SIDECAR} bekommt FINTS_PRODUCT_ID nicht`);
  }

  if (app) {
    if (!app.networks.includes("default") || !app.networks.includes("fints"))
      problems.push(`${APP} muss in den Netzen default und fints hängen`);
    if (!app.env.includes("FINTS_SIDECAR_URL"))
      problems.push(`${APP} bekommt FINTS_SIDECAR_URL nicht`);
  }

  // Ein Dienst, der sich per network_mode in den Sidecar hängt, säße in dessen Netz.
  for (const [name, svc] of Object.entries(services))
    if (svc.networkMode === `service:${SIDECAR}`)
      problems.push(`${name} teilt den Netz-Namensraum von ${SIDECAR}`);

  // `fints` muss ein eigenes Netz sein. Mit `name:` oder `external:` wäre es ein
  // Alias auf ein anderes, etwa `budgetbuddy_default`, in dem `bb-bot` hängt.
  if (topNetworks.__inline !== undefined)
    problems.push(`networks auf oberster Ebene in Kurzform, erwartet ist ein Block`);
  const fints = topNetworks.fints;
  if (!fints) problems.push("Netz fints fehlt unter networks auf oberster Ebene");
  else {
    const inline = fints.inline;
    if (inline !== "" && inline !== "{}" && inline !== "null" && inline !== "~") {
      if (/\b(name|external)\s*:/.test(inline)) problems.push(`Netz fints trägt name oder external: ${inline}`);
      else problems.push(`Netz fints in unbekannter Form: ${inline}`);
    }
    for (const opt of fints.options)
      if (opt === "name" || opt === "external") problems.push(`Netz fints trägt ${opt}, wäre damit ein fremdes Netz`);
  }

  return problems;
}

const GOOD = `name: budgetbuddy

services:
  budgetbuddy-app:
    image: budgetbuddy:latest
    networks: [default, fints]
    environment:
      - ASPNETCORE_URLS=http://+:5081
      - FINTS_SIDECAR_URL=http://budgetbuddy-fints:8080

  budgetbuddy-fints:
    image: budgetbuddy-fints:latest
    networks: [fints]
    environment:
      - FINTS_PRODUCT_ID=\${FINTS_PRODUCT_ID:-}

  tailscale-budgetbuddy:
    image: tailscale/tailscale:latest
    network_mode: "service:budgetbuddy-app"
    environment:
      - TS_AUTHKEY=\${TS_AUTHKEY}

networks:
  fints: {}
`;

test("die echte compose.yaml hält die Netz-Invariante des FinTS-Sidecars", () => {
  const text = fs.readFileSync(path.join(here, "..", "compose.yaml"), "utf8");
  assert.deepEqual(fintsViolations(text), []);
});

test("Gegenbeweis: die gute Vorlage ist sauber", () => {
  assert.deepEqual(fintsViolations(GOOD), []);
});

test("Gegenbeweis: Produktnummer an der App wird gemeldet", () => {
  const bad = GOOD.replace(
    "      - FINTS_SIDECAR_URL=http://budgetbuddy-fints:8080\n",
    "      - FINTS_SIDECAR_URL=http://budgetbuddy-fints:8080\n      - FINTS_PRODUCT_ID=${FINTS_PRODUCT_ID:-}\n",
  );
  assert.ok(fintsViolations(bad).some((p) => p.includes(`FINTS_PRODUCT_ID steht an ${APP}`)));
});

test("Gegenbeweis: Produktnummer in Abbildungsform an tailscale wird gemeldet", () => {
  const bad = GOOD.replace(
    '    network_mode: "service:budgetbuddy-app"\n    environment:\n      - TS_AUTHKEY=${TS_AUTHKEY}\n',
    '    network_mode: "service:budgetbuddy-app"\n    environment:\n      TS_AUTHKEY: ${TS_AUTHKEY}\n      FINTS_PRODUCT_ID: ${FINTS_PRODUCT_ID}\n',
  );
  assert.ok(fintsViolations(bad).some((p) => p.includes("FINTS_PRODUCT_ID steht an tailscale-budgetbuddy")));
});

test("Gegenbeweis: Sidecar im Netz default oder budgetbuddy_default wird gemeldet", () => {
  for (const net of ["[fints, default]", "[default]", "[fints, budgetbuddy_default]"]) {
    const bad = GOOD.replace("    networks: [fints]\n", `    networks: ${net}\n`);
    assert.ok(
      fintsViolations(bad).some((p) => p.includes(`${SIDECAR} hängt im Netz`)),
      `nicht erkannt: ${net}`,
    );
  }
});

test("Gegenbeweis: Netze als Blockliste werden gelesen", () => {
  const bad = GOOD.replace("    networks: [fints]\n", "    networks:\n      - fints\n      - default\n");
  assert.ok(fintsViolations(bad).some((p) => p.includes(`${SIDECAR} hängt im Netz default`)));
  const good = GOOD.replace("    networks: [fints]\n", "    networks:\n      fints:\n        aliases: [x]\n");
  assert.deepEqual(fintsViolations(good), []);
});

test("Gegenbeweis: Sidecar ohne networks landet im Standardnetz und wird gemeldet", () => {
  const bad = GOOD.replace("    networks: [fints]\n", "");
  assert.ok(fintsViolations(bad).some((p) => p.includes("nennt kein Netz")));
});

test("Gegenbeweis: veröffentlichter Port am Sidecar wird gemeldet", () => {
  for (const ports of ['    ports:\n      - "127.0.0.1:5091:8080"\n', '    ports: ["8080:8080"]\n']) {
    const bad = GOOD.replace("    networks: [fints]\n", `    networks: [fints]\n${ports}`);
    assert.ok(fintsViolations(bad).some((p) => p.includes("veröffentlicht einen Port")));
  }
});

test("Gegenbeweis: Sidecar-URL an einem anderen Dienst wird gemeldet", () => {
  const bad = GOOD.replace(
    "      - FINTS_PRODUCT_ID=${FINTS_PRODUCT_ID:-}\n",
    "      - FINTS_PRODUCT_ID=${FINTS_PRODUCT_ID:-}\n      - FINTS_SIDECAR_URL=x\n",
  );
  assert.ok(fintsViolations(bad).some((p) => p.includes(`FINTS_SIDECAR_URL steht an ${SIDECAR}`)));
});

test("Gegenbeweis: App ohne die Netze default und fints wird gemeldet", () => {
  const bad = GOOD.replace("    networks: [default, fints]\n", "");
  assert.ok(fintsViolations(bad).some((p) => p.includes(`${APP} muss in den Netzen`)));
});

test("Gegenbeweis: ein Dienst im Netz-Namensraum des Sidecars wird gemeldet", () => {
  const bad = GOOD.replace('network_mode: "service:budgetbuddy-app"', 'network_mode: "service:budgetbuddy-fints"');
  assert.ok(fintsViolations(bad).some((p) => p.includes("teilt den Netz-Namensraum")));
});

/// Ersetzt genau eine Stelle in GOOD und bricht ab, wenn sie fehlt; sonst bliebe
/// ein Gegenbeweis grün, weil die Vorlage gar nicht kaputt gemacht wurde.
function variant(from, to) {
  assert.ok(GOOD.includes(from), `Vorlage enthält nicht: ${from}`);
  return GOOD.replace(from, to);
}

const APP_ENV =
  "    environment:\n      - ASPNETCORE_URLS=http://+:5081\n      - FINTS_SIDECAR_URL=http://budgetbuddy-fints:8080\n";

test("Gegenbeweis: Port als Liste ohne Einrückung unter ports wird gemeldet", () => {
  const bad = variant("    networks: [fints]\n", '    networks: [fints]\n    ports:\n    - "8080:8080"\n');
  assert.ok(fintsViolations(bad).some((p) => p.includes("veröffentlicht einen Port")));
});

test("Gegenbeweis: environment ohne Einrückung wird gelesen, Produktnummer an der App gemeldet", () => {
  const indentless =
    "    environment:\n    - ASPNETCORE_URLS=http://+:5081\n    - FINTS_SIDECAR_URL=http://budgetbuddy-fints:8080\n";
  assert.deepEqual(fintsViolations(variant(APP_ENV, indentless)), []);
  const bad = variant(APP_ENV, `${indentless}    - FINTS_PRODUCT_ID=x\n`);
  assert.ok(fintsViolations(bad).some((p) => p.includes(`FINTS_PRODUCT_ID steht an ${APP}`)));
});

test("Gegenbeweis: env_file an einem anderen Dienst als dem Sidecar wird gemeldet", () => {
  const atApp = variant("    networks: [default, fints]\n", "    networks: [default, fints]\n    env_file: .env\n");
  assert.ok(fintsViolations(atApp).some((p) => p.includes(`env_file an ${APP}`)));
  const atTailscale = variant(
    '    network_mode: "service:budgetbuddy-app"\n',
    '    network_mode: "service:budgetbuddy-app"\n    env_file:\n      - .env\n',
  );
  assert.ok(fintsViolations(atTailscale).some((p) => p.includes("env_file an tailscale-budgetbuddy")));
  const atSidecar = variant("    networks: [fints]\n", "    networks: [fints]\n    env_file: .env\n");
  assert.deepEqual(fintsViolations(atSidecar), []);
});

test("Gegenbeweis: Produktnummer unter anderem Namen an der App wird gemeldet", () => {
  for (const value of ["${FINTS_PRODUCT_ID}", "$FINTS_PRODUCT_ID", "${FINTS_PRODUCT_ID:-}"]) {
    const bad = variant(APP_ENV, `${APP_ENV}      - PID=${value}\n`);
    assert.ok(
      fintsViolations(bad).some((p) => p.includes(`Wert mit FINTS_PRODUCT_ID`) && p.includes(APP)),
      `nicht erkannt: ${value}`,
    );
  }
});

test("Gegenbeweis: Netz fints als Alias auf ein anderes Netz wird gemeldet", () => {
  for (const decl of [
    "  fints:\n    name: budgetbuddy_default\n",
    "  fints:\n    external: true\n",
    "  fints: {name: budgetbuddy_default}\n",
    "  fints: {external: true}\n",
  ]) {
    const bad = variant("  fints: {}\n", decl);
    assert.ok(
      fintsViolations(bad).some((p) => p.includes("Netz fints trägt")),
      `nicht erkannt: ${decl}`,
    );
  }
  const good = variant("  fints: {}\n", "  fints:\n    driver: bridge\n");
  assert.deepEqual(fintsViolations(good), []);
});

test("Gegenbeweis: eine Zeile, die der Leser nicht einordnen kann, ist ein Verstoß", () => {
  for (const [from, to] of [
    ["    networks: [default, fints]\n", "    networks: [default, fints]\n    environment2 {FINTS_PRODUCT_ID: x}\n"],
    [APP_ENV, "    environment: {FINTS_PRODUCT_ID: x, FINTS_SIDECAR_URL: y}\n"],
    ["    networks: [fints]\n", "    networks:\n      - fints default\n"],
    ["    networks: [fints]\n", "    networks:\n      - fints\n        - default\n"],
    ["      - FINTS_PRODUCT_ID=${FINTS_PRODUCT_ID:-}\n", "      - FINTS_PRODUCT_ID=${FINTS_PRODUCT_ID:-}\n      \"kaputt\n"],
  ]) {
    const bad = variant(from, to);
    assert.ok(
      fintsViolations(bad).some((p) => p.includes("Zeile nicht lesbar")),
      `nicht erkannt: ${to}`,
    );
  }
});
