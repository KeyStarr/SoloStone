# Measuring Arena drafts

Run these optional experiments from the repository root with .NET 10 and Python 3. Use a scratch directory for the output and preserve the original NPC catalog before changing it. The commands below use Bash and a Git revision named BASE supplied through the environment.

```bash
out=$(mktemp -d)
git show "${BASE}:data/npc/arena-decks-v1.json" > "$out/parent.json"
for suite in progression ai npc-world; do
    dotnet build "tests/$suite" -c Release
done
draft=tests/progression/bin/Release/net10.0/ProgressionTests.dll
pairs=tests/ai/bin/Release/net10.0/AiTests.dll
queue=tests/npc-world/bin/Release/net10.0/NpcWorldTests.dll
for mode in base offers bot both; do
    dotnet "$draft" --arena-sample "$out/$mode.csv" 100 "$mode"
    python3 tests/progression/arena_report.py "$out/$mode.csv" "$out/$mode-held.json"
done
cp data/npc/arena-decks-v1.json "$out/current.json"
for catalog in parent current; do
    dotnet "$queue" --arena-schedules "$out/$catalog.json" "$out/$catalog-queue.csv" 10000
    dotnet "$pairs" --arena-pairs "$out/$catalog.json" "$out/parent.json" "$out/$catalog-games.csv" 3000
done
for mode in base both; do
    dotnet "$pairs" --arena-pairs "$out/$mode-held.json" "$out/parent.json" "$out/$mode-held.csv" 240
done
```

The sample pins a legally offered hero and package for each replicate. It compares v2 and v3 offers with the old and new drafter. The two single-change modes cover only the eight affected packages. Each seed also gets a simple comparison policy that cycles target costs without looking at synergy. Replicates 70–99 form the holdout. Keep the same seed and policy together across variants even when later choices diverge.

The Python report excludes the opening four cards. It counts direct support using printed tags and text independently of the bot. For Unique Tribes and Beast Ladder it counts distinct primary types or required Attack values, respectively. Dual types, generated cards, stat changes and actual play order can change quest outcomes. The all-groups rows report mean cheap minions and the share of decks with any triple or more. The optional JSON contains the 240 held-out bot decks.

Schedules alternate 50% and 90% simulated player win chances. Group by difficulty and run, join deck IDs to their catalog, and count previously seen Legendary groups and immediately repeated classes. Compare encounters at seven or more wins separately.

Each pair plays the same reference opponent twice with swapped seats. An optional final argument sets the zero-based starting pair for sharding or replay. Both sides use LocalBot with no mulligan, first legal selections for pending decisions, and the native 128-action turn budget. Inspect forcedEnds and exclude incomplete pairs from any comparison. Compare win shares within each pair, then group repeated seeds by candidate deck ID when estimating uncertainty. This measures a fixed pilot on a fixed field. It does not estimate human win rates.
