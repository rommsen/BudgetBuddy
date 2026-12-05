## ADRs scoped to this BC

<!-- adr-local:start -->
- **0110** — Die Duplikatprüfung des Abrufs läuft gegen alle Buchungen des Kassenbuch-Kontos, die im Kontostand zählen. Bis zum Umstieg im Januar 2027 rechnet sie im Schatten neben YNAB, Abweichungen stehen in `import_duplicate_comparisons`. Danach ist ADR 0093 Punkt 8 aufgehoben. — `decisions/0110-duplikatpruefung-gegen-das-kassenbuch-zuerst-im-schatten.md`
- **ADR 0105**: NFC im ING-Importschlüssel über eine feste Tabelle (lateinische Buchstaben mit einem diakritischen Zeichen), weil Server-Container und Testlauf ohne ICU laufen und String.Normalize dort nichts tut. Teil der Zeile v1, Erweiterung nur mit v2.
<!-- adr-local:end -->

## Research touching this BC

<!-- research-local:start -->
- **ing-fints-anbindung-2026-11-06** — Lesezugriff auf ING-Konten (Girokonto und Extra-Konto) per FinTS 3.0 PIN/TAN — 2026-11-06 — `../../research/ing-fints-anbindung-2026-11-06.md`
- **comdirect-kreditkarten-transaktionen-2026-08-04** — Programmatischer Zugriff auf comdirect Kreditkarten-Transaktionen (Visa/Mastercard) — 2026-08-04 — `../../research/comdirect-kreditkarten-transaktionen-2026-08-04.md`
<!-- research-local:end -->

## Concepts (opt-in synthesis pages)

<!-- concepts:start -->
<!-- concepts:end -->


## Pointers

- BC README (ubiquitous language, invariants): `README.md`
- Task board (tasks by status) for this BC: `../../../board/banking-import/INDEX.md`
