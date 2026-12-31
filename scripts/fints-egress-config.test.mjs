// scripts/fints-egress-config.test.mjs
//
// Wächter für infrastructure-wn83c (ADR 0102 Punkt 2, Nachtrag 2026-12-04) und ADR
// 0126 Punkt 8: Der Egress-Proxy des FinTS-Sidecars (fints-egress/, tinyproxy) lässt
// genau die zwei Hosts der Banken (ING und Consorsbank) auf genau Port 443 durch, alles
// andere lehnt er ab. Das prüft kein Laufzeittest, weil das Gate keinen Proxy startet
// und keine Bank aufruft; deshalb
// ein Strukturtest über `fints-egress/tinyproxy.conf` und `fints-egress/filter` mit
// Gegenbeweis (Test-Doktrin Punkt 7).
//
// Wie tinyproxy 1.11 filtert (lokal mit Docker belegt, siehe Outcome der Task):
// Mit `FilterURLs On` prüft er bei CONNECT den Text `host:port`, bei einfachem HTTP
// die ganze URL (`http://host/...`). Mit `FilterDefaultDeny Yes` geht nur durch, was
// ein Muster trifft. Ein verankertes `^fints\.ing\.de:443$` trifft also nur CONNECT
// zu fints.ing.de:443; einfaches HTTP beginnt mit `http://` und fällt durch.
// `ConnectPort 443` lässt CONNECT nur zu Port 443 zu.
//
// Die Muster werden hier als JavaScript-RegExp ausgewertet. Damit das dasselbe
// bedeutet wie POSIX ERE, sind nur Buchstaben, Ziffern, `-`, `:`, `\.`, `^` und `$`
// erlaubt; alles andere ist ein Verstoß.
//
//   node --test scripts/fints-egress-config.test.mjs
//
// Braucht weder Docker noch Netz.

import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const here = path.dirname(fileURLToPath(import.meta.url));
const dir = path.join(here, "..", "fints-egress");
const read = (f) => fs.readFileSync(path.join(dir, f), "utf8");

const FILTER_PATH = "/etc/tinyproxy/filter";
// Direktiven, die die Konfiguration tragen darf. Alles andere (etwa `Upstream`,
// `Reverse*`, `Filter*` mit anderem Wert) wäre ein weiterer Weg nach außen oder eine
// Lockerung und ist im Zweifel ein Verstoß.
const ALLOWED = new Set([
  "Port",
  "Listen",
  "Timeout",
  "MaxClients",
  "LogLevel",
  "DisableViaHeader",
  "ConnectPort",
  "Filter",
  "FilterURLs",
  "FilterType",
  "FilterCaseSensitive",
  "FilterDefaultDeny",
]);
const REQUIRED = [
  ["Filter", `"${FILTER_PATH}"`],
  ["FilterURLs", "On"],
  ["FilterType", "ere"],
  ["FilterDefaultDeny", "Yes"],
];

const ALLOWED_TARGETS = ["fints.ing.de:443", "brokerage-hbci.consorsbank.de:443"];
// Was der Proxy als Ziel sieht und ablehnen muss.
const DENIED_TARGETS = [
  "fints.ing.de.evil.com:443",
  "xfints.ing.de:443",
  "fintsxingxde:443",
  "evil.com/fints.ing.de:443",
  "fints.ing.de:80",
  "fints.ing.de:4430",
  "fints.ing.de:443.evil.com:443",
  "fints.ing.de:44",
  "http://fints.ing.de/",
  "http://fints.ing.de:443/",
  "http://fints.ing.de:443/fints/",
  "example.org:443",
  "www.ing.de:443",
  "brokerage-hbci.consorsbank.de.evil.com:443",
  "xbrokerage-hbci.consorsbank.de:443",
  "brokerage-hbci.consorsbank.de:80",
  "http://brokerage-hbci.consorsbank.de/hbci",
  "www.consorsbank.de:443",
];
const SAFE_PATTERN = /^\^(?:[A-Za-z0-9:-]|\\\.)+\$$/;

/// Die Verstöße gegen die Egress-Regel, als Sätze. Leer heißt gut.
export function egressViolations(conf, filter) {
  const problems = [];
  const directives = [];
  conf.split(/\r?\n/).forEach((line, i) => {
    const body = line.trim();
    if (body === "" || body.startsWith("#")) return;
    const m = body.match(/^([A-Za-z]+)\s+(.+)$/);
    if (!m) return void problems.push(`Zeile ${i + 1} der Konfiguration nicht lesbar: ${body}`);
    if (!ALLOWED.has(m[1])) problems.push(`Direktive ${m[1]} ist nicht erlaubt`);
    directives.push([m[1], m[2].trim()]);
  });
  const values = (name) => directives.filter(([k]) => k === name).map(([, v]) => v);

  for (const [name, value] of REQUIRED) {
    const got = values(name);
    if (got.length !== 1 || got[0] !== value)
      problems.push(`${name} muss genau einmal ${value} sein, ist: ${got.join(", ") || "fehlt"}`);
  }
  const connectPorts = values("ConnectPort");
  if (connectPorts.length !== 1 || connectPorts[0] !== "443")
    problems.push(`ConnectPort muss genau 443 sein, ist: ${connectPorts.join(", ") || "fehlt (dann jeder Port)"}`);
  const caseSensitive = values("FilterCaseSensitive");
  const flags = caseSensitive.length === 1 && caseSensitive[0] === "On" ? "" : "i";

  const patterns = filter
    .split(/\r?\n/)
    .map((l) => l.trim())
    .filter((l) => l !== "" && !l.startsWith("#"));
  if (patterns.length === 0) problems.push("Filter enthält kein Muster, der Proxy ließe nichts durch");
  for (const p of patterns) {
    if (!SAFE_PATTERN.test(p)) {
      problems.push(`Muster ${p} ist nicht verankert oder enthält Zeichen außerhalb von Buchstaben, Ziffern, -, :, \\.`);
      continue;
    }
    // Ein sicheres Muster enthält nur wörtliche Zeichen, trifft also genau dieses eine Ziel.
    const target = p.slice(1, -1).replaceAll("\\.", ".");
    if (!ALLOWED_TARGETS.includes(target)) problems.push(`Muster ${p} lässt ${target} durch`);
    const re = new RegExp(p, flags);
    for (const denied of DENIED_TARGETS)
      if (re.test(denied)) problems.push(`Muster ${p} lässt ${denied} durch`);
  }
  for (const target of ALLOWED_TARGETS)
    if (!patterns.some((p) => SAFE_PATTERN.test(p) && new RegExp(p, flags).test(target)))
      problems.push(`kein Muster lässt ${target} durch`);
  return problems;
}

const CONF = read("tinyproxy.conf");
const FILTER = read("filter");

test("die echte Proxy-Konfiguration lässt genau die ING und die Consorsbank durch", () => {
  assert.deepEqual(egressViolations(CONF, FILTER), []);
});

/// Verstöße des Dockerfiles: Das Image muss Konfiguration und Filter nach
/// /etc/tinyproxy/ kopieren und tinyproxy genau mit dieser Konfiguration starten.
/// Leer heißt gut.
export function dockerfileViolations(dockerfile) {
  const problems = [];
  if (!/^COPY tinyproxy\.conf filter \/etc\/tinyproxy\/$/m.test(dockerfile))
    problems.push("Dockerfile kopiert tinyproxy.conf und filter nicht nach /etc/tinyproxy/");
  if (!/^CMD \["tinyproxy", "-d", "-c", "\/etc\/tinyproxy\/tinyproxy\.conf"\]$/m.test(dockerfile))
    problems.push("Dockerfile startet tinyproxy nicht mit -c /etc/tinyproxy/tinyproxy.conf");
  return problems;
}

const DOCKERFILE = read("Dockerfile");

test("das Image nutzt genau diese Konfiguration und diesen Filter", () => {
  assert.deepEqual(dockerfileViolations(DOCKERFILE), []);
});

/// Ersetzt genau eine Stelle und bricht ab, wenn sie fehlt; sonst bliebe ein
/// Gegenbeweis grün, weil die Vorlage gar nicht kaputt gemacht wurde.
function variant(text, from, to) {
  assert.ok(text.includes(from), `Vorlage enthält nicht: ${from}`);
  return text.replace(from, to);
}

test("Gegenbeweis: ein unverankertes oder zu weites Muster wird gemeldet", () => {
  for (const pattern of [
    "fints\\.ing\\.de:443",
    "^fints\\.ing\\.de:443",
    "fints\\.ing\\.de:443$",
    "^fints.ing.de:443$",
    "^fints\\.ing\\.de:443.*$",
    "^fints\\.ing\\.de:[0-9]+$",
    "^fints\\.ing\\.de$",
    "^(x)?fints\\.ing\\.de:443$",
  ]) {
    // Neben beiden richtigen Mustern, sonst meldete schon das fehlende Ziel.
    const problems = egressViolations(CONF, `${FILTER}${pattern}\n`);
    assert.ok(problems.length > 0, `nicht erkannt: ${pattern}`);
  }
});

test("Gegenbeweis: ein drittes Muster für ein anderes Ziel wird gemeldet", () => {
  // example.net steht nicht in DENIED_TARGETS: jedes Ziel außer den beiden Banken zählt.
  for (const [pattern, target] of [
    ["^example\\.org:443$", "example.org:443"],
    ["^example\\.net:443$", "example.net:443"],
  ]) {
    const problems = egressViolations(CONF, `${FILTER}${pattern}\n`);
    assert.ok(problems.some((p) => p.includes(`lässt ${target} durch`)), `nicht erkannt: ${pattern}`);
  }
});

test("Gegenbeweis: ein leerer Filter oder einer, dem eine der beiden Banken fehlt, wird gemeldet", () => {
  assert.ok(egressViolations(CONF, "# leer\n").some((p) => p.includes("kein Muster")));
  const lines = FILTER.split("\n").filter((l) => l !== "");
  for (const target of ALLOWED_TARGETS) {
    const without = lines.filter((l) => l.replaceAll("\\.", ".") !== `^${target}$`);
    assert.equal(without.length, lines.length - 1, `Filter enthält ${target} nicht genau einmal`);
    assert.deepEqual(egressViolations(CONF, `${without.join("\n")}\n`), [`kein Muster lässt ${target} durch`]);
  }
});

test("Gegenbeweis: Default allow, Filter nur auf Hosts oder andere Ports werden gemeldet", () => {
  for (const [from, to, text] of [
    ["FilterDefaultDeny Yes", "FilterDefaultDeny No", "FilterDefaultDeny"],
    ["FilterDefaultDeny Yes\n", "", "FilterDefaultDeny"],
    ["FilterURLs On", "FilterURLs Off", "FilterURLs"],
    ["FilterType ere", "FilterType fnmatch", "FilterType"],
    [`Filter "${FILTER_PATH}"`, 'Filter "/tmp/filter"', "Filter muss"],
    ["ConnectPort 443", "ConnectPort 443\nConnectPort 8443", "ConnectPort"],
    ["ConnectPort 443\n", "", "ConnectPort"],
    ["Port 8888", "Port 8888\nUpstream http proxy.example:3128", "Direktive Upstream"],
    ["Port 8888", "Port 8888\nReversePath \"/\" \"http://example.org/\"", "Direktive ReversePath"],
    ["Port 8888", "Port 8888\nkaputt", "nicht lesbar"],
  ]) {
    const bad = variant(CONF, from, to);
    assert.ok(
      egressViolations(bad, FILTER).some((p) => p.includes(text)),
      `nicht erkannt: ${to || `ohne ${from.trim()}`}`,
    );
  }
});

test("Gegenbeweis: ein Dockerfile mit anderer Konfiguration oder ohne Kopie des Filters wird gemeldet", () => {
  const COPY = "COPY tinyproxy.conf filter /etc/tinyproxy/";
  const CMD = '"-c", "/etc/tinyproxy/tinyproxy.conf"';
  for (const [from, to, text] of [
    [CMD, '"-c", "/tmp/x.conf"', "startet tinyproxy nicht"],
    [`CMD ["tinyproxy", "-d", ${CMD}]`, 'CMD ["tinyproxy", "-d"]', "startet tinyproxy nicht"],
    [COPY, "COPY tinyproxy.conf /etc/tinyproxy/", "kopiert tinyproxy.conf und filter nicht"],
    [COPY, "COPY tinyproxy.conf filter /tmp/", "kopiert tinyproxy.conf und filter nicht"],
  ]) {
    const bad = variant(DOCKERFILE, from, to);
    assert.ok(
      dockerfileViolations(bad).some((p) => p.includes(text)),
      `nicht erkannt: ${to}`,
    );
  }
});
