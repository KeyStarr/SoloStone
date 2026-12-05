# 0001. Modify the client in-process instead of implementing a local network server

- **Status:** Accepted
- **Date:** 2026-12-05

## Context

SoloStone lets a player run Hearthstone offline on their own PC against local computer opponents, using their own
legally obtained client. The project has hard boundaries: no servers, no online mode, no matchmaking, no monetization,
and no redistribution of Blizzard files.

There are two main architectural ways to run the game offline without live servers:

1. **In-process client patching:** Load a mod plugin inside a separate, firewall-isolated copy of the client
   (via BepInEx and Harmony), intercept game calls in memory, and run the local rules engine, AI opponents, and save
   storage inside the same process.
2. **Local network protocol server:** Run a separate local server process that implements the client's network protocol
   and redirect the client's network traffic to `localhost`.

## Decision

SoloStone uses **in-process client patching** (no server process, no networking stack, and mandatory outbound firewall
blocking on the client copy) rather than implementing a network protocol server.

## Why

- **Single-player intent is encoded in the architecture.** Having zero server code, zero network protocol layer, and an
  enforced outbound firewall makes it unmistakable—in code as well as in documentation—that SoloStone is strictly an
  offline single-player mod, not a standalone server emulator.
- **Higher friction against unauthorized multiplayer hosting.** Turning SoloStone into a hosted multiplayer service
  would require decoupling game logic from the client process and building a full networking stack from scratch:
  client–server transport, authentication, matchmaking, hidden-information security (preventing clients from seeing
  opponent hands and decks), reconnects, and state synchronization. Even with modern agentic AI coding tools, this
  remains a substantial barrier and makes SoloStone an unattractive base for unauthorized multiplayer servers.
- **Avoids maintaining a full wire-protocol emulator.** Re-implementing the client's full login, collection, shop,
  presence, and match network protocols is a large reverse-engineering burden. Retail updates also change wire messages,
  and a local server would still require client-side patches to hide retail online/store controls and support custom
  offline modes.
- **Better fit for offline single-player features.** Running in-process gives clean control over offline saves,
  custom single-player modes, AI opponents, and hiding retail online UI.

## Alternatives Considered

### Local network protocol server (emulator)

- **Pros:** In some games, a network-protocol boundary changes more slowly across client patches than internal client
  method signatures, potentially allowing one server build to talk to a wider range of client versions.
- **Cons:** Mirrors standalone server-emulator architecture; lowers the barrier for third parties to adapt the project into
  an unauthorized multiplayer server; requires reverse-engineering and maintaining the full client–server protocol; and
  still needs client patching for offline UI changes and custom single-player features.

Rejected because it conflicts with SoloStone's strictly offline, no-server boundary and adds a large protocol maintenance
surface without eliminating client patches.

## Consequences

- **Positive:**
  - Strictly offline by construction—no server to host, expose, or repurpose for multiplayer.
  - Clear, verifiable separation from the player's retail Hearthstone install and account.
  - Direct support for offline-only UX, saves, and custom single-player modes.
- **Trade-off (accepted):**
  - Retail Hearthstone updates periodically rename or change internal method signatures, so SoloStone must update its
    plugin bindings and ship a matching release when moving to a new retail client.
  - This cost is mitigated by automated static binding and IL checks (`tests/native-bindings` and the plugin's startup
    binding check) that identify broken client signatures rapidly before runtime.
