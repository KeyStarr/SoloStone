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
- `engine-proof`: each boss's Hero Power and special rules (`--karazhan-only`, `--icecrown-only`).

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

## Knights of the Frozen Throne

The Prologue and seven bosses. There is no Heroic and there are no class challenges. Not settled:

| Fight | What the code does |
|---|---|
| Prologue | The Lich King's three turns are a script; Tirion's five scripted cards are dealt to him, but the AI chooses when to play them |
| Prologue | Jaina's second deck has the 17 cards the wiki lists, though it speaks of 25; she rises with three cards and no Armor |
| Prologue | The 2017 Xavius isn't in the card data, so Nightmare Lord Xavius stands in for him |
| Saurfang | A hero attacking without a weapon, and fatigue, do nothing to him |
| Deathwhisper | Whisper of Death is cast as the game starts, and on each of her turns |
| Lana'thel | If you end a turn without using Vampiric Bite, it bites a random minion (retail blocks the End Turn button) |
| Putricide | His Hero Powers change the cost of your cards too; his third phase has no Armor |
| Sindragosa | One hit past both Health marks freezes your board once |
| The Lich King | Frostmourne comes on his own seventh turn; if it takes no minions, it breaks at the end of that turn |
| The Lich King, against a Priest | His class card does nothing, because emotes belong to the client |
