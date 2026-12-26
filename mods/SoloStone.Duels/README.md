# SoloStone Duels 0.36.1

This community contribution is a source handoff for the offline Duels mode developed for SoloStone. It is a standalone BepInEx implementation targeting the locally tested SoloStone 0.7.0 distribution (plugin dependency 0.6.0). The whole mode is provided in one review branch. The source is intended to help an upstream port to the shared run framework, including the Duels facts proposed in PR #637.

[Changes from historical Duels and the full custom treasure list](CHANGES.md)

## Local build

Use Windows PowerShell, the .NET Framework C# compiler, and a locally installed SoloStone. Set two paths to your game installation and an input directory outside this repository.

The input directory must contain the following files from your own local Duels development data:

| File | Purpose |
| --- | --- |
| duels-catalog.json | Duels card definitions and hero loadouts |
| expansion-texts.tsv | Local text fallback for expansion cards |
| duels-treasures-master.json | Historical treasure pool definitions |
| duels-content-status.tsv | Local content verification gating |
| custom-treasure-art.tsv | Local portrait bindings |
| effects.tsv | Local effect and UI asset binding names from local-bindings.txt, each paired with its local asset reference via a tab |

Game files, binaries, client exports, asset identifiers and local reports are intentionally outside this branch. The source includes the authored recipes, synergy tables, virtual opponent profiles, treasure gating and the custom treasure designs. This checkout requires local inputs to produce a playable plugin.

Run these commands from this folder with the two paths set:

```powershell
.\Build.ps1 -GameRoot $game -Inputs $inputs
.\tests\check-targets.ps1 -GameRoot $game -PluginDll (Join-Path $inputs 'SoloStone.Duels.dll')
.\tests\run-tests.ps1 -GameRoot $game -Inputs $inputs
```

The build writes the DLL and generated binding source into the separate input directory. Tests create a disposable copy of content data in TEMP and use the local engine without launching the client.

## Current scope

12 playable heroes, 36 Hero Powers and 72 signature treasure slots (some treasures are shared across heroes). Every implemented hero can be freely selected. The mode is Casual offline Duels with a modern card pool, adaptive reward buckets, virtual AI opponents and independent run state. The design adds 40 active-in-pool custom passives and 24 custom active treasures.

The full current upstream integration remains to be done. The handoff has been built against a local installation, and headless checks do not establish every client interaction. No default upstream game mode or build configuration changes with this PR.
