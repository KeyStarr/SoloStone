# The card editor

SoloStone can play a card with your own printed values: its **cost**, a minion's **attack and health** (a weapon's
durability), and for selected cards an **actual effect value** such as a fixed damage, Armor, draw count, stat buff,
cost modifier or numeric condition threshold. The change lives in the open save and applies to the **engine's card
definitions**, so it reaches your decks, the NPC's decks, Arena drafts, shop recipes and the random-generation pools.
The current actual-effect catalog covers 1010 implemented collectible cards across every set and class: 38 reviewed
Standard Warrior entries and 972 more discovered automatically from the cards' declared task objects.

This is a single-player feature. Nothing validates it against cheating: a save you edit is your save.

## Open it

Right-click a card in the Collection. The game opens its native card detail, and a compact editor for that card appears
to its left; the big card stays visible. Only the fields that card has are shown (for example, a spell has Cost and its
actual effects, not Attack or Health). The description is a read-only preview that follows the actual effect values.
Edits save when you press **Enter**, hide the panel with **F2**, or close the detail view with **Esc** or a right-click.

| Key | Does |
|---|---|
| `Tab` / `Shift+Tab` | Next / previous field the card has: Cost, Attack, Health, Actual effect |
| `Left` / `Right` | Change the field (`Shift` = five) |
| `R` / `Shift+R` | Reset this field / the whole card |
| `Enter` | Save and hide the editor |
| `F2` | Hide / show the editor for the open card detail |
| `Esc` | Close the detail view and save |

The editor is keyboard-only on purpose: it is drawn over the native screen, whose buttons read the mouse through the
game's own input, so a clickable overlay would also click whatever is behind it.

## Actual effect and description

- **The Actual effect section is the rule value.** It appears only for a card whose script exposes a named slot. Editing
  it changes what the match resolves, and the shipped value is shown beside an edited one.
- **The description has no separate edit.** It is derived from the game's shipped localized text and the actual effect
  values: changing Bash's damage 3 to 5 rewrites the damage number to 5 in every language's template, and resetting the
  slot puts it back. The mapping in `plugin/CardEffectCatalog.cs` says which description number owns a slot, so two
  equal numbers (Bash's damage 3 and Armor 3) do not move together.
- **Reviewed coverage (38 Standard Warrior cards through shared task parameters, enchantment/aura definitions and
  explicit script slots).** Damage: `FIR_939` 2, `CORE_EX1_391` 2, `CORE_OG_149`
  1, `CORE_REV_990` 1, `EDR_468` 1, `CATA_586` 2, `JAIL_307` 2, `TLC_601` 1, `TLC_478` 1, `TIME_750` 3, `CATA_582` 1,
  `EDR_459` 3 (both damage instances). Armor: `CORE_EX1_606` 5, `EDR_531` 8, `TLC_620` 3, `CORE_NX2_028` 4,
  `TIME_873` 10, `EDR_471` 1, `CORE_WON_337` 4, `FIR_956` 6. Both: `CORE_AT_064` damage 3 / Armor 3, `TLC_606` damage 2
  / Armor 5, `TLC_600` damage 5 / Armor 5. `TLC_620`'s damage still equals your Armor, so raising its Armor gain raises
  that damage too. Draw count: `CAP_102` and `TIME_715` draw 2 (through `DrawTask`). `HealTask` reads the same kind of
  slot (`heal:<amount>`); healing cards from the automatic pass below use it.
- **Stat buffs (the enchantment definition's shipped Attack/Health values).** `CORE_REV_990` Attack 2; `EDR_468`
  Attack 4; `CATA_582` hero Attack 3 (this turn); `END_021` Attack 2 to minions and weapons; `CORE_WON_350` +1/+2;
  `EDR_570` +2/+2; `JAIL_376` +1/+2; `TLC_623` +2/+2; `CORE_WW_329` +2/+2; `JAIL_387` +1/+1 plus the Legendary extra
  +2/+1; `FIR_928` +3/+3 (the separate "destroyed in 3 turns" timer is still fixed); `JAIL_029` Attack 1. Editing the
  card changes its enchantment definition, so the same value is used when the buff is applied and when it is removed.
- **Cost modifiers and numeric thresholds.** `TIME_715` draws 2 and costs 1 less per enemy minion; `TIME_716` makes
  the opponent's cards cost 1 more next turn; `TLC_600` costs 2 less with Kindred; `CATA_591`'s discovered card costs
  3 less; `JAIL_307` deals 2, costs 2 less when the deck has 25 or more cards; `JAIL_311` has +5 Attack under the same
  deck threshold; `TIME_750` checks a held minion's Cost 5 threshold. The dynamic cost auras and thresholds read the
  same edited definition at resolution; cost values stored on an enchantment or aura definition are changed in place.
- **Multi-value and derived-card example.** `JAIL_386` exposes its three real values through the shared mechanisms:
  Armor 2 (`ArmorTask`), shuffle count 5 (`AddCardTo`) and the Gear token's Armor 2 (`armor:2` on `JAIL_386t` via the
  catalog's target-card metadata). Its description follows all three, including the worded counts `五` / `five` /
  `cinq` etc. (a new count is written as an Arabic number).
- **Automatic coverage across sets and classes.** For cards outside the reviewed list, the catalog walks the card's declared
  task objects (`PowerTask`, deathrattle, combo, trigger, topdeck, hand-entry, overkill and location tasks). A fixed
  `DamageTask`, `ArmorTask`, `DrawTask` with count above one, `AddCardTo` with count above one,
  `AddGeneratedToDeckTask` with count above one, `HealTask` or `AddEnchantmentTask` with fixed Attack/Health-only
  enchantment becomes a slot. It covers 972 additional cards across Standard, Classic, Wild and adventure sets, for
  example Mage `Frostbolt`, `Fireball`, `Arcane Intellect` and `Flamestrike`, Priest `Flash Heal` and
  `Power Word: Shield`, Paladin `Consecration`, Shaman `Lightning Bolt`, Warlock `Hellfire`, Rogue `Backstab`,
  Druid `Oaken Summons`, Hunter `Arcane Shot`, Death Knight `Deathchiller`, Demon Hunter `Eye Beam` and neutral
  `Voodoo Doctor`, Death Knight `Disguised Doctor` shuffling Blights, Classic `Fireball` and Wild `Light of the Naaru`.
  A discovered number is offered only when its shipped value occurs exactly as many times in the card's English text as
  there are discovered slots for that value, so it cannot silently rewrite an unrelated digit. `HealTask` now has real
  cards in the catalog (for example `Flash Heal` heals 5 and `Voodoo Doctor` heals 2).
- **Other numbers are not editable yet.** Many modern card scripts build their tasks inside lambdas or compute their
  amounts dynamically; those cards are not automatically discoverable and need an explicit `Card.EffectValue` script
  slot (or a reviewed catalog entry). Summon counts, shot counts, durations, Boolean or non-numeric conditions, dynamic
  or split amounts, and buffs or cost modifiers not listed above still keep their shipped scripts. Their description
  digits remain as shipped.

## What else does not change

- **`facts/`.** The card file is untouched; `facts-drift` and the goldens keep their meaning.
- **The random cost buckets.** "Summon a random N-cost minion" still draws from the shipped cost of each card
  (`LegacyGenerationV1`): an edited cost moves a card in a deck, not between those frozen buckets.
- **Deck legality checks the client owns.** Odd/even and similar rules follow the edited cost, because the engine reads
  the edited definition; the native client may disagree in its own deck warnings.

## Where it is stored

In the save, as an optional `<CardOverrides>` element written only when at least one card is edited: a save with no edits
keeps its bytes, and an older build ignores the element. There is no version bump. A row naming a card this build does not
have is dropped when the save loads. Earlier builds stored a separately edited description (`Text`/`TextLocale`);
those elements are ignored now and drop out on the next save.

An actual effect is an optional `<Effects>` list in the same row, one `<LocalCardEffect>` per slot with a `<Key>` such
as `damage:2`, `armor:5`, `cost:2`, `deck:25` or `buff:END_021e:ATK:2` and its edited `<Value>`. The key names the
script parameter (or the target enchantment and shipped stat) it replaces; it is not derived from the description
text. A slot can also target another definition, such as a derived Gear card or a buff's enchantment/aura card;
clearing the source row clears that target.

Values are clamped on the way in and on the way out (cost 0–99, attack 0–999, health 1–999, an actual effect 0–99), so
an edited save cannot put an impossible number into a match.

## Limits

- **The Collection's own numbers** come from the client's card definitions, not from SoloStone. The plugin writes the
  edited values there when it can resolve that storage; when it cannot, one warning is logged and a match still plays the
  edited numbers while the Collection keeps the shipped ones.
- **A running match keeps the values it began with**: entities copy the definition when they are created. Edit between
  matches.
- **Saving happens when the editor hides or the detail view closes** (or at the next save). A crash with the editor
  open loses the last edit.
