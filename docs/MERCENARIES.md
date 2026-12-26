# Native Mercenaries integration (draft)

The current branch contains a mode-isolated, headless implementation of the
offline Mercenaries gameplay foundation. Unlike the separate standalone build,
it writes through the native SoloStone profile transaction layer. It does not
activate the Mercenaries menu, ship a historical content manifest, or replace
the regular Hearthstone engine.

## Current native components

- Optional, versioned Mercenaries save state, backed by the regular profile
  snapshot and atomic commit. A battle token belongs to one open save and one
  pending fight. Reopen/recovery clears an interrupted marker; no duplicate
  grant, partial payout, or ladder event is produced.
- Collection ownership and crafting, catalog-supplied XP thresholds, ability
  ranks, equipment, saved teams, and per-mercenary bounty/task unlock evidence.
  Training sessions are persisted and bounded by admitted local training rules;
  a completed bounty may accelerate training. Personal tasks advance through
  matching observed actions and win/clear receipts from successful non-debug
  Bounty encounters. No debug progress is paid.
- Deterministic branching bounty route generation, normal/elite/final nodes,
  explicit admitted encounter identities, optional run-scoped treasure offers,
  persisted offer identity, valid selection/skip and rank changes. The catalog
  must explicitly supply all layout and supported-effect information. No
  historical utility nodes or encounter populations are inferred.
- An independent Mercenaries combat state machine: nomination/deployment,
  reserve replacement, queued abilities, lower speed first, seeded tie order,
  role advantage, attack retaliation, cooldowns, targeting, status effects,
  damage/heal/buffs, generic deployment/death/end-turn passives, summons, and a
  deterministic local AI. Actual completed engine results drive settlement;
  synthetic test definitions never serve as retail content.
- The offline Fighting Pit: a six-member owned party against an admitted local
  AI team, bounded Elo-style rating with placements, recent-team avoidance,
  history, wins/losses/draws/concedes and local five-win chest pacing. Rating,
  rewards and result share one profile transaction. No online matchmaking.
- A strict catalog boundary (see [content admission](MERCENARIES-CATALOG.md))
  denies unknown, unreviewed, unsupported and production-synthetic records.
  An internal coordinator joins the admitted roster, map, match engine, task
  event stream, treasure and settlement. The existing client presentation has
  not yet been wired to this coordinator. Backward save-version compatibility
  needs an explicit release decision before activation: an older binary might
  discard an unknown optional Mercenaries XML element when saving.

The initial adapter supports explicit generic ability keys for strike, damage,
area damage, healing, stat buffs, shield, freeze/root/taunt/stealth and speed
changes. It supports stat-grant equipment and two simple start-of-battle
passive/treasure effects (taunt and shield). The individual combat library has
a wider generic vocabulary than this manifest adapter. Unknown effects are
not substituted, including enemy passives. The adapter's initial treasure
configuration is rank one and universally eligible; the independent treasure
rules and native persistence support ranked/recipient-specific choices where
reviewed local rules are supplied. The route supports explicitly provided
elites. The current AI opponent adapter uses the team's base admitted stats,
not the reference build's full level-aware opposition and curated team tiers.

## Historical fidelity and scope

Enemy Mercenaries and other Bounty creatures may have passive effects
different from the original Hearthstone implementation. Offline Elo, combat
XP, coins, training acceleration and opponent-selection rules are local
approximations. Exact historical encounter data, card-specific interactions,
combos, animation/client packets, legacy reward tables, equipment-specific
effects, drafting pools, Village UI/shop/packs, portraits, Mythic/Renown,
daily visitor persistence, advanced AI and the complete historical catalog
are **not** delivered by this draft. The standalone build's reported roster,
bounty, treasure and team totals are reference scope only, not this branch's
active content counts.

The source manifests in the standalone project mix original gameplay logic
with data obtained from other sources. Only independently reviewed original
code and admissible content can be added to upstream. A production manifest
must be reviewed record by record; simply marking extracted or uncertain rows
as original or claiming an effect is supported is not sufficient. Do not
include client binaries, extracted tables, decompiled code or client assets.

## Verification

From the repository root:

```text
python3 tests/run.py --suite mercenaries-combat --suite mercenaries-catalog --suite mercenaries-bounty --suite progression
```

The progression executable also has a targeted `--mercenaries-profile-only`
entry point. Tests are synthetic, client-free and include real saved XML,
failed persistence and recovery, replay/duplicate protection, cross-mode
isolation, combat-to-bounty-to-treasure settlement, task credit, local opponent
selection and combat-to-Fighting-Pit settlement. No assertion of live native
client compatibility is made until that interface is implemented and exercised
on a supported Windows/Mono game client.
