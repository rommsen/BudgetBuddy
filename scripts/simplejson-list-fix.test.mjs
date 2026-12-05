// scripts/simplejson-list-fix.test.mjs
//
// Das Vite-Plugin aus scripts/simplejson-list-fix.mjs (infrastructure-v8f6m). Die Wirkung im echten Kompilat
// gegen den echten Server prüft scripts/remoting-roundtrip.test.mjs; hier steht, dass das Plugin das richtige
// Modul trifft, die Ausnahme vor die Union-Prüfung setzt und laut wird, wenn es die Stelle nicht findet.
//
// Braucht keinen Browser und keinen Vite-Build.

import { test } from "node:test";
import assert from "node:assert/strict";
import simpleJsonListFix, { isSimpleJsonConverter, patchUnionTypePattern } from "./simplejson-list-fix.mjs";

// So übersetzt Fable 5.21 das aktive Muster `UnionType` aus Fable.SimpleJson 3.24.0 (gekürzt).
const FABLE_OUTPUT = `export function $007CUnionType$007C_$007C(t) {
    if (isUnion(t)) {
        return map((info) => name(info), getUnionCases(t));
    }
    else {
        return undefined;
    }
}`;

function unionPattern(code) {
  const isUnion = (t) => Array.isArray(t.cases);
  const map = (f, xs) => xs.map(f);
  const name = (info) => info;
  const getUnionCases = (t) => t.cases;
  // eslint-disable-next-line no-new-func
  return new Function("isUnion", "map", "name", "getUnionCases", `${code.replace("export ", "")}; return $007CUnionType$007C_$007C;`)(
    isUnion,
    map,
    name,
    getUnionCases,
  );
}

test("das Modul TypeInfo.Converter aus Fable.SimpleJson wird erkannt, andere nicht", () => {
  assert.equal(isSimpleJsonConverter("/w/src/Client/fable_modules/Fable.SimpleJson.3.24.0/TypeInfo.Converter.fs"), true);
  assert.equal(isSimpleJsonConverter("C:\\w\\fable_modules\\Fable.SimpleJson.3.25.0\\TypeInfo.Converter.fs.js"), true);
  assert.equal(isSimpleJsonConverter("/w/src/Client/fable_modules/Fable.SimpleJson.3.24.0/Json.Converter.fs"), false);
  assert.equal(isSimpleJsonConverter("/w/src/Client/fable_modules/Thoth.Json.10.0.0/TypeInfo.Converter.fs"), false);
});

test("nach dem Patch gelten Liste und Option nicht mehr als Union, andere Unions schon", () => {
  const before = unionPattern(FABLE_OUTPUT);
  const after = unionPattern(patchUnionTypePattern(FABLE_OUTPUT));
  const list = { fullname: "Microsoft.FSharp.Collections.FSharpList`1", cases: ["Empty", "Cons"] };
  const option = { fullname: "Microsoft.FSharp.Core.FSharpOption`1", cases: ["None", "Some"] };
  const sort = { fullname: "Shared.Domain.LedgerSortField", cases: ["SortByDate", "SortByAmount"] };

  // Gegenbeweis: ohne Patch hält das Muster Liste und Option für Unions (der Fehler im Fable-5-Kompilat).
  assert.deepEqual(before(list), ["Empty", "Cons"]);
  assert.deepEqual(before(option), ["None", "Some"]);

  assert.equal(after(list), undefined);
  assert.equal(after(option), undefined);
  assert.deepEqual(after(sort), ["SortByDate", "SortByAmount"]);
});

test("fehlt das Muster im Modul, bricht der Patch laut ab", () => {
  assert.throws(() => patchUnionTypePattern("export function anders(t) { return t; }"), /nicht gefunden/);
});

test("ein Bau, in dem das Modul nie durchkam, bricht ab; der Dev-Server nicht", () => {
  const errors = [];
  const ctx = { error: (message) => errors.push(message) };

  const build = simpleJsonListFix();
  build.configResolved({ command: "build" });
  build.buildEnd.call(ctx, undefined);
  assert.equal(errors.length, 1);

  const patchedBuild = simpleJsonListFix();
  patchedBuild.configResolved({ command: "build" });
  patchedBuild.transform(FABLE_OUTPUT, "/w/fable_modules/Fable.SimpleJson.3.24.0/TypeInfo.Converter.fs");
  patchedBuild.buildEnd.call(ctx, undefined);
  assert.equal(errors.length, 1, "nach dem Patch kein Fehler");

  const serve = simpleJsonListFix();
  serve.configResolved({ command: "serve" });
  serve.buildEnd.call(ctx, undefined);
  assert.equal(errors.length, 1, "im Dev-Server kein Fehler");
});
