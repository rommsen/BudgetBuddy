// scripts/compose-fints-network.test.mjs
//
// Wächter für infrastructure-kdrft (ADR 0102 Punkt 2 und 5): Der FinTS-Sidecar
// `budgetbuddy-fints` hängt nur im Netz `fints`, nie im Standardnetz, das der
// Proxy `bb-bot` mitbenutzt, und veröffentlicht keinen Port. Die Produktnummer
// `FINTS_PRODUCT_ID` geht nur an den Sidecar, `FINTS_SIDECAR_URL` nur an die App.
// Das prüft kein Laufzeittest, weil der Gate keinen Compose-Stack startet; deshalb
// ein Strukturtest über `compose.yaml` mit Gegenbeweis (Test-Doktrin Punkt 7).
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

/// Liest die Dienste aus dem Block `services:` einer Compose-Datei. Kennt nur die
/// Form, die `compose.yaml` benutzt: Einrückung mit Leerzeichen, Listen mit `- `
/// oder in eckigen Klammern, `environment` als Liste oder als Abbildung.
/// Ergebnis je Dienst: { networks, networkMode, ports, env } mit `env` als Namen.
export function parseServices(text) {
  const lines = text
    .split(/\r?\n/)
    .map((raw) => raw.replace(/\s+#.*$/, "").replace(/^\s*#.*$/, ""))
    .map((l) => l.replace(/\s+$/, ""));
  const indent = (l) => l.length - l.trimStart().length;

  const start = lines.findIndex((l) => /^services:\s*$/.test(l));
  if (start < 0) return {};
  const services = {};
  let svc = null;
  let svcIndent = null;
  let key = null;
  let keyIndent = null;

  for (const line of lines.slice(start + 1)) {
    if (line.trim() === "") continue;
    const ind = indent(line);
    if (ind === 0) break; // nächster Block auf oberster Ebene
    const body = line.trim();

    if (svcIndent === null || ind === svcIndent) {
      const m = body.match(/^([A-Za-z0-9._-]+):\s*$/);
      if (!m) continue;
      svcIndent = ind;
      svc = { networks: [], networkMode: null, ports: [], env: [] };
      services[m[1]] = svc;
      key = null;
      continue;
    }
    if (!svc) continue;

    if (keyIndent === null || ind <= keyIndent) {
      const m = body.match(/^([A-Za-z_]+):\s*(.*)$/);
      if (!m) continue;
      keyIndent = ind;
      key = m[1];
      const value = m[2].replace(/^["']|["']$/g, "");
      if (value.startsWith("[")) {
        const items = value
          .replace(/^\[|\]$/g, "")
          .split(",")
          .map((s) => s.trim().replace(/^["']|["']$/g, ""))
          .filter((s) => s !== "");
        addItems(svc, key, items);
      } else if (key === "network_mode") {
        svc.networkMode = value;
      } else if (value !== "" && (key === "ports" || key === "networks")) {
        addItems(svc, key, [value]);
      }
      continue;
    }

    // Zeile innerhalb eines Schlüssels
    if (ind !== keyIndent + 2) continue; // tiefer verschachtelt (Optionen eines Netzes)
    const item = body.startsWith("- ") ? body.slice(2).trim() : body.replace(/:.*$/, "");
    addItems(svc, key, [item.replace(/^["']|["']$/g, "")]);
  }
  return services;
}

function addItems(svc, key, items) {
  if (key === "networks") svc.networks.push(...items.map((i) => i.replace(/:.*$/, "")));
  else if (key === "ports" || key === "expose_ports") svc.ports.push(...items);
  else if (key === "environment") svc.env.push(...items.map((i) => i.replace(/[=:].*$/, "").trim()));
}

/// Die Verstöße gegen die Netz-Invariante aus ADR 0102, als Sätze. Leer heißt gut.
export function fintsViolations(text) {
  const services = parseServices(text);
  const problems = [];
  const sidecar = services[SIDECAR];
  const app = services[APP];

  if (!sidecar) problems.push(`Dienst ${SIDECAR} fehlt`);
  if (!app) problems.push(`Dienst ${APP} fehlt`);

  for (const [name, svc] of Object.entries(services)) {
    if (name !== SIDECAR && svc.env.includes("FINTS_PRODUCT_ID"))
      problems.push(`FINTS_PRODUCT_ID steht an ${name}, darf nur an ${SIDECAR}`);
    if (name !== APP && svc.env.includes("FINTS_SIDECAR_URL"))
      problems.push(`FINTS_SIDECAR_URL steht an ${name}, darf nur an ${APP}`);
  }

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

test("Gegenbeweis: Sidecar-URL an einem anderen Dienst und fehlende Netze der App", () => {
  const urlBeimSidecar = GOOD.replace(
    "      - FINTS_PRODUCT_ID=${FINTS_PRODUCT_ID:-}\n",
    "      - FINTS_PRODUCT_ID=${FINTS_PRODUCT_ID:-}\n      - FINTS_SIDECAR_URL=x\n",
  );
  assert.ok(fintsViolations(urlBeimSidecar).some((p) => p.includes(`FINTS_SIDECAR_URL steht an ${SIDECAR}`)));
  const appOhneFints = GOOD.replace("    networks: [default, fints]\n", "");
  assert.ok(fintsViolations(appOhneFints).some((p) => p.includes(`${APP} muss in den Netzen`)));
});

test("Gegenbeweis: ein Dienst im Netz-Namensraum des Sidecars wird gemeldet", () => {
  const bad = GOOD.replace('network_mode: "service:budgetbuddy-app"', 'network_mode: "service:budgetbuddy-fints"');
  assert.ok(fintsViolations(bad).some((p) => p.includes("teilt den Netz-Namensraum")));
});
