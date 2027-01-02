# The classic adventures

The adventures from before Dungeon Run, on the client's own screens: **Solo Adventures**, the map of wings, the class challenges
and the deck picker. The client runs each fight as its own mission, so the boss's art, voice and music are its own. SoloStone
adds the boss's hero, deck and card rules.

- You bring a saved deck, except where the fight hands you one (the class challenges, for example).
- Bosses open in the original order: one after another within a wing, then that wing's Heroic fights and class challenges. The
  original sold the wings in order; here a wing opens when the one before it is cleared.
- **Options > SoloStone Options > Unlock All Adventures** opens everything at once. It is off by default, and the list of beaten
  bosses is kept either way.
- There are no rewards.
- Beaten bosses are kept in `legacy-progress.txt` beside the save.

Each adventure is one file, `data/legacy/<id>-v1.json`: its missions, the boss decks and what each fight starts with. The decks come
from the public wiki named in the file's `source`. The card rules are in
`engine/SabberStoneCore/src/CardSets/Client/Adventures/`.

## Tests

- `runs`: every file parses, every card in it has rules, and every fight is played to its end with random legal moves.
  `SOLOSTONE_LEGACY_ONLY=<id>` keeps to one adventure.
- `engine-proof`: each boss's Hero Power and special rules (`--karazhan-only`, `--blackrock-only`).

## One Night in Karazhan

Thirteen bosses in Normal and Heroic, and nine class challenges. These points are not settled by the card text or the wiki. The code
marks them `DOUBT` or follows the most likely reading; a look at a real match would settle each one. The bosses' starting Armor (15 for
most Heroic ones) is from published guides to the fights, because the wiki gives no numbers.

| Fight | What the code does |
|---|---|
| Prologue | Malchezaar has 5 Mana Crystals on his first turn (the wiki says he "starts with" 5) |
| Silverware Golem, Heroic | His Hero Power summons the Normal 1/1 Plate, as its text says |
| Chess | A piece with nothing opposite hits the enemy King; Castle offers White pieces |
| The Crone, Heroic | Her deck has 22 cards: the wiki lists no more, and gives "3+" Twisting Nethers; from her 8th turn she always draws one, made new when her deck has none left |
| Big Bad Wolf and The Curator, Heroic | The Normal decks with the Heroic versions of the bosses' own cards |
| Free Medivh | Malchezaar arrives with four cards plus Twisting Nether |
| All fights | Who goes first is random |

## Blackrock Mountain

Seventeen bosses in Normal and Heroic, and nine class challenges. The bosses' Armor is from published guides to the fights, because the
wiki gives no numbers: Nefarian's (30 in Blackwing Lair and 10 in the Hidden Laboratory; Heroic 50 and 30), Ragnaros's (8, Heroic 30),
and what most Heroic bosses start with (15; Geddon 50, Drakkisath 30). Not settled:

| Fight | What the code does |
|---|---|
| Thaurissan | Power of the Firelord can aim at any character; Moira on either side stops it |
| Geddon, Heroic | Ignite Mana looks at the Mana left at the end of your turn |
| Majordomo | His board, hand, deck and Mana stay when Ragnaros takes over, and the turn goes on |
| Rend Blackhand | After Dismount his Hero Power is Open the Gates again |
| Razorgore | The Rookery also gives Health to an egg on your side; eggs hatch at the next card, or the start or end of a turn |
| Chromaggus | The five Brood Afflictions are equally likely; Black copies each card he draws, once per Black held |
| Nefarius | Nefarian arrives with full Health; Ragnaros's gifts start on your own third turn, each equally likely |
| Omnotron, Heroic | Activate! brings any of the four Heroic Trons, equally likely |
| Nefarian | Onyxia arrives with the Onyxiclaw, and the Bone Constructs stay |
| Atramedes, Heroic | You get no Reverberating Gongs |
