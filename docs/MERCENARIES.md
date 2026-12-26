# Offline Mercenaries integration (experimental draft)

Mercenaries is a separate local game mode, not an extension of the normal card
pool or an online service. This branch now contains the native save and
combat coordinator, a client-independent presentation controller, and an
**opt-in experimental text interface** connected to the existing Modes menu.
It does not ship the standalone plugin, historical client data, or a
production content catalog. It is deliberately disabled by default.

## Implemented mode systems

- **Native profile:** save schema V30 (V29 saves upgrade with a byte-exact
  .v29.bak backup). Collection, local economy, Village, daily visitors,
  Training Grounds, tasks, Bounties, and Fighting Pit share one profile.
  V29 and earlier readers must not reopen and save V30; the existing
  launcher checks the payload's save schema. A fight/result token belongs
  to one open save and one pending fight. Interrupted fights recover without
  minting duplicate rewards; a disposed profile cannot settle a delayed
  callback. Debug-tainted fights suppress permanent progression; the full standalone F8 UI is not ported.
- **Collection:** ownership and crafting, explicit XP thresholds and prices,
  level-gated ability ranks, exact one-rank upgrades, equipment, saved parties,
  and per-mercenary bounty/task unlock evidence. Claiming a prerequisite
  task unlocks the next reviewed task in a chain.
- **Bounties:** deterministic route generation with admitted IDs, normal
  and elite encounters, explicit prerequisite clears, reviewed route length,
  boss settlement and run-scoped treasure selection. An explicit encounter level/rank overrides the original local PvE enemy rank brackets; independently reviewed 30-level unit stat curves are used when present. Summoned units inherit the summoner level and use their own admitted stats. Pending offers persist
  with their exact identity, and stale selection/skip is refused. The generic
  treasure rules support ranks; the manifest adapter currently uses rank-one
  explicitly implemented effects. Actual historical layouts/reward amounts
  are not inferred. Daily visitors use deterministic local dates and a
  filtered admitted/owned roster; accepted quests survive the next day and
  award their stored coin reward once on the required normal bounty clear.
- **Combat:** an independent state machine with manual party nomination,
  deployment/reserve replacement, queued abilities, lower speed first,
  seeded tie order, role advantage, retaliation, targeting, cooldowns,
  statuses, summons, target adjacency, multi-hit, spell schools, tribe and
  earlier-ally combo conditions, school power/resistance/weakness, attack
  debuffs, bleeding, poison, cleanse and bounded passive reactions. The
  catalog adapter maps exact supported keys, rejects unknown conditions
  and applies owner-specific enemy passives. Actual engine outcomes settle
  the profile. Generic AI is deterministic and can break a shield rather
  than stall. This is not every original card-specific interaction.
- **Fighting Pit:** local six-member teams, rating/placement, historical
  recent-opponent avoidance, explicit team tier/archetype/preferred level,
  learned local opponent rating, and ability/equipment rank matching using
  all six member levels. The optional local stat curve is an approximation,
  not a retail stat table. With explicit local season rules, season rewards
  and rollover are atomic and duplicate-protected. No online matchmaking.
- **Village:** local supplies/coins/packs, independently approved pack
  weights, duplicate-aware pack opening, item receipts, portraits,
  offers, buildings and bounty reward payouts, Renown conversion and
  gated Mythic rank purchases. All prices/rolls/rewards use explicitly
  reviewed local rules. The standalone reference did not implement Mythic
  Boss Rush combat; the rank and economy foundation here does not claim
  either the full Boss Rush mode or actual Mythic modifier effects in battle.

## Opt-in presentation

When an independently reviewed catalog is available, the experimental Modes
entry exposes a text interface for collection, party editing, Training
Grounds, personal tasks, daily offers, Village, Bounties, treasure choices,
manual combat and local Fighting Pit. Native menu registration uses the
installed client's existing Mercenaries display row without exporting it.
The interface deliberately does not send retail Village or combat packets
and does not recreate native animations, card art, transport or the retail
Mercenaries scene. Actual in-client selection, drawing, mouse input, scene
transitions and Windows/Mono compatibility are **not yet live verified**.

Configuration (BepInEx plugin's `Mercenaries` section):

- `EnableLocalPresentation`: false by default.
- `ReviewedManifestPath`, `ReviewLedgerPath`, and
  `TrustedReviewLedgerSha256`: explicit local inputs, with a digest supplied
  independently by the reviewer of those records (see
  [catalog admission](MERCENARIES-CATALOG.md)). Do not trust a digest
  self-generated from an unreviewed ledger or copy a client export.
- `LocalXpThresholds`: explicit cumulative local thresholds beginning with
  zero. Training, daily visitors and Pit seasons have separate optional local
  rule settings; none are presented as historical retail values.
- `ReviewedVillageRulesPath` and `TrustedVillageRulesSha256`: optional
  independently reviewed local economy rules with explicit IDs, prices,
  rewards and pack weights. Unconfigured actions stay unavailable.

Reviewed optional display names are used in the text interface; absent names fall back to mode-local IDs. There is no shipped trusted pin or globally admitted content dataset.
If there is no valid reviewed roster and encounter or opposing team, the
mode entry remains unavailable. A standalone binary, extracted data table
or merely labeling a manifest "Original" cannot bypass content admission.

## Historical fidelity and remaining work

Enemy Mercenaries and other Bounty creatures may have passive effects
different from the original Hearthstone implementation. Offline XP, coins,
training acceleration, rating, stat curves and enemy AI are local
approximations. Exact historical card interactions, historical roster,
equipment, task, encounter, treasure and curated AI team definitions, and
the full client Village/collection/board animation transport are still
not delivered or verified. The separate standalone build's reported
122 mercenaries, 144 bounties, 296 treasure records and 301 AI teams are
reference scope only, not active content counts in this branch.

The supplied editable archive mixes original gameplay logic with extracted
or uncertain-origin data. Only independently reviewed original code and
admissible content may join upstream. The reviewer tool inventories complete
parsed row fingerprints and accepts only a separately pinned reviewed ledger;
it cannot certify its own input. Public factual evidence is documented
separately without pretending that a partial launch roster verifies all
ability ranks, encounter layouts or reward data.

## Verification

From the repository root:

```text
python3 tests/run.py --suite mercenaries-combat --suite mercenaries-catalog --suite mercenaries-bounty --suite progression
```

The progression executable also has a targeted
`--mercenaries-profile-only` entry point. Regression checks use synthetic
content and real local XML save transactions; no client files are required.
The presentation controller is verified client-independently. The actual
client overlay and native Modes interaction require a supported live client
test before enabling by default or claiming a fully playable release.
