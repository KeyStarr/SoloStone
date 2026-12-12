# Community mod source handoff

These two standalone mods are shared for maintainer review and possible reuse. This handoff does not integrate either mod into SoloStone or change the game. Both were made with substantial AI assistance.

- [Perfect Condition 0.7.4.3](https://github.com/metatronaza/solostone-mod-sources/tree/445cf1af56730514c4fc8b94623bca91761d3b8d/PerfectCondition) restores historical printings of nerfed cards and makes selected treasures collectible under separate IDs. The port preserves 155 collectible card IDs and 54 derived definition IDs. It updates quest reward handling, damage scope cleanup, and a summon call for SoloStone v0.5.0. The headless suite passed 1,871 assertions against the official host and rules engine with a local native assembly fixture and synthetic DBF rows. The official Unity client and real matches have not been verified. Stock match-entry rules are unchanged.
- [Deck Builder Freedom 1.8.1.1](https://github.com/metatronaza/solostone-mod-sources/tree/445cf1af56730514c4fc8b94623bca91761d3b8d/DeckBuilderFreedom) relaxes class, copy-count, deck-size and rune limits for offline deckbuilding. This is the Karazhan13 variant, shared as a reference; it is **not** a port to official SoloStone v0.5.0.

The pinned folders contain their respective source and build notes. Historical card metadata and the generated mod UI resource stay outside the upstream tree.
