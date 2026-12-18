# TITANS

This standalone BepInEx plugin registers card definitions and effects at runtime. It is a draft for review, recovered from local source snapshots and edits. It is outside the default build and does not change the shipped card pool. The source has been compiled against a local SoloStone installation. Gameplay, client presentation and compatibility with the current main branch remain unverified.

## Local build

Use Windows PowerShell with the .NET Framework C# compiler. Supply a local SoloStone installation and a separate input directory outside the checkout. These inputs are intentionally excluded from the repository. This draft requires a local catalog and effect bindings before it can be used.

* `client-cards.tsv` is a UTF-8 tab-separated catalog with a header. The columns in order are id, dbf, name, tags, support. Numeric tag maps use comma-separated `number=value` pairs. See `src/Expansion.cs` for parsing.
* `effects.tsv` has no header. Each row contains a binding name, a tab and a local effect identifier in the form `name:32-lowercase-hex-digits`. Required bindings are ProgressCounter, HelyaSpawnToDeck, RunicSpawnToDeck, RunicDrawAndHold, IgnisSpawnToHand.

Run the following from this directory with the two path variables set.

```powershell
.\Build.ps1 -GameRoot $game -Inputs $inputs
```

The script writes `LocalEffects.g.cs` and `SoloStone.Titans.dll` to the input directory. Use a fresh directory for each build. To reference an archived engine, pass its plugin directory as `-PluginDir`. No installation step runs.
