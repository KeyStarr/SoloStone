# The opponent AI in its own program

The opponent's search can run in a separate program, `SoloStone.AI.exe`, instead of inside the game. The program holds the same
AI sources as the plugin, on modern .NET. The garbage the search makes is then never collected by the game's own runtime,
whose full collections stop every frame.

It is off unless the program is installed. **No release packages it yet**, so nothing changes for players.

## How it works

- The plugin starts `BepInEx/ai-helper/SoloStone.AI.exe` when a match is set up. If the file is not there, the AI runs in the game as before.
- The two talk over the program's standard input and output. There is no network use.
- For each decision the game sends a copy of the position (an engine snapshot). The helper turns it into the opponent's fair
  view with the same factory the game uses, before any search. It sends back a move, and the game checks it against the live legal options.
- The two must load the same engine build. The helper reads `plugins/SabberStoneCore.dll`, and the game refuses a helper that reports another one.
- If the helper is missing, still starting, dies, or cannot run an opponent, the in-game AI takes that decision. After three failures the helper stays off until the game restarts.
- The helper ends with the game.

## Build it

Build the plugin first, then publish the helper against that build's engine file. It must be a single file: under Wine a loose
.NET library is opened through `mscoree`, which the launcher turns off.

```text
dotnet publish tools/ai-helper/AiHelper.csproj -c Release -r win-x64 --self-contained true \
    -p:PublishSingleFile=true -p:PublishReadyToRun=true -p:DebugType=none \
    -p:EngineDll=<plugin build folder>/SabberStoneCore.dll
```

Copy `SoloStone.AI.exe` to `BepInEx/ai-helper/` beside `BepInEx/plugins/`. Rename the folder to turn it off. The log lines start with `AI_HELPER`.

## Test it

`python3 tests/run.py --suite ai-helper` takes decisions both ways and compares the move, its value and every option's score. It then kills
the helper in the middle of decisions and checks that the in-game AI answers.
