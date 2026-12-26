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
  `review` identifier. An optional `name` is a trimmed printable Unicode
  display label (1–80 characters) with no markup, control or line-break
  characters; absent means presentation can show the numeric identity.
  The origin and review identifier are declarations, not proof.
- `unit`: `role`, `collectible`, `starter`, `attack`, `health`,
  `craftCost`, optional `tribe` identifier; one to three ordered `ability ref`
  children and up to three `equipment ref` children. Enemy-only rows cannot be starters or own
  collectible equipment. Craft cost is explicit. Optional ordered `stats`
  children contain `level`, `attack`, and `health`: when supplied, exactly
  levels 1–30 are required, with level 1 equal to the unit's explicit anchor.
  Their absence does not invent scaling data.
- `ability`: `owner`, `effect`, `unlockLevel`; ordered `rank` children
  with `level`, `cost`, `speed`, `cooldown`, `amount`, `secondary`.
  One to five contiguous ranks; first rank costs zero. Optional `school`,
  `condition`, `conditionTribe`, and `conditionSchool` are identifier tokens;
  `hits` defaults to 1 and accepts 1–16. Absent identifiers remain unspecified.
  A token is not a runtime handler; an effect with an unimplemented condition
  remains unadmitted. The exact `summon` effect requires a positive
  `summonUnit` referencing a noncollectible unit; other effects cannot supply
  it. Summon graphs must be acyclic, with a maximum chain depth of 32 units;
  admission includes summoned-unit dependencies.
- `equipment`: same ownership and unlock/effect fields, with one to
  four ordered ranks, without speed or cooldown. This schema does not yet
  describe task-specific or bounty-specific unlock conditions.
- `treasure` and `passive`: `effect`, optional nonnegative `amount` and
  `secondary` values (at most 100000; default 0) and optional `school` token.
  A passive may specify a positive unit `owner` (zero/absent for a global
  encounter effect); every encounter referencing an owned passive must contain
  that unit. These fields do not imply an effect handler.
- `encounter`: `boss`, optional `elite` boolean (defaults false; a boss
  cannot also be elite), one to six `unit ref` children, optional
  `passive ref` children. Repeated enemy slots are valid. Optional enemy
  `level` (1–30; absent = 0) and `abilityRank` (1–5; absent = 0) are explicit
  reviewed settings. Zero means unspecified, not a fabricated level or rank.
- `bounty`: `heroic`, one or more `encounter ref` children including a
  boss, optional `treasure ref` children. Optional `prerequisiteBounty` is a
  positive existing bounty ID, with acyclic prerequisite chains of at most
  256; absent means no prerequisite. Suggested `level` (1–30, default 1) and
  optional `combatRows` (2–30, absent = 0 for explicit caller-supplied layout)
  express reviewed route parameters. Rewards and layout generation belong to
  separately tested mode logic.
- `task`: `owner` (a collectible unit) and `effect`. Optional `quota` is
  positive (absent means no runtime rule), and `coinReward` is nonnegative
  (default 0; a positive reward requires a quota). Optional positive ID filters
  `bounty`, `actor`, and `ability` must refer to existing records; the actor is
  collectible and the ability belongs to the actor or, when absent, the task
  owner. `prerequisiteTask` is a same-owner task reference, with no cycles and
  a maximum prerequisite chain of 256. Absent ID filters and prerequisite are 0.
- `team`: exactly six distinct `member` children with `unit` and
  `equipment` (zero means none); first three are starters, last three reserves.
  Optional `tier` (0–5), `preferredLevel` (0–30) and `rating` (nonnegative),
  each defaulting to 0, and optional `archetype` identifier. Non-collectible
  and another member's equipment are refused.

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

## Explicit review process (client-independent)

Do not operate on or import artifacts extracted from the game client. First
normalize independently reviewed, original-author-supplied or independently
documented public factual values into private, schema-1 manifest fragments.
Completed candidate catalogs can be structurally checked and their row
fingerprints inventoried by the review tool:

```text
dotnet run -c Release --project tools/mercenaries-review/MercenariesReview.csproj -- inventory candidate.xml
```

The inventory output is deliberately **not** an approval ledger. A separate
reviewer must check each specific candidate row, the evidence for its values,
and the absence of protected or uncertain-source material. If approved, that
reviewer records its kind, ID, digest and an evidence key (an identifier for the
review record, not source text, a file path, or an automatic approval). The
minimal ledger format is:

```xml
<mercenariesReview schema="1">
  <!-- A reviewer supplies each approved row and the real row fingerprint. -->
</mercenariesReview>
```

Approved children are empty `row` elements with exactly the attributes
`kind`, `id`, `digest` (64 hexadecimal characters), and `evidence`
(an 80-character maximum identifier token). No approval is implied by a row
being present in a candidate manifest.

The reviewer publishes the SHA-256 digest of the exact finished ledger through
an independently trusted channel. A digest copied from the candidate itself or
from an unreviewed adjacent ledger is not independent review. The optional
runtime host must obtain this trusted digest separately, then call
`MercenariesProvenanceLedger.Read(ledger, externallyTrustedSha256)` and use its
`IsApproved(row)` callback when evaluating gameplay admission. A candidate
cannot approve its own origin label, digest, or ledger.

To check or assemble an approved local candidate without the client:

```text
dotnet run -c Release --project tools/mercenaries-review/MercenariesReview.csproj -- verify candidate.xml reviewed.xml TRUSTED_SHA256
dotnet run -c Release --project tools/mercenaries-review/MercenariesReview.csproj -- assemble reviewed.xml TRUSTED_SHA256 new.xml units.xml abilities.xml zones.xml
```

The assembler takes manual, normalized XML fragments only. It refuses missing,
duplicate, unapproved, synthetic, invalid, or unsupported rows, checks combined
references, and does not overwrite an existing output. It does not interpret
the legacy C# source archive or authorize game-derived data. No production
ledger or catalog is supplied by this PR. An empty ledger approves nothing.

Fingerprints pin the full immutable parsed semantics, including origin, review
key, fidelity, all scalar values and optional fields, ordered references,
ranks, and team positions. Harmless XML formatting differences are ignored at
the row level; the ledger's bytes must match its separate trusted hash exactly.
A change to a fingerprinted field requires renewed review. If the row schema
gains new properties, update and version the fingerprint serialization.

Passing provenance does not mean a row has an implemented gameplay effect;
the mode-scoped admission registry and dependency checks still decide that.
This process does not run any game client, validate any anti-cheat data, or
prevent players editing their own local progress.

## Minimal independently verified historical facts (documentation only)

The [August 31, 2021 official launch overview](https://hearthstone.blizzard.com/en-us/news/23699737/prepare-for-mercenaries-coming-october-12)
identifies eight launch introductory grants. Their launch role grouping is
independently cross-checked against the public [October 11, 2021 patch 21.4 notes](https://hearthstone.blizzard.com/en-us/news/23732808/21-4-patch-notes)
and the role index on page 2 of the [official public guide linked there](https://bnetcmsus-a.akamaihd.net/cms/gallery/dz/DZTV63OQI11Q1633962629130.pdf).
Sources checked December 26, 2026. This is a factual reference, not a
runtime starter-grant list, not a client extraction and not a complete row:

| Launch role | Introductory roster |
| --- | --- |
| Caster | Millhouse Manastorm, Xyrella |
| Fighter | Blademaster Samuro, Rokara, Tyrande Whisperwind |
| Protector | Cariel Roame, Cornelius Roame, Grommash Hellscream |

The [published launch gameplay overview](https://hearthstone.blizzard.com/en-us/news/23707670)
also verifies the historical 6-member party, 3 active positions and ability
unlock levels 1, 5 and 15. Patch 21.4 records 51 launch mercenaries. These
documents describe the launch era only; they cannot establish a later full
roster, exact level-one values, all ranks and equipment unlocks, native
presentation IDs, or encounter/treasure/task tables. Do not infer those from
the reference numbers, and do not embed the public PDF, card art or card text.
No complete historical content row has been independently reviewed and
approved for this branch.

## Test

From the repository root:

```text
dotnet run -c Release --project tests/mercenaries-catalog/MercenariesCatalogTests.csproj
```

All records in the proof are synthetic. The suite checks the production
admission boundary, malformed manifests, ownership and reference consistency,
effect availability, fidelity warnings, and dependency isolation. It does not
test a real approved historical catalog or the game's native presentation.
