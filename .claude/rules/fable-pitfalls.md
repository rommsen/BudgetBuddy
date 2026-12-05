---
paths:
  - "src/Shared/**"
  - "src/Client/**"
  - "src/Server/**"
---

# Fable.Remoting & Feliz Pitfalls

## Fable.Remoting

### Tuple-Parameter Serialisierung
- Richtig: `serialize [| (value1, value2, value3) :> obj |]`
- Falsch: `serialize [| box value1; box value2; box value3 |]`
- Ein Tuple ist EIN Parameter, nicht N Parameter

### DateTimeOffset
- Nie `DateTimeOffset(someDateTime)` — nutzt lokale Timezone
- Immer `DateTimeOffset(date, TimeSpan.Zero)` für UTC
- Client-Input immer `.ToUniversalTime()` vor DB-Write

## Feliz

### style.lineHeight
- `style.lineHeight 1.5` erzeugt `1.5px` (nicht unitless) — nutze Tailwind `leading-*`

### prop.max
- Hat keine String-Overloads — nutze `prop.custom("max", value)`

### sprintf mit Nachkommastellen
- `sprintf "%.2f"` rundet in Fable anders als in .NET; für Beträge `System.Math.Round(x, 2).ToString("0.00")` nutzen

### Formatangaben in interpolierten Strings
- Fable 5.0.0-alpha.13 übersetzte `{ausdruck:Format}` in `$"…"` nicht: `$"{today.Month:D2}"` ergab im Client
  `"%P(D2)"`, unter .NET aber `"11"`. Die .NET-Tests blieben grün (Bug nach design-system-k6kfw, Fix af94b183: Monat
  der Übersicht als `'%P(D4)-%P(D2)-01'` an den Server).
- Seit Fable 5.21 (vite-plugin-fable 0.6.1, infrastructure-v8f6m) ergeben `D2` und `D4` im Kompilat dasselbe wie
  unter .NET. Die Regel und der Wächter bleiben, bis Roman anders entscheidet.
- Richtig: `(string x).PadLeft(2, '0')`, oder einen vorhandenen Formatierer aus `src/Shared` nehmen.
- Geprüft vom Wächter `scripts/interpolation-format-guard.mjs` über alle `.fs` in `src/Client` und `src/Shared`
  (`$"…"`, `$@"…"`, `@$"…"`, `$"""…"""`, keine Ausnahmeliste). Er läuft in `npm run test:scripts`, einzeln mit
  `npm run test:scripts -- scripts/interpolation-format-guard.test.mjs`.

### Math.Round auf decimal
- Im Fable-Kompilat rundet `Math.Round` auf decimal immer zur geraden Zahl, `MidpointRounding` wird verworfen
  (fable-library `Decimal.round` nutzt fest ROUND_HALF_EVEN). Als zweites Argument gilt der Modus sogar als
  Stellenzahl: `Math.Round(x, MidpointRounding.AwayFromZero)` rundet auf eine Nachkommastelle (budgeting-q4v8n).
- Kaufmännisch in Code, der im Client läuft (`src/Shared`, `src/Client`): `Shared.Domain.roundHalfUp`, auf Cent
  `roundHalfUp (x * 100m) / 100m`. `Math.Round` mit Modus nur in Code, der allein unter .NET läuft (`toMilliunits`).
- Auch unter .NET rundet `Math.Round` auf decimal ohne Modus zur geraden Zahl (`MidpointRounding.ToEven` ist der
  Standard): `Math.Round(1234.5m, 0)` ergibt 1234. Ein Test unter .NET fängt den halben Cent deshalb schon ab. In
  `src/Client` steht kein `Math.Round` mehr, Geldanzeige und Vorbelegung runden über `roundHalfUp` (infrastructure-k84s2).

## Fable 5 und Pakete aus der Zeit vor Feliz 3

### Pakete, die gegen Feliz 2 gebaut sind
- Ruft ein Paket per `inline` ein Feliz-Mitglied auf, das es in Feliz 3 nicht mehr gibt (`React.fragment`,
  `React.createDisposable`, `React.useCallbackRef`), übersetzt Fable 5 den Aufruf ohne Fehler und ohne Warnung zu
  `throw 1`. `dotnet build` merkt es auch nicht. So ließ `React.router` aus Feliz.Router 4.0.0 die App leer; ersetzt
  durch `src/Client/UrlRouter.fs`, die reinen Funktionen von Feliz.Router (`Router.navigate`, `Route.*`) bleiben.
- Prüfen nach jedem Paketwechsel: `grep -c "throw 1" dist/public/assets/index-*.js`. Heute 1 Treffer, der
  ungenutzte `Router.router` aus Feliz.Router.
- Aufräumen im Effekt: `FsReact.createDisposable`, `React.createDisposable` gibt es nicht mehr.

### Fable.SimpleJson (Fable.Remoting.Client) und Liste, Option
- Seit fable-library-js 2.3.0 meldet die Reflection `list` und `option` als Union. Fable.SimpleJson 3.24.0 prüft
  Union vor Liste und Option: Listen werfen beim Serialisieren, `None` geht als `"None"` an den Server (500).
- Behoben im Bau durch `scripts/simplejson-list-fix.mjs` (in `vite.config.js`). Der Bau bricht ab, wenn das Plugin
  die Stelle nicht findet. Der Beleg gegen den echten Server ist `scripts/remoting-roundtrip.test.mjs`.

## Grep-Checks

```bash
# MidpointRounding in Code, der nach JS übersetzt wird (erlaubt: toMilliunits, läuft nur unter .NET)
grep -rn 'MidpointRounding' src/Client/ src/Shared/

# Math.Round im Client (erwartet: nichts, kaufmännisch über Shared.Domain.roundHalfUp)
grep -rn 'Math.Round' src/Client/

# DateTimeOffset ohne UTC
grep -rn 'DateTimeOffset(' src/Server/ | grep -v 'TimeSpan.Zero'

# style.lineHeight (wahrscheinlich falsch)
grep -rn 'style.lineHeight' src/Client/
```
