# Mercenaries content admission

This component is a client-independent catalog boundary for a future offline
Mercenaries mode. It does not contain a playable historical roster or an
encounter database, and it does not add cards to the normal game's collection.

## Manifest v1

`MercenariesContentCatalog.Read(Stream)` accepts a bounded, data-only XML
manifest. The caller owns the stream. There are no imports, resolved paths,
external entities, embedded assets, or unknown attributes.

- Root: `mercenaries`, with `schema="1"`.
- Every row: positive integer `id` scoped by kind, `origin`
  (`Original`, `ReviewedPublicFacts`, or `Synthetic`), `fidelity`
  (`Implemented`, `Approximation`, or `Unsupported`), and a short
  `review` identifier. The origin and review identifier are declarations, not proof.
- `unit`: `role`, `collectible`, `starter`, `attack`, `health`,
  `craftCost`; one to three ordered `ability ref` children and up to three
  `equipment ref` children. Enemy-only rows cannot be starters or own
  collectible equipment. Craft cost is explicit.
- `ability`: `owner`, `effect`, `unlockLevel`; ordered `rank` children
  with `level`, `cost`, `speed`, `cooldown`, `amount`, `secondary`.
  One to five contiguous ranks; first rank costs zero.
- `equipment`: same ownership and unlock/effect fields, with one to
  four ordered ranks, without speed or cooldown. This schema does not yet
  describe task-specific or bounty-specific unlock conditions.
- `treasure` and `passive`: `effect`; no implicit handler.
- `encounter`: `boss`, one to six `unit ref` children, optional
  `passive ref` children. Repeated enemy slots are valid.
- `bounty`: `heroic`, one or more `encounter ref` children including a
  boss, optional `treasure ref` children. Route layout and rewards belong
  to separately tested mode logic, not to this manifest.
- `task`: `owner` (a collectible unit) and `effect`.
- `team`: exactly six distinct `member` children with `unit` and
  `equipment` (zero means none); first three are starters, last three
  reserves. Non-collectible and another member's equipment are refused.

Owner references must agree with each unit's named abilities/equipment.
Rank gaps, duplicate identities, dangling references, invalid numbers,
unexpected nested content, and ambiguous loadouts are errors. The
catalog's parsed rows and data lists are immutable.

## Admission

`MercenariesContentAdmission.Evaluate` requires two host-supplied checks:
independent provenance review of each immutable row, and an explicit
mode-scoped effect implementation check for the pair (kind, effect).
A declaration in XML cannot satisfy either check on its own. Unsupported
or unreviewed rows do not become playable; a dependency that fails
admission also blocks the containing unit, task, team, encounter or bounty.
There is no substitution of unknown abilities, equipment, or passive effects.
A missing enemy passive blocks its encounter and bounty without blocking
unrelated content.

Approximate admitted rows produce fidelity warnings that travel through
dependency decisions. These are mechanics designed for offline play, not a
claim of exact original encounter data. Enemy passive effects in particular
may differ from historical gameplay.

For bootstrapping a profile or building local opponents, use the admitted
starter, bounty, and team lists, and check admission again for each selected
unit and loadout. The catalog neither grants ownership nor manufactures
content. Synthetic records are always denied by the production evaluator.
An explicitly test-only entry point is compiled only by the Mercenaries
proof projects.

Do not commit client-derived data, generated client tables, client files,
assets or data from uncertain sources. A public fact's proposed use needs
independent provenance review before it joins a production catalog.

## Test

From the repository root:

```text
dotnet run -c Release --project tests/mercenaries-catalog/MercenariesCatalogTests.csproj
```

All records in the proof are synthetic. The suite checks the production
admission boundary, malformed manifests, ownership and reference consistency,
effect availability, fidelity warnings, and dependency isolation. It does not
test a real approved historical catalog or the game's native presentation.
