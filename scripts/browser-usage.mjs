// scripts/browser-usage.mjs
//
// Laufzeitzählung der Browser-Tests (infrastructure-t5m2b, Iteration 2). Eine statische Zählung über
// den Quelltext ließ sich umgehen (`it(`, `describe`, Schleifen, `forEach`, `t.test(`, umbenannter
// Import). Gezählt wird deshalb, was wirklich lief:
//   - `browser-usage-hook.mjs` wird über NODE_OPTIONS in jeden Testprozess und dessen Kindprozesse
//     geladen. Startet ein Prozess einen Browser (über `child_process`, gleich aus welchem Paket) oder
//     ruft `startFrontend` auf, legt er eine Marke für die Testdatei ab, die ihn gestartet hat.
//   - `test-count-reporter.mjs` schreibt je gelaufenem Test eine Zeile mit Datei und Verschachtelung.
//   - `run-guards.mjs` prüft die Kennung jedes Blatt-Tests der markierten Dateien und meldet die Zahl
//     je Kennung (infrastructure-b3t9k). Eine feste Obergrenze gibt es nicht mehr.

import crypto from "node:crypto";
import fs from "node:fs";
import path from "node:path";

export const USAGE_DIR_ENV = "BB_BROWSER_USAGE_DIR";
export const OWNER_ENV = "BB_BROWSER_USAGE_OWNER";

/// Ein Dateipfad in seiner echten Form: Reporter und `argv` nennen dieselbe Datei sonst verschieden
/// (macOS: /var ist ein Verweis auf /private/var).
export function canonical(file) {
  const resolved = path.resolve(file);
  try {
    return fs.realpathSync(resolved);
  } catch {
    return resolved;
  }
}

/// Die Testdatei, der dieser Prozess zugerechnet wird: geerbt vom Testprozess oder die eigene Datei.
export function usageOwner(env = process.env, argv = process.argv) {
  if (env[OWNER_ENV]) return env[OWNER_ENV];
  if (env.NODE_TEST_CONTEXT && /\.test\.mjs$/.test(argv[1] ?? "")) return canonical(argv[1]);
  return null;
}

/// Startet dieser Befehl einen Browser? Playwright startet Chromium (auch `headless_shell`), Firefox
/// und WebKit (`pw_run.sh`) aus seinem Cache; erkannt wird am Namen der ausführbaren Datei, bei einer
/// Befehlszeile am ersten Wort.
export function isBrowserCommand(command) {
  if (typeof command !== "string") return false;
  // `exec` bekommt eine ganze Befehlszeile: die Datei ist dann das erste Wort. Ein Pfad mit Leerzeichen,
  // den es so gibt, bleibt ganz.
  const executable = fs.existsSync(command) ? command : command.trim().split(/\s+/)[0];
  const name = path.basename(executable);
  return /chrom(e|ium)|headless_shell|firefox|webkit|pw_run|msedge/i.test(name) || /ms-playwright/.test(executable);
}

/// Legt eine Marke ab: die Testdatei hat einen Browser oder ein Frontend gestartet.
export function markBrowserUsage(kind, env = process.env, argv = process.argv) {
  const dir = env[USAGE_DIR_ENV];
  const owner = usageOwner(env, argv);
  if (!dir || !owner) return;
  const id = crypto.createHash("sha1").update(owner).digest("hex");
  fs.writeFileSync(path.join(dir, `${id}-${kind}`), owner);
}

/// Die Testdateien mit Marke.
export function markedFiles(dir) {
  return new Set(fs.readdirSync(dir).map((f) => canonical(fs.readFileSync(path.join(dir, f), "utf8"))));
}

/// Die Blatt-Tests aus den Zeilen des Reporters, je Test Datei und Name. Ein Test mit Untertests ist
/// selbst kein Blatt, seine Untertests sind es. Suiten (`describe`) sind keine Blätter, ihre Tests schon.
export function leafTests(lines) {
  const leaves = [];
  const lastNesting = new Map();
  for (const line of lines) {
    if (!line.trim()) continue;
    const event = JSON.parse(line);
    const file = canonical(event.file ?? "");
    const parent = lastNesting.get(file) === event.nesting + 1;
    lastNesting.set(file, event.nesting);
    if (event.kind !== "test" || parent) continue;
    leaves.push({ file, name: event.name ?? "" });
  }
  return leaves;
}

/// Die Kennungen eines Browser-Tests (Doktrin Punkt 5): was er prüft, das nur der Browser kann.
export const TAGS = {
  layout: "Layout-Invarianten: seitliches Scrollen, Abschneiden, Verdecken, sticky, Viewport, Trefferflächen",
  fokus: "Fokus im echten DOM",
  tastatur: "Tastatur-Ereignisse im echten DOM",
  scroll: "Scrollen und Scrollposition",
  fable: "gilt nur im Fable-Kompilat (Dezimalrechnung, Datumsformate, Netzfehler des Remoting-Proxys)",
  worker: "Verhalten des Service Workers im gebauten Stand (Routen, respondWith, Cache)",
  flow: "der eine Happy Path eines Nutzerflusses aus FLOWS",
};

/// Die Nutzerflüsse mit je einem Happy Path im Browser (`[flow:<name>]`). Ein neuer Flow ist eine neue
/// Zeile hier; je Flow läuft höchstens ein Test.
export const FLOWS = {
  "papier-einordnen": "Im Kassenbuch beim Direkt-Depot den Tab Positionen öffnen, die Position mit Marke „neu“ wählen und im Dialog „Neues Papier im Depot“ „Neues Budget-Konto“ wählen; der Dialog schließt und das neue Konto steht in der Seitenleiste unter „Budget“.",
  "durchgehen": "Am Handy über Jetzt durchgehen ein Duplikat verwerfen, ohne Kategorie nach rechts wischen (die Karte bleibt, „Erst Kategorie wählen“ unter dem Knopf), eine Kategorie wählen, per Wisch bestätigen und bei Alles geprüft ankommen.",
  "fragen-an-dich": "Am Handy auf Lenas Gerät in Zu tun „Fragen an dich“ öffnen, zur ersten Frage ein Memo schreiben und sie erledigen, die zweite per Wisch erledigen, die dritte an Roman zurückgeben und beim Ende ankommen.",
  "report": "Die Reports über die Navigation öffnen, den Zeitraum mit ‹ verschieben und im Menü „Letzte 12 Monate“ wählen, eine Kategorie abwählen und eine Gruppe auf- und zuklappen.",
  "report-gruppen": "Mit dem Schalter im Kopf alle Gruppen des Reports aufklappen und wieder zuklappen; der Knopf ist per Tastatur erreichbar und sagt seinen Stand über den Namen.",
  "report-buchungen": "Am PC einen Monatsbetrag im Report anklicken, die Buchungen im Panel sehen, eine andere Zelle wählen, mit „Im Kassenbuch zeigen“ das gefilterte Kassenbuch öffnen und mit Zurück auf die Reports kommen.",
  "vermoegen": "In den Reports den Tab Vermögen öffnen, einen früheren Monat anklicken, mit „Heute zeigen“ zurück, neu laden und ein Konto im Kassenbuch öffnen; Zurück führt auf den Tab.",
  "ausgabenentwicklung": "In den Reports den Tab Ausgabenentwicklung öffnen, neu laden, am PC eine Kategorie wählen, aus dem Panel ihre Buchungen im Kassenbuch zeigen und mit Zurück auf den Tab kommen.",
  "steckbrief": "Auf der Seite Steckbriefe aus dem Eingangskorb mit „+ Steckbrief“ einen Steckbrief anlegen, speichern und die neue Karte in der Übersicht sehen.",
  "steckbrief-verzahnt": "Am Handy vom Kategorie-Detail im Budget zum Steckbrief, von dort zu den Buchungen der Kategorie im Kassenbuch und zweimal zurück bis ins Budget.",
  "navigation": "Die fünf Orte über Leiste (Handy), Rail (Tablet) und Seitenleiste (PC) erreichen, ein Konto aus der Seitenleiste öffnen und über das Zahnrad in die Einstellungen.",
  "geld-zuweisen": "Am Handy eine Kategorie wählen, einen Betrag zuweisen und zur nächsten springen.",
  "minus-ausgleichen": "Am Handy über „Ausgleichen“ in Zu tun das Sheet Minus ausgleichen öffnen, eine Zeile per „Rest“ und eine per Eingabe mit „Weiter“ füllen, zurücknehmen und über „Rückgängig“ zurückholen.",
  "geld-verschieben": "Am Handy Geld von einer Kategorie an eine andere abgeben und über „Rückgängig“ in der Zeile zurückholen.",
  "targets-anwenden": "Am Handy über das Feld Targets anwenden der Leiste Monatserster die Vorschau öffnen, eine Zeile abwählen und anwenden.",
  "target-aendern": "Am Handy im Tab Target den Betrag eines Targets ändern und speichern.",
  "targets-pruefen": "Am Handy über das Feld Targets prüfen der Leiste Monatserster die Seite öffnen, bei Gibst du mehr aus einen Vorschlag übernehmen und zurück zur Budget-Seite.",
  "budget-zur-buchung": "Aus einer Kategorie im Budget in eine Buchung im Kassenbuch springen und zurück.",
  "kategorien-neu-laden": "Nach einem Ladefehler im Kategorie-Picker die Kategorien erneut laden.",
  "buchung-erfassen": "Im Kassenbuch am Handy über + Buchung eine Buchung mit einem Zuletzt-Chip erfassen.",
  "uebertrag-bb-konto": "Im Kassenbuch am Handy über + Buchung einen Übertrag auf ein BB-eigenes Konto anlegen und auf einem Konto außerhalb des Budgets eine Buchung ohne Ziel.",
  "konto-wechseln": "Im Kassenbuch am Handy das Konto wechseln.",
  "kategorie-aendern": "Die Kategorie einer Buchung ändern und rückgängig machen.",
  "payee-aendern": "Im Buchungs-Detail am Handy den Payee ändern und rückgängig machen.",
  "aufteilen": "Eine Buchung aufteilen, mit Übertrag, und rückgängig machen.",
  "barabhebung-aufteilen": "Einen Teil einer Buchung als Barabhebung aufs Bar-Konto übertragen.",
  "buchung-pruefen": "Eine Buchung als geprüft markieren, am PC an der Zeile, am Handy per Wisch.",
  "pruefliste-abarbeiten": "Die letzte Buchung unter Zu prüfen prüfen, danach steht Alles geprüft.",
  "rueckfrage": "Am PC zu einer Buchung Lena fragen und zurücknehmen, dann mit drei Nutzern Max über die Auswahl fragen.",
  "mehrfachauswahl": "Am Handy Buchungen auswählen, alle wählen und die Auswahl aufheben.",
  "abrufen": "Über Abrufen mit Push-TAN abrufen und das Ergebnis lesen.",
  "consors-tan": "Am Handy im Sheet Abrufen an der Zeile Consors „TAN eingeben“ antippen, in der Karte Consors nach einem Neuladen die TAN eingeben, das Depot speichern.",
  "regel-aus-buchung": "Am Handy aus einer Buchung im Kassenbuch eine Regel anlegen, vorbelegt mit Payee und Kategorie, danach steht wieder die Buchung da.",
  "erwartete-einnahme": "Am Handy an einem Eingang im Kassenbuch „Jeden Monat erwarten“ wählen, Name und Tag anpassen, speichern und zurück an der Buchung „Wird jeden Monat erwartet“ lesen.",
  "zugangsdaten-speichern": "In den Einstellungen Zugangsdaten speichern.",
  "nach-ohne-ynab": "Übersicht, Abruf-Karte, Kassenbuch, Budget und Einstellungen öffnen, nirgends steht YNAB außer in der Herkunft alter Ereignisse, und das Konto für Neue Buchung ändern.",
  "buddy-runde": "Am PC den Zeiger eine Sekunde auf Buddys Kopf in der Seitenleiste ruhen lassen, Buddy fliegt eine Runde, die Seite bleibt bedienbar, danach steht der Kopf wieder in der Kachel.",
  "buddy-handy": "Am Handy den Finger eine Sekunde auf „Übersicht“ in der Leiste halten, Buddy fliegt eine Runde und landet wieder im Kopf der Leiste; ein kurzer Tipp führt zur Übersicht.",
  "buddy-deploy": "Am PC und am Handy die App nach einem Deploy laden, Buddy fliegt einmal vorbei, beim nächsten Laden nicht mehr.",
  "buddy-wechsel": "Am PC ändert sich der Budgetstatus, Buddys Kopf kommt aus der Kachel, tauscht das Gesicht und steht damit wieder in der Kachel, auch nach einem Flug.",
  "wer-bist-du": "Am Handy ohne gemerkten Nutzer Lena wählen, nach dem Neuladen nicht mehr gefragt werden, in den Einstellungen auf Roman wechseln (gilt auch im zweiten Tab), einen Nutzer umbenennen.",
  "nachrichten": "Am Handy in den Einstellungen die Nachrichten für dieses Gerät einschalten, eine Testnachricht senden und wieder ausschalten.",
  "design-system-export": "Das Design-System als Bundle exportieren.",
};

const TAG_PREFIX = /^\[([^\]]*)\] (?=\S)/;
const FLOW_NAME = /^flow:([a-z0-9]+(?:-[a-z0-9]+)*)$/;

/// Die Kennung am Anfang eines Testnamens: `{ tag }` oder `{ tag: "flow", flow }`, sonst null. Ungültig
/// sind ein Name ohne Kennung, eine unbekannte Kennung, eine Kennung nicht am Anfang, `[flow:]` ohne
/// Namen und eine zweite Kennung direkt hinter der ersten.
export function testTag(name) {
  const match = TAG_PREFIX.exec(typeof name === "string" ? name : "");
  if (!match) return null;
  if (name.slice(match[0].length).startsWith("[")) return null;
  const tag = match[1];
  const flow = FLOW_NAME.exec(tag);
  if (flow) return { tag: "flow", flow: flow[1] };
  return tag !== "flow" && Object.hasOwn(TAGS, tag) ? { tag } : null;
}

/// Die Blatt-Tests der markierten Dateien.
export function browserLeaves(leaves, marked) {
  return leaves.filter((leaf) => marked.has(leaf.file));
}

/// Verstöße gegen die Kennungsregel: fehlende oder unbekannte Kennung, Flow außerhalb der Liste, zwei
/// Tests für denselben Flow (auch über Dateien hinweg). Leer, wenn alles stimmt.
export function tagViolations(leaves, flows = FLOWS) {
  const where = (leaf) => `${path.basename(leaf.file)}: "${leaf.name}"`;
  const violations = [];
  const byFlow = new Map();
  for (const leaf of leaves) {
    const parsed = testTag(leaf.name);
    if (!parsed) {
      violations.push(`${where(leaf)} hat keine gültige Kennung (${Object.keys(TAGS).map((t) => (t === "flow" ? "[flow:<name>]" : `[${t}]`)).join(", ")})`);
    } else if (parsed.tag === "flow") {
      if (!Object.hasOwn(flows, parsed.flow)) violations.push(`${where(leaf)}: Flow "${parsed.flow}" steht nicht in FLOWS (scripts/browser-usage.mjs)`);
      byFlow.set(parsed.flow, [...(byFlow.get(parsed.flow) ?? []), leaf]);
    }
  }
  for (const [flow, tests] of byFlow) {
    if (tests.length > 1) violations.push(`Flow "${flow}" hat ${tests.length} Tests, erlaubt ist einer: ${tests.map(where).join("; ")}`);
  }
  return violations;
}

/// Zahl der Browser-Tests je Kennung und Summe. Alle Flows zählen unter `flow`, ungültige Namen unter
/// `ohne`.
export function tagSummary(leaves) {
  const counts = {};
  for (const leaf of leaves) {
    const tag = testTag(leaf.name)?.tag ?? "ohne";
    counts[tag] = (counts[tag] ?? 0) + 1;
  }
  return { counts, total: leaves.length };
}

/// Die Zeile im Gate: "Browser-Tests je Kennung: layout 2, flow 1, Summe 3".
export function summaryLine({ counts, total }) {
  const order = [...Object.keys(TAGS), "ohne"].filter((t) => counts[t]);
  return `Browser-Tests je Kennung: ${order.map((t) => `${t} ${counts[t]}`).join(", ")}${order.length ? ", " : ""}Summe ${total}`;
}
