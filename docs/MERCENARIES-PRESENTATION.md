# Experimental Mercenaries local presentation

The plugin includes an **opt-in local text presentation in the existing native
Modes menu**. It is not the original Village or combat UI, does not dispatch
retail battle packets, and has no client art or sound. It uses the existing
mode-specific coordinator and the current selected SoloStone save. The native
entry is found by the installed client's Mercenaries linked scene rather than
an invented record ID; if the entry is missing or conflicts with another mode,
it is not installed.

The entry is **hidden by default**, including in a release build. Nothing in
this branch supplies a reviewed historical roster, trusted ledger digest, or
automatic content importer. Do not point the loader at extracted client data.

## Startup configuration

Use the plugin's existing configuration file, section `Mercenaries`. All
changes take effect on restart. The following values are mandatory together:

| Key | Meaning |
|---|---|
| `EnableLocalPresentation` | Explicit opt-in. Defaults to false. |
| `ReviewedManifestPath` | Absolute local path to the reviewed mode XML. |
| `ReviewLedgerPath` | Absolute local path to a separately reviewed provenance ledger. |
| `TrustedReviewLedgerSha256` | Independent reviewer-provided SHA-256 pin for the exact ledger bytes. |
| `LocalXpThresholds` | Comma-separated cumulative local levels, starting at zero and strictly increasing. No original game table is inferred. |

The pin is not automatically derived from a supplied manifest or ledger.
Obtain it through a separate trusted review decision. The loader rejects
unreviewed, unsupported and synthetic rows, records whose immutable fields
have changed, invalid dependencies, and unsupported effect handlers. An
invalid configuration does not expose the mode or initialize the save.

Optional rule configuration:

| Keys | Function |
|---|---|
| `LocalTrainingSlots`, `LocalTrainingXpPerHour`, `LocalTrainingXpPool` | Explicit local Training Grounds rule. Zero slots disables new sessions. |
| `LocalTaskRules` | Legacy task rows lacking explicit quota may receive an explicitly local rule, written as `taskId,quota,bountyId,actorId,abilityId,rewardCoins,effect`, separated by semicolons. Any manifest-provided quota is authoritative and cannot be overridden. Unconfigured tasks without a quota remain unavailable. |
| `LocalDailyVisitors`, `LocalDailyRewardCoins`, `LocalDailyActiveLimit` | Local daily visitor generation. Zero slots disables it. |
| `ReviewedVillageRulesPath`, `TrustedVillageRulesSha256` | Optional independently reviewed Village rules and their separate byte digest. Both are required to enable the Village economy. All rule rows refer only to admitted content, and portraits remain local identifiers. |
| `LocalPitSeasonDays`, `LocalPitSeasonStartingRating`, `LocalPitSeasonMinimumGames`, `LocalPitSeasonRewardTiers` | Optional local seasonal Fighting Pit settings. Zero duration disables rollover. Tiers are `minimumPeak,coinsPerOwnedMercenary` pairs separated by semicolons. |
| `LocalScalePitStats` | Explicit opt-in for approximate level-aware local opponent scaling. |

All local values are offline approximations, not claims about the original
game. No client data is exported or recorded by this integration.

## Play flow

The "Mercenaries (local preview)" entry opens a local screen while remaining in
the native Modes scene. The Village page offers available daily and Village
economy operations; Collection manages admitted mercenaries, ability ranks,
equipment, personal tasks, training and ordered saved parties. Independently reviewed optional row names are used instead of numeric-only labels when supplied; no game art is read or copied. Choose a
Bounty or local Fighting Pit, select deployment order, queue each player
ability and legal target, then resolve the turn against local AI. A completed
battle is settled only by its actual engine result. Bounty treasure choices
use the persisted map and offer identities; stale selection and duplicate
reward callbacks are refused. The player cannot submit opponent commands or a
claimed win/coin value.

Return to Modes settles an already completed fight or interrupts an ongoing
one without granting rewards or recording a loss. That uses the exact
battle token, never broad profile recovery. If the selected save changes,
the old session cannot write the new save. The ordinary startup recovery
handles a genuinely abandoned pending battle on the former profile.

## Verification boundary

The progression suite includes client-free tests for independent ledger pins,
private profile bootstrap, manual combat input, party save, training and tasks,
daily visitors, completed battle settlement, treasure selection, interruption,
concession and stale profile isolation. The text renderer's native menu hook
uses only installed client APIs and original integration code; a compile
against stand-ins is not a proof that those bindings or Unity event routing
work on the real client.

Before enabling this in a release, verify Windows/Mono using an actual reviewed
manifest and an independently verified ledger in the supported game version:

- The Modes entry appears only when all prerequisites are satisfied.
- Real mouse input, back/Escape and overlay input isolation do not launch
  unrelated modes or click underlying client controls.
- Collection, deployment, targets, resolution, bounty treasures, Pit results,
  and stale/failed writes work through the real entry.
- Going back, interrupted fights, profile switching and ordinary mode re-entry
  preserve the selected save and maintain offline isolation.
- Only then consider native Village/collection/bounty scene integration and
  original client animations, with separate native client transport checks.

This text preview deliberately does not reintroduce the standalone's global
client patches or server-side payload emulation.
