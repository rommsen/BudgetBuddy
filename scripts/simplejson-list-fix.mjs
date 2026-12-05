// scripts/simplejson-list-fix.mjs
//
// Vite-Plugin für das Fable-Kompilat von Fable.SimpleJson (infrastructure-v8f6m, ADR siehe Outcome der Task).
//
// Fable.Remoting.Client serialisiert über Fable.SimpleJson. Dessen `createTypeInfo` fragt zuerst, ob ein Typ
// eine Union ist, und erst danach, ob er eine F#-Liste oder eine Option ist. Seit fable-library-js 2.3.0
// (Fable 5) meldet die Reflection Liste und Option wie unter .NET als Union (Fälle `Empty`/`Cons` und
// `None`/`Some`). SimpleJson 3.24.0 (die letzte Version) behandelt beide dann als Union: eine Liste wirft beim
// Serialisieren „Cannot find case undefined in union type“, eine leere Option geht als Text "None" an den
// Server, der mit 500 antwortet. Ohne Ausnahme geht keine Remoting-Anfrage mit Liste oder Option mehr durch.
//
// Das Plugin ergänzt im übersetzten Modul `TypeInfo.Converter` am Anfang des aktiven Musters `UnionType` die
// Ausnahme für `FSharpList`1` und `FSharpOption`1`. Beide fallen so wie mit Fable 5.0.0-alpha.13 in die Fälle
// `ListType` und `OptionType`.
// Findet es die Stelle nicht, bricht der Bau ab; ein Bau ohne das Modul bricht ebenfalls ab, damit eine neue
// SimpleJson-Version nicht still ohne die Ausnahme ausgeliefert wird.

/// Typen, die die Reflection seit fable-library-js 2.3.0 als Union meldet, SimpleJson aber eigens behandelt.
export const NOT_UNION_TYPE_NAMES = ["Microsoft.FSharp.Collections.FSharpList`1", "Microsoft.FSharp.Core.FSharpOption`1"];

const MODULE_ID = /Fable\.SimpleJson\.[^/\\]+[/\\]TypeInfo\.Converter\.fs(\.js)?(\?.*)?$/;
const UNION_PATTERN = /(function \$007CUnionType\$007C_\$007C\((\w+)\)\s*\{)/;

export function isSimpleJsonConverter(id) {
  return MODULE_ID.test(id);
}

/// Setzt die Ausnahme für Liste und Option in den Code des Moduls. Wirft, wenn die Funktion fehlt.
export function patchUnionTypePattern(code) {
  const match = UNION_PATTERN.exec(code);
  if (!match) {
    throw new Error("simplejson-list-fix: $007CUnionType$007C_$007C nicht gefunden, Fable.SimpleJson geändert?");
  }
  const param = match[2];
  const guard = `\n    if (${param} != null && ${JSON.stringify(NOT_UNION_TYPE_NAMES)}.includes(${param}.fullname)) return undefined;`;
  return code.slice(0, match.index + match[1].length) + guard + code.slice(match.index + match[1].length);
}

export default function simpleJsonListFix() {
  let patched = false;
  let isBuild = false;
  return {
    name: "bb-simplejson-list-fix",
    enforce: "post",
    configResolved(config) {
      isBuild = config.command === "build";
    },
    transform(code, id) {
      if (!isSimpleJsonConverter(id)) return null;
      patched = true;
      return { code: patchUnionTypePattern(code), map: null };
    },
    buildEnd(error) {
      if (isBuild && !error && !patched) {
        this.error("simplejson-list-fix: Modul Fable.SimpleJson TypeInfo.Converter kam nicht durch den Bau");
      }
    },
  };
}
