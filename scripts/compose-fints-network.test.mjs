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
// `environment`, `networks`, `env_file`, `read_only`, `cap_drop` oder
// `security_opt` oder `image`, die er nicht einordnen kann, ist ein Verstoß.
//
// Dazu (infrastructure-wn83c, ADR 0102 Nachtrag 2026-12-04): das Netz `fints` ist
// `internal: true`, der Sidecar erreicht die Welt nur über den Egress-Proxy
// `budgetbuddy-fints-egress`. Der hängt genau in `fints` und im eigenen Netz
// `fints-egress` (ohne `internal`, `name:` und `external:`), sonst hängt dort
// niemand. Der Proxy veröffentlicht keinen Port und trägt `read_only: true`,
// `cap_drop: [ALL]` und `security_opt: [no-new-privileges:true]`. Der Sidecar hat
// `HTTPS_PROXY` auf den Proxy und `NO_PROXY=localhost,127.0.0.1`.
// Der Proxy läuft genau aus dem Image `budgetbuddy-fints-egress:latest`, das
// Konfiguration und Filter mitbringt, und trägt weder `volumes` noch `command` oder
// `entrypoint`: jeder dieser Schlüssel könnte tinyproxy mit einer anderen
// Konfiguration starten und den Filter umgehen.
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
const EGRESS = "budgetbuddy-fints-egress";

const NAME = /^[A-Za-z0-9._-]+$/;
const ENV_NAME = /^[A-Za-z_][A-Za-z0-9_]*$/;
// Schlüssel, deren Inhalt der Wächter prüft. Was darunter steht und nicht in die
// erwartete Form passt, ist ein Verstoß (im Zweifel Alarm), kein Überspringen.
const WATCHED = new Set([
  "ports",
  "environment",
  "networks",
  "env_file",
  "network_mode",
  "read_only",
  "cap_drop",
  "security_opt",
  "image",
  "volumes",
  "command",
  "entrypoint",
]);
// Schlüssel, bei denen schon das Vorhandensein zählt (am Proxy ein Verstoß). Ihr
// Inhalt ist gleich welcher Form egal; erfasst wird die Schlüsselzeile selbst, die
// der Leser auf Dienstebene immer einordnen muss (sonst Alarm).
const PRESENCE = new Set(["volumes", "command", "entrypoint"]);
// Schlüssel mit einer Liste einfacher Werte, etwa `cap_drop: [ALL]`.
const LISTS = new Set(["cap_drop", "security_opt"]);
const LIST_ITEM = /^[A-Za-z0-9_.:=-]+$/;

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
/// { networks, networkMode, ports, env, envValues, envFile, readOnly, image, lists, keys }
/// und je Netz { inline, options } (options: Schlüssel und Wert je Zeile).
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
    else if (k === "image") svc.image = unquote(v);
    else if (PRESENCE.has(k)) return;
    else if (k === "read_only") svc.readOnly = unquote(v);
    else if (k === "env_file") svc.envFile = true;
    else if (LISTS.has(k)) {
      svc.lists[k] = [];
      if (v === "") return;
      if (!(v.startsWith("[") && v.endsWith("]"))) return flag(i);
      for (const item of flowItems(v)) addItem(i, k, item, false);
    }
    else if (k === "ports") {
      if (v !== "" && v.replace(/\s/g, "") !== "[]") svc.ports.push(v);
    } else if (k === "networks" || k === "environment") {
      if (v === "") return;
      if (!(v.startsWith("[") && v.endsWith("]"))) return flag(i);
      for (const item of flowItems(v)) addItem(i, k, item, false);
    }
  };

  const addItem = (i, k, item, isMapEntry) => {
    if (LISTS.has(k)) {
      if (isMapEntry || !LIST_ITEM.test(item)) return flag(i);
      svc.lists[k].push(item);
    } else if (k === "networks") {
      const name = isMapEntry ? item.replace(/:.*$/, "").trim() : item;
      if (!NAME.test(name)) return flag(i);
      svc.networks.push(name);
    } else if (k === "environment") {
      const entry = unquote(item);
      const sep = isMapEntry ? entry.indexOf(":") : entry.indexOf("=");
      const name = (sep < 0 ? entry : entry.slice(0, sep)).trim();
      if (!ENV_NAME.test(name)) return flag(i);
      svc.env.push(name);
      svc.envValues[name] = sep < 0 ? null : unquote(entry.slice(sep + 1));
    }
  };

  const addChild = (i, ind, body) => {
    if (!WATCHED.has(key)) return; // Inhalt anderer Schlüssel prüft der Wächter nicht
    if (key === "ports") return void svc.ports.push(body);
    if (key === "env_file" || PRESENCE.has(key)) return;
    if (key === "network_mode" || key === "read_only" || key === "image") return flag(i);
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
        svc = {
          networks: [],
          networkMode: null,
          ports: [],
          env: [],
          envValues: {},
          envFile: false,
          readOnly: null,
          image: null,
          lists: {},
          keys: [],
        };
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
        const m = body.match(/^([A-Za-z0-9._-]+):(\s.*)?$/);
        if (!m) return flag(i);
        net.options.push([m[1], unquote(m[2] ?? "")]);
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

  // Der Weg nach außen (infrastructure-wn83c): Proxy-Adresse am Sidecar, und
  // localhost bleibt vom Proxy unberührt (Healthcheck über urllib).
  if (sidecar) {
    const proxy = sidecar.envValues.HTTPS_PROXY;
    if (proxy === undefined) problems.push(`${SIDECAR} hat kein HTTPS_PROXY`);
    else if (!new RegExp(`^http://${EGRESS}:\\d+/?$`).test(proxy ?? ""))
      problems.push(`HTTPS_PROXY an ${SIDECAR} zeigt nicht auf ${EGRESS}: ${proxy}`);
    const noProxy = sidecar.envValues.NO_PROXY;
    if (noProxy !== "localhost,127.0.0.1")
      problems.push(`NO_PROXY an ${SIDECAR} ist nicht localhost,127.0.0.1: ${noProxy ?? "fehlt"}`);
  }

  const egress = services[EGRESS];
  if (!egress) problems.push(`Dienst ${EGRESS} fehlt`);
  else {
    if (egress.networkMode !== null) problems.push(`${EGRESS} hat network_mode ${egress.networkMode}`);
    const nets = [...egress.networks].sort();
    if (nets.length !== 2 || nets[0] !== "fints" || nets[1] !== "fints-egress")
      problems.push(`${EGRESS} muss genau in fints und fints-egress hängen, hängt in: ${egress.networks.join(", ") || "keinem"}`);
    if (egress.ports.length > 0) problems.push(`${EGRESS} veröffentlicht einen Port`);
    if (egress.readOnly !== "true") problems.push(`${EGRESS} trägt nicht read_only: true`);
    const capDrop = egress.lists.cap_drop ?? [];
    if (capDrop.length !== 1 || capDrop[0] !== "ALL") problems.push(`${EGRESS} trägt nicht cap_drop: [ALL]`);
    if (!(egress.lists.security_opt ?? []).includes("no-new-privileges:true"))
      problems.push(`${EGRESS} trägt nicht security_opt: [no-new-privileges:true]`);
    // Konfiguration und Filter kommen nur aus dem eigenen Image.
    if (egress.image !== `${EGRESS}:latest`)
      problems.push(`${EGRESS} läuft nicht aus dem Image ${EGRESS}:latest, sondern aus: ${egress.image ?? "keinem"}`);
    for (const k of PRESENCE)
      if (egress.keys.includes(k)) problems.push(`${EGRESS} trägt ${k}, das könnte Konfiguration oder Filter ersetzen`);
  }
  for (const [name, svc] of Object.entries(services)) {
    if (name !== EGRESS && svc.networks.includes("fints-egress"))
      problems.push(`${name} hängt im Netz fints-egress, erlaubt ist dort nur ${EGRESS}`);
    if (name !== EGRESS && svc.networkMode === `service:${EGRESS}`)
      problems.push(`${name} teilt den Netz-Namensraum von ${EGRESS}`);
  }

  // `fints` und `fints-egress` müssen eigene Netze sein. Mit `name:` oder
  // `external:` wären sie ein Alias auf ein anderes, etwa `budgetbuddy_default`, in
  // dem `bb-bot` hängt. `fints` ist `internal: true`, `fints-egress` nicht.
  if (topNetworks.__inline !== undefined)
    problems.push(`networks auf oberster Ebene in Kurzform, erwartet ist ein Block`);
  const EMPTY = new Set(["", "{}", "null", "~"]);
  const options = (netName) => {
    const net = topNetworks[netName];
    if (!net) {
      problems.push(`Netz ${netName} fehlt unter networks auf oberster Ebene`);
      return null;
    }
    const opts = new Map(net.options);
    const inline = net.inline;
    if (!EMPTY.has(inline)) {
      const flow = inline.match(/^\{(.*)\}$/);
      const pairs = flow ? flow[1].split(",").map((p) => p.trim()).filter((p) => p !== "") : null;
      if (!pairs || pairs.some((p) => !/^[A-Za-z0-9._-]+\s*:\s*\S+$/.test(p)))
        problems.push(`Netz ${netName} in unbekannter Form: ${inline}`);
      else for (const p of pairs) opts.set(p.replace(/:.*$/, "").trim(), unquote(p.replace(/^[^:]*:/, "")));
    }
    for (const opt of ["name", "external"])
      if (opts.has(opt)) problems.push(`Netz ${netName} trägt ${opt}, wäre damit ein fremdes Netz`);
    return opts;
  };
  const fints = options("fints");
  if (fints && fints.get("internal") !== "true")
    problems.push("Netz fints trägt nicht internal: true und hätte eine Route nach außen");
  const fintsEgress = options("fints-egress");
  if (fintsEgress && fintsEgress.has("internal"))
    problems.push("Netz fints-egress trägt internal, der Proxy käme nicht mehr nach außen");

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
      - HTTPS_PROXY=http://budgetbuddy-fints-egress:8888
      - NO_PROXY=localhost,127.0.0.1

  budgetbuddy-fints-egress:
    image: budgetbuddy-fints-egress:latest
    networks: [fints, fints-egress]
    read_only: true
    cap_drop: [ALL]
    security_opt: [no-new-privileges:true]

  tailscale-budgetbuddy:
    image: tailscale/tailscale:latest
    network_mode: "service:budgetbuddy-app"
    environment:
      - TS_AUTHKEY=\${TS_AUTHKEY}

networks:
  fints:
    internal: true
  fints-egress: {}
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

const FINTS_NET = "  fints:\n    internal: true\n";
const EGRESS_NET = "  fints-egress: {}\n";

test("Gegenbeweis: Netz fints oder fints-egress als Alias auf ein anderes Netz wird gemeldet", () => {
  for (const [from, decl, net, opt] of [
    [FINTS_NET, "  fints:\n    internal: true\n    name: budgetbuddy_default\n", "fints", "name"],
    [FINTS_NET, "  fints:\n    internal: true\n    external: true\n", "fints", "external"],
    [FINTS_NET, "  fints: {internal: true, name: budgetbuddy_default}\n", "fints", "name"],
    [FINTS_NET, "  fints: {internal: true, external: true}\n", "fints", "external"],
    [EGRESS_NET, "  fints-egress:\n    name: budgetbuddy_default\n", "fints-egress", "name"],
    [EGRESS_NET, "  fints-egress: {external: true}\n", "fints-egress", "external"],
  ]) {
    const bad = variant(from, decl);
    assert.ok(
      fintsViolations(bad).some((p) => p.includes(`Netz ${net} trägt ${opt}`)),
      `nicht erkannt: ${decl}`,
    );
  }
  const good = variant(FINTS_NET, "  fints:\n    driver: bridge\n    internal: true\n");
  assert.deepEqual(fintsViolations(good), []);
  assert.deepEqual(fintsViolations(variant(FINTS_NET, "  fints: {internal: true}\n")), []);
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

// infrastructure-wn83c: Netz fints ohne Route nach außen, Weg nur über den Proxy.

test("Gegenbeweis: Netz fints ohne internal: true wird gemeldet", () => {
  for (const decl of ["  fints: {}\n", "  fints:\n    internal: false\n", "  fints:\n    driver: bridge\n"]) {
    const bad = variant(FINTS_NET, decl);
    assert.ok(
      fintsViolations(bad).some((p) => p.includes("Netz fints trägt nicht internal: true")),
      `nicht erkannt: ${decl}`,
    );
  }
});

test("Gegenbeweis: Netz fints-egress mit internal oder ohne Deklaration wird gemeldet", () => {
  const internal = variant(EGRESS_NET, "  fints-egress:\n    internal: true\n");
  assert.ok(fintsViolations(internal).some((p) => p.includes("Netz fints-egress trägt internal")));
  const missing = variant(EGRESS_NET, "");
  assert.ok(fintsViolations(missing).some((p) => p.includes("Netz fints-egress fehlt")));
});

const EGRESS_NETS = "    networks: [fints, fints-egress]\n";

test("Gegenbeweis: Proxy nicht genau in fints und fints-egress wird gemeldet", () => {
  for (const nets of ["[fints]", "[fints-egress]", "[fints, fints-egress, default]", "[default, fints-egress]"]) {
    const bad = variant(EGRESS_NETS, `    networks: ${nets}\n`);
    assert.ok(
      fintsViolations(bad).some((p) => p.includes(`${EGRESS} muss genau in fints und fints-egress hängen`)),
      `nicht erkannt: ${nets}`,
    );
  }
  const none = variant(EGRESS_NETS, "");
  assert.ok(fintsViolations(none).some((p) => p.includes(`${EGRESS} muss genau`)));
  const block = variant(EGRESS_NETS, "    networks:\n      - fints-egress\n      - fints\n");
  assert.deepEqual(fintsViolations(block), []);
});

test("Gegenbeweis: ein anderer Dienst im Netz fints-egress wird gemeldet", () => {
  for (const [from, to, name] of [
    ["    networks: [fints]\n", "    networks: [fints, fints-egress]\n", SIDECAR],
    ["    networks: [default, fints]\n", "    networks: [default, fints, fints-egress]\n", APP],
  ]) {
    const bad = variant(from, to);
    assert.ok(
      fintsViolations(bad).some((p) => p.includes(`${name} hängt im Netz fints-egress`)),
      `nicht erkannt: ${name}`,
    );
  }
  const shared = variant('network_mode: "service:budgetbuddy-app"', 'network_mode: "service:budgetbuddy-fints-egress"');
  assert.ok(fintsViolations(shared).some((p) => p.includes(`teilt den Netz-Namensraum von ${EGRESS}`)));
});

test("Gegenbeweis: Proxy fehlt oder veröffentlicht einen Port", () => {
  const ported = variant(EGRESS_NETS, `${EGRESS_NETS}    ports:\n      - "8888:8888"\n`);
  assert.ok(fintsViolations(ported).some((p) => p.includes(`${EGRESS} veröffentlicht einen Port`)));
  const renamed = variant("  budgetbuddy-fints-egress:\n", "  budgetbuddy-egress:\n");
  assert.ok(fintsViolations(renamed).some((p) => p.includes(`Dienst ${EGRESS} fehlt`)));
});

test("Gegenbeweis: Proxy ohne read_only, cap_drop oder no-new-privileges wird gemeldet", () => {
  for (const [from, to, text] of [
    ["    read_only: true\n", "", "read_only: true"],
    ["    read_only: true\n", "    read_only: false\n", "read_only: true"],
    ["    cap_drop: [ALL]\n", "", "cap_drop: [ALL]"],
    ["    cap_drop: [ALL]\n", "    cap_drop: [NET_RAW]\n", "cap_drop: [ALL]"],
    ["    security_opt: [no-new-privileges:true]\n", "", "no-new-privileges:true"],
    ["    security_opt: [no-new-privileges:true]\n", "    security_opt: [no-new-privileges:false]\n", "no-new-privileges:true"],
  ]) {
    const bad = variant(from, to);
    assert.ok(
      fintsViolations(bad).some((p) => p.includes(`${EGRESS} trägt nicht`) && p.includes(text)),
      `nicht erkannt: ${to || `ohne ${from.trim()}`}`,
    );
  }
  const block = variant(
    "    cap_drop: [ALL]\n    security_opt: [no-new-privileges:true]\n",
    "    cap_drop:\n      - ALL\n    security_opt:\n      - no-new-privileges:true\n    tmpfs:\n      - /tmp\n",
  );
  assert.deepEqual(fintsViolations(block), []);
  const unreadable = variant("    cap_drop: [ALL]\n", "    cap_drop:\n      ALL: x\n");
  assert.ok(fintsViolations(unreadable).some((p) => p.includes("Zeile nicht lesbar")));
});

const PROXY_ENV = "      - HTTPS_PROXY=http://budgetbuddy-fints-egress:8888\n      - NO_PROXY=localhost,127.0.0.1\n";

test("Gegenbeweis: Sidecar ohne HTTPS_PROXY auf den Proxy oder mit anderem NO_PROXY wird gemeldet", () => {
  for (const [to, text] of [
    ["      - NO_PROXY=localhost,127.0.0.1\n", "kein HTTPS_PROXY"],
    ["      - HTTPS_PROXY=http://example.org:8888\n      - NO_PROXY=localhost,127.0.0.1\n", "zeigt nicht auf"],
    ["      - HTTPS_PROXY=http://budgetbuddy-fints-egress.evil:8888\n      - NO_PROXY=localhost,127.0.0.1\n", "zeigt nicht auf"],
    ["      - HTTPS_PROXY\n      - NO_PROXY=localhost,127.0.0.1\n", "zeigt nicht auf"],
    ["      - HTTPS_PROXY=http://budgetbuddy-fints-egress:8888\n", "NO_PROXY"],
    ["      - HTTPS_PROXY=http://budgetbuddy-fints-egress:8888\n      - NO_PROXY=*\n", "NO_PROXY"],
  ]) {
    const bad = variant(PROXY_ENV, to);
    assert.ok(
      fintsViolations(bad).some((p) => p.includes(text)),
      `nicht erkannt: ${to}`,
    );
  }
  // Abbildungsform wird gelesen, nicht nur die Liste.
  const mapForm = variant(
    "    environment:\n      - FINTS_PRODUCT_ID=${FINTS_PRODUCT_ID:-}\n" + PROXY_ENV,
    '    environment:\n      FINTS_PRODUCT_ID: ${FINTS_PRODUCT_ID:-}\n      HTTPS_PROXY: "http://budgetbuddy-fints-egress:8888"\n      NO_PROXY: localhost,127.0.0.1\n',
  );
  assert.deepEqual(fintsViolations(mapForm), []);
});

test("Gegenbeweis: Proxy aus fremdem Image oder mit volumes, command oder entrypoint wird gemeldet", () => {
  const IMAGE = "    image: budgetbuddy-fints-egress:latest\n";
  for (const [from, to, text] of [
    [IMAGE, "    image: alpine\n", "nicht aus dem Image"],
    [IMAGE, "", "nicht aus dem Image"],
    [IMAGE, '    image: "budgetbuddy-fints-egress:old"\n', "nicht aus dem Image"],
    [EGRESS_NETS, `${EGRESS_NETS}    command: ["tinyproxy","-d","-c","/tmp/x.conf"]\n`, "trägt command"],
    [EGRESS_NETS, `${EGRESS_NETS}    command:\n      - tinyproxy\n      - -c\n      - /tmp/x.conf\n`, "trägt command"],
    [EGRESS_NETS, `${EGRESS_NETS}    command: >\n      tinyproxy -d -c /tmp/x.conf\n`, "trägt command"],
    [EGRESS_NETS, `${EGRESS_NETS}    volumes:\n      - ./x:/etc/tinyproxy:ro\n`, "trägt volumes"],
    [EGRESS_NETS, `${EGRESS_NETS}    volumes: ["./x:/etc/tinyproxy"]\n`, "trägt volumes"],
    [EGRESS_NETS, `${EGRESS_NETS}    volumes:\n    - type: bind\n      source: ./x\n      target: /etc/tinyproxy\n`, "trägt volumes"],
    [EGRESS_NETS, `${EGRESS_NETS}    entrypoint: /bin/sh\n`, "trägt entrypoint"],
    [EGRESS_NETS, `${EGRESS_NETS}    entrypoint: ["sh", "-c", "tinyproxy -c /tmp/x.conf"]\n`, "trägt entrypoint"],
  ]) {
    const bad = variant(from, to);
    assert.ok(
      fintsViolations(bad).some((p) => p.includes(text)),
      `nicht erkannt: ${to || `ohne ${from.trim()}`}`,
    );
  }
  // Ein Image als Block statt als Wert kann der Leser nicht einordnen.
  const block = variant(IMAGE, "    image:\n      budgetbuddy-fints-egress:latest\n");
  assert.ok(fintsViolations(block).some((p) => p.includes("Zeile nicht lesbar")));
  // volumes und command an anderen Diensten bleiben erlaubt.
  const elsewhere = variant(
    "    networks: [default, fints]\n",
    "    networks: [default, fints]\n    volumes:\n      - ./data:/app/data\n    command: >\n      sh -c \"x\"\n",
  );
  assert.deepEqual(fintsViolations(elsewhere), []);
});
