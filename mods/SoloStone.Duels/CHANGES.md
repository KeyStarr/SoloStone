# Offline Duels 0.36.1 — changes from the final retail mode

The baseline is the final historical Duels ruleset. The mode reconstructs the progression and rules locally, with deliberately modernized content and design differences explained below. This is an unofficial community contribution.

## Run format and progression

| Area | Historical Duels | This implementation |
| --- | --- | --- |
| Matchmaking | Online opponents with an equal record | Offline matches against simulated opponents who have built and progressed their own runs. |
| Entry | Casual and Heroic modes | Free local Casual mode. |
| Hero selection | A random selection of six heroes in the final seasons | All 12 implemented heroes available on the picker, with pagination. Each has three powers and six signature treasure choices. |
| Starting deck | 15 distinct cards plus one signature treasure | Same structure, with real class, rune, ownership-display and singleton legality checks. Player can browse legal cards by expansion or choose a 15-card archetype-based recipe. |
| Available cards | Historical rotation | Current SoloStone Standard plus implemented March of the Lich King, TITANS and Showdown in the Badlands cards and their mini-sets. Random Duels generation stays Standard. |
| Starting health | Grows as the run progresses | 20 initial health, +5 after each completed match, capped at 40 by default for both sides. |
| End of run | 12 wins, 3 losses, retirement | Same limits with explicit retirement, save/resume, recovery after a crashed match and repeat-safe end-of-run rewards. |
| Rewards | Server-selected treasure and card rewards | Local deterministic reward offers with one configurable treasure reroll and one bucket reroll per eligible offer. Buckets can include a deliberately empty choice from four wins. |
| Signature improvement | Historical card-specific improvement rules | Shared configurable thresholds of 2, 4, 5, 7, 9, 11 and 13 completed matches, with the same value on the card display and in the engine. |
| Account progression | Retail account rewards | Eligible matches settle through SoloStone Casual progression and can award local class XP, currencies and mastery. A separate receipt ledger handles simulated run chests exactly once. Debug-tainted matches do not settle. |

### Reward and deck-building changes

- Final-season treasure schedule by default: passive choices after matches 1 and 3, active choices after 2, 4, 5, 7, 9, 11 and 13. Historical early schedule remains configurable. Ultra-rare chance is 1% per eligible slot with at most one in an offer.
- Three-card synergy buckets use a deck report, 26 analyzers, cached mechanic data, validated synergy and anti-synergy links, and weighted selection among candidate packages. Deck-defining conditions, rune requirements, singleton and Fabled package rules are checked. The bucket is generated after the treasure pick when both are due.
- Contextual treasure eligibility takes the selected hero power, deck's actual mechanics, enablers and constraints into account. Treasures that cannot activate are filtered out when applicable.
- Player starter recipes are generated from authored archetypes and filtered through the same 15-card validator. The tested base engine offered 263 legal one-class recipes across 11 classes, including 22 Mage recipes. Reno has distinct dual-class explicit-profile support.
- Virtual matchmaking uses a fixed simulated population of 200 players, 269 research archetypes, 106 historically verified additional profiles and 13 enabled explicit Reno starters (out of 15 designs). Deck-aware search pilots use the selected hero, power, treasure and deck plan with configurable difficulty and fallbacks for invalid or stalled decisions.

## Hero and treasure content

Playable heroes are Turalyon, Stelina, Mozaki, Illucia, Omu, Lilian, Slate, Willow, Fireheart, Rattlegore, Sai and Reno Jackson. The remaining historical hero entries are unavailable. Reno supports Mage and Rogue together, their class cards and neutral cards, mixed-class buckets and a choice of Imbue branch.

Six user-approved hero-specific redesigns are intentionally different from historical Duels:

| Hero | Custom behavior |
| --- | --- |
| Illucia | Droplet of Insanity uses Spellburst to move two random cards from the enemy deck into your hand with a three-mana discount. |
| Slate | Savage Instincts replaces Savage Secrets. The first Beast played each turn grants a random two-cost Beast. |
| Slate | Stalking Pride counts Beast cards played in the current match, with up to two additional summons, instead of Secret plays. |
| Willow | Forbidden Bargain replaces Soulcial Studies. A two-mana power grants a Temporary Warlock card costing three or less and makes it free for the turn. |
| Willow | Gift of the Old Gods summons a Fel Beast and repeats if a Temporary card was played that turn. |
| Willow | Demonology 101 destroys both boards and shuffles one Imp-formant into the opposing deck for each minion destroyed. |

The historical treasure implementation reached 162 of 163 final-season entries in the local coverage check. Black Soulstone is gated because Diablo's signature treasures are missing. Original card definitions and local client visuals are referenced by the owner's installation.

## Modern custom treasures

The custom designs extend the rules to modern mechanics including Dark Gift, Imbue, Kindred, Quest rewards, Rewind, Fabled, Herald, Shatter, Colossal, Prepare, Disguise, Assemble and Old God abilities. Hosts are unused local adventure or Duels card records. The authored rules and engine code are supplied here, while local presentation bindings are supplied separately.


### Custom passive treasures

42 designs, 40 implemented and eligible for their pools. Bribed Guard and Black Market were deliberately removed because the installed pool has no Bribe cards. Active pools contain 17 Pool 1, 16 Pool 2 and 7 ultra-rare passive designs.

| Name | Theme | Pool | Effect | Status |
| --- | --- | --- | --- | --- |
| Whisper of the Nightmare | Into the Emerald Dream | Passive 1 | The first time you Discover a minion each turn, give it a random Dark Gift. | implemented |
| World Tree Sprouts | Into the Emerald Dream | Passive 1 | The first time you Imbue your Hero Power each turn, use your hero power. | implemented |
| Wisdom of the Ancients | Into the Emerald Dream | Passive 1 | The first time you play a Choose One card each turn, draw a card. | implemented |
| Ysera's Blessing | Into the Emerald Dream | Passive 2 | The first time you Imbue your Hero Power each turn, Imbue it again. | implemented |
| Contagious Nightmare | Into the Emerald Dream | Passive 2 | The first time you play a minion with a Dark Gift each turn, summon a 1/1 copy of it with active dark gift. | implemented |
| Nature's Unity | Into the Emerald Dream | Passive 2 | Your Choose One cards have both effects combined. | implemented |
| Eternal Emerald Nightmare | Into the Emerald Dream | Passive ultra-rare | At the start of your turn, Discover a minion with Dark Gift. It costs (1) less. | implemented |
| Primal Instinct | The Lost City of Un'Goro | Passive 1 | Your Kindred triggers twice. | implemented |
| Explorer's Compass | The Lost City of Un'Goro | Passive 1 | The first time you Discover a card each turn, it costs (1) less this turn. | implemented |
| Pathfinder's Reward | The Lost City of Un'Goro | Passive 1 | When you complete a Quest, draw 2 cards. They cost (1) less. | implemented |
| Call of the Ancestors | The Lost City of Un'Goro | Passive 2 | Your Kindred effects always activate, even if their requirements aren't met. | implemented |
| Two Paths | The Lost City of Un'Goro | Passive 2 | The first time you Discover a card each turn, also get a random unchosen option. | implemented |
| Greatest Discovery | The Lost City of Un'Goro | Passive 2 | When you complete a Quest, add a copy of its reward to your hand. It costs (2) less. | implemented |
| Heart of the Lost City | The Lost City of Un'Goro | Passive ultra-rare | At the start of your turn, add a random Map card from The Lost City of Un'Goro to your hand. It costs (1) less this turn. | implemented |
| Chromie's Sands | Across the Timeways | Passive 1 | The first card with Rewind you play each turn costs (2) less. | implemented |
| Corrected Mistake | Across the Timeways | Passive 1 | When you play card with Fabled draw a card with Fabled. | implemented |
| Legends of the Past | Across the Timeways | Passive 1 | Your Legendary minions have +1/+1 and cost (1) less. | implemented |
| Endless Retry | Across the Timeways | Passive 2 | Your Rewinds keep BOTH potential outcomes | implemented |
| Heroes of Every Era | Across the Timeways | Passive 2 | Your Fabled cards and the two cards bundled with each of them cost (2) less. | implemented |
| Split Timeline | Across the Timeways | Passive 2 | The first time you play a Legendary minion each turn, summon a 1/1 copy of it. | implemented |
| Murozond's Paradox | Across the Timeways | Passive ultra-rare | At the end of your turn, add a copy of the last non-Fabled card you played this turn to your hand. It costs (2) less, but not less than (1). | implemented |
| Omen of Ruin | CATACLYSM | Passive 1 | The first time you play a card with Herald each turn, give the Soldier it summons +1/+1. | implemented |
| Azeroth's Integrity | CATACLYSM | Passive 1 | When you draw a card with Shatter, immediately reassemble it. | implemented |
| Scales of the Aspects | CATACLYSM | Passive 1 | The first Dragon you play each turn gains +2/+2. | implemented |
| Echo of the Cataclysm | CATACLYSM | Passive 2 | The first time you play a card with Herald each turn, summon an additional Soldier of your Colossal. | implemented |
| World Restoration | CATACLYSM | Passive 2 | Whenever two Shatter fragments combine in your hand, reduce the resulting card's Cost by (3).You get a copy combined Card | implemented |
| Unstoppable Colossi | CATACLYSM | Passive 2 | Your Colossal minions and their appendages gain +2/+2 when summoned. | implemented |
| Hour of Cataclysm | CATACLYSM | Passive ultra-rare | The first time you play a card that costs (5) or more each turn, summon a random Dragon that costs (5) or less. Give it Rush. | implemented |
| Hidden Stash | Escape from Violet Hold | Passive 1 | The first time you Prepare a card each turn, draw a card. | implemented |
| Bribed Guard | Escape from Violet Hold | Passive 1 | The first time you play a Bribe card each turn, add a 2 Coin to your hand. | removed |
| Among the Enemy | Escape from Violet Hold | Passive 1 | When you play a copy of an opponent's card for the first time in a turn, steal the original. | implemented |
| Flawless Plan | Escape from Violet Hold | Passive 2 | Whenever you Prepare a card, reduce its Cost by an additional (3). | implemented |
| Double Agent | Escape from Violet Hold | Passive ultra-rare | When you play a copy of an opponent's card, steal the original. | implemented |
| Black Market | Escape from Violet Hold | Passive 2 | The first time you play a Bribe card each turn, add a copy of it to your hand. It costs (1) more. | removed |
| Escape of the Century | Escape from Violet Hold | Passive ultra-rare | At the end of your turn, reduce the Cost of the two highest-Cost cards in your hand by your unspent Mana. | implemented |
| Sculptor's Mark | Reign of the Black Empire | Passive 1 | The first Assembled minion you play each turn gains Rush. | implemented |
| Whisper of the Void | Reign of the Black Empire | Passive 1 | The first time one of your Old Gods uses an ability each turn, summon a 3/3 Tentacle with Taunt. | implemented |
| Reclaimed Materials | Reign of the Black Empire | Passive 1 | The first time a friendly Assembled minion dies each turn, draw a card. | implemented |
| Double Incarnation | Reign of the Black Empire | Passive 2 | The first time you play an Assembled minion each turn, summon a copy of it. | implemented |
| Inevitable Prophecy | Reign of the Black Empire | Passive 2 | The first Old God ability you use each turn triggers twice. | implemented |
| Perfect Mutation | Reign of the Black Empire | Passive 2 | Whenever you Assemble a minion, also give it a random bonus: Rush, Lifesteal, or Divine Shield. | implemented |
| Flesh Architect | Reign of the Black Empire | Passive ultra-rare | At the start of your turn, Assemble a minion. It costs (2) less. | implemented |

### Custom active treasures

24 implemented designs: 12 Pool 1, 6 Pool 2 and 6 ultra-rare.

| Name | Theme | Pool | Effect | Status |
| --- | --- | --- | --- | --- |
| Nightmare Seedbank | Into the Emerald Dream | Active 1 | Discover a copy of a minion in your deck. Give it a Dark Gift. It costs (1) less. | implemented |
| Worldtree's Double Blessing | Into the Emerald Dream | Active 1 | Imbue your Hero Power twice. | implemented |
| Nightmare Harvest | Into the Emerald Dream | Active 2 | Deal 4 damage to two different random enemy minions. For each that dies, Discover a minion with a Dark Gift. It costs (2) less. | implemented |
| Eclipse of the Dream | Into the Emerald Dream | Active ultra-rare | Choose One — For the rest of the game, your Hero Power costs (0) and can be used twice each turn; or the first minion you Discover each turn gains a Dark Gift and costs (2) less. | implemented |
| Trail of Six Maps | The Lost City of Un'Goro | Active 1 | Discover a Map. The first card you Discover with it this turn costs (2) less. | implemented |
| Kindred Catalyst | The Lost City of Un'Goro | Active 1 | Discover a Kindred card from your deck. It costs (2) less this turn, and its Kindred effect is guaranteed to activate. | implemented |
| Elise's Field Workshop | The Lost City of Un'Goro | Active 2 | Craft a custom Location using Elise the Navigator's choices. It costs (2) less. | implemented |
| Hidden City Awakened | The Lost City of Un'Goro | Active ultra-rare | Craft a custom Location and summon it. Double its Durability. For the rest of this game, after you use a Location, Discover a card that costs (3) less. | implemented |
| Chromie's Rewind Lens | Across the Timeways | Active 1 | Choose a card in your hand with a random effect. Its next play gains Rewind. Draw a card. | implemented |
| Borrowed Tomorrow | Across the Timeways | Active 1 | Discover a copy of a card in your deck. It costs (0) this turn. Overload: (3). | implemented |
| Temporal Divergence | Across the Timeways | Active 2 | Choose a minion in your hand. Replace it with two copies: a 1-Cost 1/1 and a 6-Cost 6/6. Both keep its card text. | implemented |
| Convergence of Legends | Across the Timeways | Active ultra-rare | Discover a Fabled Legendary from any class. Add it and its associated Legendary cards to your hand. They cost (3) less. | implemented |
| Herald's Warhorn | CATACLYSM | Active 1 | Trigger your class's Herald effect. Give the summoned Soldier Rush. | implemented |
| Fragment Survey | CATACLYSM | Active 1 | Draw a Shatter card from your deck. Its two pieces cost (1) less this turn. | implemented |
| Dragon Soul Crucible | CATACLYSM | Active 2 | Recombine a pair of Shatter pieces in your hand. The combined card costs (4) less. If you have no pair, draw a Shatter card instead. | implemented |
| Worldbreaker's Choice | CATACLYSM | Active ultra-rare | Unleash one of Deathwing's Cataclysms. If you've Heralded twice, unleash two different ones instead. If you've Heralded four times, unleash all four. | implemented |
| Improvised Escape Plan | Escape from Violet Hold | Active 1 | Discover a Prepare card from your deck. Prepare it with 2 mana without spending that mana. | implemented |
| Borrowed Uniform | Escape from Violet Hold | Active 1 | Discover a Disguised minion from your deck. It costs (2) less this turn. If you play it on your opponent's side this turn, draw 2 cards. | implemented |
| Contraband Rehearsal | Escape from Violet Hold | Active 2 | Discover a Prepare card from your deck. Create a copy that costs (0) this turn. Prepare the original with 3 mana without spending that mana. | implemented |
| Violet Hold Master Key | Escape from Violet Hold | Active ultra-rare | Discover a Rulebreaker minion from your class and summon it. Discover two Disguised minions. They cost (0) this turn. | implemented |
| Titanforge Blueprint | Reign of the Black Empire | Active 1 | Assemble a minion. Give it +2/+2 and Taunt. | implemented |
| Whispers Beneath | Reign of the Black Empire | Active 1 | Give a friendly minion 'Deathrattle: Summon two 1/1 Tentacles with Rush.' If it was Assembled, summon four instead. | implemented |
| Forbidden Splicing | Reign of the Black Empire | Active 2 | Assemble a minion. Add a copy of it to your hand with a different assembled ability. Both cost (2) less. | implemented |
| Throne of Four Whispers | Reign of the Black Empire | Active ultra-rare | Discover an Old God from Reign of the Black Empire. Summon it, then activate up to two different abilities of it that you haven't used this game. | implemented |


## Client and engine compatibility

- A local BepInEx entry point integrates the hero/loadout, deck and reward screens, an offline deck browser, card portraits and engine-backed match launch.
- Client presentation covers explicit effect blocks, treasure reveal sources, hand and board counters, temporary-card cleanup, passive-power lifecycle, reward trays and premium versions.
- Independent save state includes run offers, rerolls and rewards. An interrupted match can be replayed using the same setup.
- Snapshot and clone guards support Rewind beside Duels callbacks, Temporary cards, choices and spell/treasure effects. Newly created improving treasures inherit the correct run value.
- The SoloStone 0.7.0 port updates native collection APIs (premium variants and portraits), matchmaking launch, copy constructor, entity creation, snapshot codec and shared Dungeon Run passives.
- 0.36.1 fixes expansion set admission during deck-editor startup and adds a separate expanded card browser with editable starter recipes. Player-facing rendering and the combined installed mod environment require manual verification.

## Verification and upstream plan

The local 0.36.0 compatibility suite passed 51 focused headless tests (143 passive snapshot cases, 86 active effect cases, no failures). The 0.36.1 deck-focused suite passed five tests, including legal starter recipes for all 11 single classes. These are targeted engine tests; the long full stress suite and client verification on the current installation were not completed.

The end goal is to integrate the rules and content into SoloStone's new Duels facts and shared run framework. This submission puts the complete developable module in one place for review. It does not claim current-main integration, a distributable package or complete historical content.
