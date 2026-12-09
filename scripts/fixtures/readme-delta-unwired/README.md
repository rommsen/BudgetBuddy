# ledger

Gekürzter Auszug der ledger-README vor ledger-s2f8v, Fixture für scripts/readme-delta-check.test.mjs.
**Betrag eines Übertrags** trägt den Ablehnungsgrund für den Betrag ein zweites Mal (wie im Original, wo er für
ganze Überträge stehen bleibt): ein ALT der Handänderungen ist keine Quelle für Prüfung 7.

## Ubiquitous language
- **Split-Zeilen-Übertrag**: ein Übertrag, den YNAB als Zeile innerhalb einer
  Split-Buchung führt (im Kassenbuch `SplitTarget.ToTransfer`), nicht als zwei vollständige
  Buchungen. Eine Buchung kann null bis n solcher Zeilen tragen. Die Zeile wird über YNABs
  Subtransaction-Id adressiert, nicht über ihre Position. Nur die Split-Seite trägt die
  Fremd-Id der Gegenbuchung (`transfer_transaction_id` der Zeile), die Gegenbuchung selbst
  trägt keine Rückreferenz (ADR 0046).
- **Split-Übertrags-Verknüpfung**: die aufgelöste Beziehung einer Split-Zeile zur
  Kassenbuch-Buchung ihrer Gegenseite: `Entry.SplitTransferCounterparts`, eine `Map` von
  Subtransaction-Id auf Buchungs-Id. Unabhängig von `Entry.TransferEntryId` (Übertrag auf
  Buchungsebene); beide schließen sich nach YNABs Regel aus, das Kassenbuch erzwingt es
  nicht (ADR 0046).
- **Übertrag (Paar)** (ledger-g6x1m, ADR 0113): zwei gleichrangige Buchungen in zwei Konten, gegenseitig über
  `TransferEntryId` verknüpft. Als andere Seite zählt nur eine lebende, ungeteilte Buchung, die zurück auf die Seite
  zeigt (`wholeTransferPartner`); die Gegenbuchung einer Split-Zeile gehört nicht dazu, Übertragszeilen im Split
  folgen mit ledger-s2f8v.
- **Andere Seite nachführen** (ledger-g6x1m, ADR 0113): kennt BB die andere Seite nicht, lehnen Ziel wechseln und
  Aufheben mit „BB kennt die andere Seite dieses Übertrags nicht.“ ab (`transferPartnerUnknownReason`), an der
  Gegenbuchung einer Übertragszeile im Split Ziel wechseln und Aufheben mit `splitTransferWithoutYnabReason`, der
  Betrag mit `amountTransferUnlinkedReason`; das gleiche Ziel bleibt auch dann `CategoryUnchanged`.
- **Betrag eines Übertrags** (ledger-g6x1m): an einem ganzen Übertrag ohne bekannte andere Seite lehnt BB eine
  Betragsänderung mit `amountTransferUnlinkedReason` ab.

## Key commands
- *KategorieÄndern*: setzt die Kategorie; ohne YNAB-Ziel lehnt der Befehl die Gegenbuchung einer Übertragszeile im
  Split mit `splitTransferWithoutYnabReason`, ab.
