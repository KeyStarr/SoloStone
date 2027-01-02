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
- `engine-proof`: each boss's Hero Power and special rules (`--karazhan-only`, `--explorers-only`).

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

## The League of Explorers

Thirteen fights in Normal and Heroic, and nine class challenges. The Heroic bosses' 15 Armor is from published guides to the fights.
Not settled:

| Fight | What the code does |
|---|---|
| Zinaar | The Wishes offer cards of your class and neutral ones; Wish for More Wishes can give itself |
| Temple Escape | You escape after the boss's 10th turn, as the wiki's table of events suggests; the Rolling Boulder lands at the right end of your board |
| Mine Cart Rush | You escape after the boss's 10th turn (one guide says ten turns, another nine); the odds of each pursuer are a guess |
| Archaedas | His deck has 31 cards, as the wiki lists; Ancient Power can give a card of any class |
| Giantfin | His Hero Power takes back dead Murlocs from both sides; the Shaman challenge deck has one Brann, because the wiki lists 31 cards |
| Rafaam | The decks are swapped before the opening hands are drawn |
| Rafaam Unleashed | Rummage finds each artifact once, in random order |
