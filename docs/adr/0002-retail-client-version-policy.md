# 0002. Track the latest retail client version and upgrade copies cleanly

- **Status:** Accepted
- **Date:** 2026-12-05

## Context

Because SoloStone patches the Hearthstone client in-process ([ADR 0001](0001-in-process-patching-over-local-server.md)),
retail Hearthstone updates can rename or change internal method signatures that the plugin relies on. At the same time:

- Players obtain Hearthstone strictly through official Battle.net, which only installs the latest retail build.
- Existing SoloStone players have a frozen offline copy of an earlier retail build, with saves stored separately.
- SoloStone must never distribute Blizzard files, binary downgrade patches, or unofficial Battle.net downloaders.

When retail Hearthstone ships a breaking update (for example, `37.0` → `37.2`), the project has to decide how to keep
both new and existing players working without accumulating an unmaintainable compatibility matrix.

## Decision

1. **Target one retail client version per SoloStone release line.** When retail Hearthstone ships a breaking update,
   SoloStone updates its plugin bindings to the latest retail client and ships a new release pinned to it—rather than
   accumulating long-term multi-version shims across historical client builds.
2. **Never bundle a client downloader or downgrade patcher.** SoloStone continues to copy exclusively from the player's
   own Battle.net installation and never downloads Hearthstone files from Blizzard's CDN or third-party mirrors.
3. **Provide a guided one-button client copy upgrade with optional rollback in the launcher** (tracked in #404):
   - Players who want to stay on their existing version can keep playing by skipping the update.
   - Players who choose to upgrade update Hearthstone in Battle.net, quit Battle.net, and let the launcher refresh their
     offline copy while keeping all saves untouched.
   - When disk space allows, the previous client copy is kept as a rollback backup (supporting both automatic rollback
     on failed first launch and manual rollback until the player clicks **Delete backup copy** or runs the next client
     upgrade).
   - When disk space is too tight to hold two copies, the launcher stops before changing anything and offers an explicit
     choice: free up space to keep rollback available, or proceed without rollback.

## Alternatives Considered

### Bundle a client downloader to fetch one frozen historical build

- **Pros:** Eliminates ongoing binding maintenance once frozen on a single historical client build.
- **Cons:** Turns the launcher into an unofficial Battle.net downloader (contradicting SoloStone's *"not a way to get
  Hearthstone"* boundary), breaks if Blizzard prunes or restricts historical manifests/archives, and locks the project
  out of future client fixes and assets.

Rejected on policy, legal-boundary, and long-term reliability grounds.

### Maintain permanent multi-version shims in one plugin binary

- **Pros:** Existing players can update SoloStone without refreshing their offline copy.
- **Cons:** Complexity and test burden grow rapidly across successive retail patches (`37.0`, `37.2`, `37.4`, `38.0`,
  and beyond), making automated verification and runtime guarantees harder to maintain.

Rejected as a long-term strategy. Short-lived transitional bridges may still be considered case by case, but the
baseline policy is one target retail client per release line.

### Require permanent side-by-side installs

- **Pros:** Keeps an older SoloStone + client pair independently playable alongside a newer one.
- **Cons:** SoloStone manages a single save tree (with forward-only save schema upgrades), single shortcut/uninstall
  registration, and single isolated settings identity; full multi-install management adds large launcher complexity and
  permanent 28+ GB disk usage for an uncommon need.

Rejected in favor of a single managed install with an explicit, deletable rollback backup copy.

## Consequences

- **Positive:**
  - Stays strictly inside SoloStone's boundaries: no Blizzard bytes distributed, no Battle.net bypass, no unofficial CDN
    downloader.
  - Keeps plugin code, binding checks, and testing focused on one active retail client at a time.
  - Existing players are never broken by a retail update (their offline copy stays frozen until they choose to upgrade)
    and get a safe, guided upgrade path with rollback protection once #404 lands.
- **Trade-off (accepted):**
  - After a breaking retail patch, new players must wait briefly until SoloStone ships its updated release for that
    retail version.
  - Existing players upgrading across a breaking retail boundary refresh their offline copy (~14 GB local copy on disk).
