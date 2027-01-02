# Context map

BudgetBuddy zerfällt in sechs fachliche Bounded Contexts plus zwei Infrastruktur-Contexts; einer davon, `ynab-sync`, ist seit ynab-sync-h9s8f stillgelegt (ADR 0119).
Die Sync-Pipeline **banking-import → categorization → ledger** endet seit banking-import-h71zn im Kassenbuch; neu
(Revision 2026-09-06, ADR 0012) ist das **Kassenbuch** (`ledger`) als Mitte, in der jede
Buchung dauerhaft landet und ihre Historie behält. `ynab-sync` war dadurch beidseitig: es pushte bis ledger-cmd1j BBs Entscheidungen des Kassenbuchs nach YNAB und spiegelte bis ledger-wy10y YNABs Zustand ins Kassenbuch zurück; seit ynab-sync-h9s8f ist der Context stillgelegt, kein Code ruft YNAB (ADR 0119). Seit der Revision 2026-10-25 (ADR 0063) kommt das **Budget**
(`budgeting`) dazu: es liest die Aktivität pro Kategorie aus dem Kassenbuch; nach
YNAB schreibt es seit budgeting-tehy1 nichts (ADR 0119). Seit der Revision 2026-12-14 (ADR 0116) gibt es als sechsten
fachlichen Context die **Steckbriefe** (`factsheets`): Sie lesen Kategorie und Target aus `budgeting` und
Buchungen aus `ledger` und besitzen nur den Steckbrief.

## Contexts

### banking-import
- **Purpose:** Transaktionen aus Bankquellen holen (Comdirect via OAuth + Push-TAN;
  perspektivisch ING) und *vor* dem Buchen ins Kassenbuch beurteilen, ob sie Duplikate sind.
- **Core language:** BankTransaction, Reference (Comdirect-Dedup-Schlüssel),
  DuplicateStatus, Push-TAN.
- **Classification:** core — der zuverlässige Comdirect-Import ist ein Hauptgrund für
  die Existenz des Tools.
- **Key actors:** Roman (löst Sync aus, bestätigt TAN), Comdirect (externe Quelle).

### categorization
- **Purpose:** Geholten Transaktionen automatisch Kategorien aus BBs Kategorienliste zuordnen (die Ids stammen aus der Zeit mit YNAB) — über eine
  Regel-Engine, die im Vorbeigehen wächst — und Amazon-Order-IDs über Buchungen hinweg
  propagieren.
- **Core language:** Rule, PatternType (Contains/Exact/Regex), TargetField
  (Combined/Memo/Payee), Vorrang, Betrag einer Regel, PayeeOverride, AutoCategorized, Order-ID-Matching,
  NeedsAttention, ExternalLink.
- **Classification:** core — das regelbasierte Matching ist BBs Antwort auf YNABs
  schwaches Payee-Matching.
- **Key actors:** Roman (kategorisiert manuell, erstellt Regeln), Regel-Engine (wendet an).

### ledger *(neu, 2026-09-06)*
- **Purpose:** BBs eigenes, dauerhaftes **Kassenbuch** über alle Konten. Hält jede Buchung
  mit Herkunft und vollständiger, auditierbarer Historie. Zeigt Buchungen und Stände pro
  Konto und in der Gesamtsicht, einschließlich Konten, die YNAB nicht führen kann
  (Wertpapierkonto mit Budget-Geld, bewertet als Stückzahl mal Kurs). Wird schrittweise
  zum Ort, an dem Buchungen nachbearbeitet werden (Kategorie, Splits, Überträge).
- **Core language:** Kassenbuch, Konto, Buchung, Herkunft, Historie, Spiegel, Abweichung,
  Führung (BB-geführt / YNAB-geführt), Übertrag, Bewertung, Gesamtsicht.
- **Classification:** core — das Kassenbuch ist das Gedächtnis, das BB zum führenden
  System macht.
- **Key actors:** Roman (liest, bearbeitet nach), Frau (liest), YNAB (bis ledger-wy10y
  Spiegel-Quelle, bis ledger-cmd1j Projektionsziel), `banking-import` (Depotbestand für die Bewertung, ADR 0117).

### budgeting *(neu, 2026-10-25)*
- **Purpose:** Das **Budget**: Geld auf Kategorien zuweisen, zwischen Kategorien
  verschieben, Targets anwenden, Monat für Monat mit Vortrag. BB führt allein, seit
  budgeting-tehy1 ohne YNAB (ADR 0119). Erwartete Einnahmen lassen sich seit budgeting-sctz7
  hinterlegen (ADR 0127). Später Leihen zwischen Kategorien, Entwürfe, Targets mit Deckel.
- **Core language:** Budget (das Ganze), Kategorie (der Topf), Kategoriegruppe, Monat,
  Zu verteilen, Zuweisen, Verschieben, Aktivität, Verfügbar, Vortrag, Target, Targets
  anwenden, Budget-Bewegung, Budget-Historie, erwartete Einnahme, Leihe, Entwurf.
- **Classification:** core (bis ADR 0119 die Fähigkeit, die am stärksten an YNAB band).
- **Key actors:** Roman (verteilt, verschiebt), YNAB (bis budgeting-tehy1 Quelle der
  Targets und Ziel der Zuweisungen; der gespeicherte YNAB-Stand bis zum Anker bleibt lesbar), Kassenbuch (liefert Aktivität).

### factsheets *(neu, 2026-12-14)*
- **Purpose:** Die **Steckbriefe**: an einem Ort sehen, welche Verträge und Finanzdinge es gibt, mit Anbieter,
  Vertragsnummer, Laufzeit, Kündigungsfrist und Portal. Ein Steckbrief hängt an einer Kategorie. Der Context
  besitzt nur den Steckbrief, Kosten und Rhythmus kommen aus dem Target.
- **Core language:** Steckbrief, Art (Versicherung, Abo, sonstiger Vertrag, frei), Zustand (läuft, gekündigt,
  beendet), Anker, frühester Kündigungstermin, Kategorien ohne Steckbrief, Vertrag (Fachseite).
- **Classification:** supporting: hängt an Budget und Kassenbuch, führt kein Geld.
- **Key actors:** Roman (pflegt, schlägt nach), Lena (offen), später ein Agent (schlägt vor) und Bob (fragt ab).

### ynab-sync
- **Purpose:** Stillgelegt seit ynab-sync-h9s8f (ADR 0119). Vermittelte bis dahin in **beide Richtungen** zwischen Kassenbuch und YNAB. Push: bis banking-import-h71zn kategorisierte Transaktionen, bis ledger-cmd1j BB-Entscheidungen des Kassenbuchs nach YNAB, mit Import-ID-Dedup, bis budgeting-tehy1 die Budget-Rückschreibung. Spiegel: bis ledger-wy10y YNABs Zustand (Konten, Buchungen, Änderungen) ins Kassenbuch geholt und Abweichungen erkannt. YNAB-Client, YNAB-Ziel und Live-Tests sind mit ynab-sync-h9s8f gelöscht; gespeicherte Ereignisse mit YNAB-Herkunft bleiben in `ledger` und `budgeting` lesbar.
- **Core language:** ImportId, YnabImportStatus, YnabRejectionReason (DuplicateImportId/
  UnknownRejection), YnabTransaction, Splits/TransactionSplit, Payee/PayeeOverride,
  Transfer-Payee, YnabBudget/Account/Category, Spiegel-Lauf, Delta (alles historisch).
- **Classification:** stillgelegt seit ynab-sync-h9s8f nach ADR 0119 Punkt 8 (vorher core, Conformist gegenüber der YNAB-API).
- **Key actors:** Roman, YNAB (bis ADR 0119 externes Upstream/Downstream-System).

### infrastructure
- **Purpose:** Globally-true Technik-Belange — Stack (.NET/F#, Fable), Persistence
  (SQLite/Dapper, AES-Verschlüsselung), Transport (Fable.Remoting), SyncSession-
  Orchestrierung, Deployment (Docker/Tailscale/Portainer). BC-lokale Technik bleibt
  im jeweiligen Context.
- **Classification:** generic/supporting.
- **Key actors:** Roman (betreibt), Tailscale/Docker (Laufzeit).

### design-system
- **Purpose:** Frontend-Infrastruktur — visuelle Sprache (neon-on-dark), Token-Layer,
  das Komponenten-Inventar (`src/Client/DesignSystem/`) und die projektweiten UI-Muster
  (Sheets/Click-Commit ADR 0005, Picker ADR 0004). Hält den **Styleguide** als
  reviewbares Gate für alle UI-Arbeit.
- **Core language:** Styleguide, Token, neon-on-dark, Farbsemantik, DS-Komponente, Muster,
  Drift.
- **Classification:** supporting.
- **Key actors:** Roman (reviewt das Gate, baut UI), alle fachlichen BCs (Konsumenten).

### Künftige Contexts (Seeds, nicht angelegt)
- ~~**wealth** (Vermögen)~~: entfällt (ADR 0117, 2026-12-18). Depots sind Wertpapierkonten im Kassenbuch (`ledger`),
  das Direkt-Depot außerhalb des Budgets, der Geldmarkt-ETF im Budget; der Bestand kommt aus `banking-import`.
  Offen bleibt, ob Steckbriefe für Dinge ohne Kategorie (Depot, Hauskredit) ein Konto als Anker bekommen
  (`factsheets`).

## Relationships

- **banking-import → categorization → ledger:** Customer-supplier / Pipeline. Bank-
  Buchungen werden kategorisiert und landen dann dauerhaft im Kassenbuch (Herkunft:
  Comdirect-Import + Regel/Roman). Seit ADR 0021 (2026-09-11) endet die Pipeline im
  `ledger` (bis ledger-cmd1j weiter `→ ynab-sync`: das Kassenbuch wurde vor dem Push
  geschrieben, der Push folgte; seitdem gibt es keinen Push, ADR 0119).
- **ledger ↔ ynab-sync:** bis ledger-wy10y **Partnership** in zwei Richtungen (`ledger`
  Upstream für den Push, `ynab-sync` Upstream für den Spiegel, Herkunft: YNAB-Spiegel; die
  **Abweichung** entstand an dieser Naht). Danach blieb bis ledger-cmd1j nur der Push, als
  Server-Code ohne Aufrufer in der Produktion; seitdem gibt es keine Naht zwischen `ledger` und
  `ynab-sync` mehr (ADR 0119).
- **ynab-sync → YNAB (extern):** bis ynab-sync-h9s8f **Conformist** — BB ordnete sich der YNAB-API unter (ImportId-Dedup, Delta-Sync, Cleared-Verhalten, Transfer-Semantik). YNAB war Quelle
  (Spiegel, bis ledger-wy10y) und war bis ledger-cmd1j Ziel des Push aus dem Kassenbuch; nach YNAB
  schreibt seit budgeting-tehy1 nichts mehr, `YnabClient` ist mit ynab-sync-h9s8f gelöscht.
- **banking-import → Comdirect (extern):** **Anticorruption layer** — die rohe
  Comdirect-JSON (`RawData`) wird in das saubere `BankTransaction`-Modell übersetzt.
- **banking-import → ledger: Depotbestand** (ADR 0117): `banking-import` holt per HKWPD den Bestand eines Depots
  (rohes MT535 aus dem Sidecar, gelesen in F#) und übergibt ihn per Befehl ans Kassenbuch; Kurse kommen nur aus
  diesem Abruf, eine externe Kursquelle gibt es nicht.
- **Zwei Duplikat-Welten:** `banking-import` besitzt das *Vor-Import*-Urteil
  (DuplicateStatus); `ynab-sync` besaß bis banking-import-h71zn YNABs *eigenes* Dedup (ImportId → RejectedByYnab DuplicateImportId). Die **ImportId** war der Shared-Kernel-Begriff, der beide verband, und wird im Kassenbuch weiter als Teil der Herkunft mitgeführt.
- **Führung wandert:** Jede Fähigkeit ist entweder BB-geführt oder YNAB-geführt. Das
  Kassenbuch kennt für jede Buchung beides. Die Vision bewegt Fähigkeiten von rechts nach
  links (Nachbearbeitung, Überträge, Budget; seit ADR 0119 ist alles BB-geführt).
- **ledger → budgeting:** Customer-supplier. Das Kassenbuch liefert die Aktivität pro
  Kategorie und Monat; das Kategorie-Detail springt zurück zur Buchung. Die Kategorie ist
  in beiden Contexts dasselbe Ding (YNABs Kategorie-Id), "Vortrag" (Budget) und
  "Übertrag" (Kassenbuch) sind verschiedene Begriffe.
- **budgeting ↔ ynab-sync:** bis budgeting-tehy1 Partnership (Targets und Budget-Zustand aus
  YNAB, Zuweisungen und Targets zurück); seitdem keine Beziehung, das Budget liest nur den
  gespeicherten YNAB-Stand bis zum Anker.
- **ledger → budgeting, erwartete Einnahmen** (budgeting-sctz7, ADR 0127): ob das Geld da ist, leitet das Budget bei jedem Lesen aus den
  Buchungen des laufenden Monats ab, am Payee. `banking-import` löst nichts ein.
- **budgeting → factsheets:** Customer-supplier, `factsheets` liest nur. Aus `budgeting` kommen die
  Kategorienliste (ADR 0111) und das Target mit Betrag und Rhythmus. Die Kategorie-Id ist der Anker des
  Steckbriefs. `budgeting` kennt Steckbriefe nicht. Der Sprung von der Kategorie zum Steckbrief ist ein Link der
  Oberfläche, keine Abhängigkeit des Modells.
- **ledger → factsheets:** Customer-supplier, `factsheets` liest nur. Der Steckbrief springt zu den Buchungen
  seiner Kategorie. Buchungen sind der Beleg hinter dem Vertrag, der Steckbrief hängt nicht an ihnen.
- **factsheets → Web-Push, Paperless-ngx, Bob** (künftig): Erinnerung vor Fristende (Kanal aus ADR 0124), Dokumente am Steckbrief,
  Abfrage über `/bot/`. Eine Abfrage durch Bob wäre der erste Leseweg dort (ADR 0068 kennt nur Schreiben).
- **infrastructure** ist generic supporting für alle fachlichen Contexts.
- **design-system → alle UI-tragenden BCs** (auch `ledger` und `budgeting`): Customer-Supplier.
  Der Styleguide (`design-system-001`) ist das **Gate**; jede UI-Task hängt daran.

## Open questions
- **ING** als zweite Quelle: eigener Adapter in `banking-import` oder Comdirect-Muster
  generalisieren? (gelöst mit dem ING-Abruf, ADR 0102; der Spiegel ist entfernt)
- **Quick Add** zuerst ins Kassenbuch? *Gelöst (ADR 0021, 2026-09-11):* ja, erst
  Kassenbuch, dann Push, dann Verknüpfung (`ledger-tdnpk`). Push und Verknüpfung entfallen seit
  ledger-cmd1j (ADR 0119).
- Ob **budgeting** ein eigener Context wird oder in `ledger` aufgeht: *Gelöst (ADR 0063,
  2026-10-25):* eigener Context.
- Name und Abgrenzung des Steckbrief-Contexts: *Gelöst (ADR 0116, 2026-12-14):* `factsheets`, liest
  `budgeting` und `ledger`, besitzt nur den Steckbrief.
- **Kosten im Sammeltopf:** Trägt ein Steckbrief je einen eigenen Betrag, wenn mehrere an einer Kategorie
  hängen? Das würde Kosten aus `budgeting` nach `factsheets` ziehen. (open since 2026-12-14)
- **Deaktivierte Kategorie:** Was passiert mit ihren Steckbriefen? (open since 2026-12-14)
