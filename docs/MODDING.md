# Custom plugins on Windows

The experimental `--modded` option creates a **second full game copy** for trusted BepInEx plugins.
You only need it to try custom plugins. For ordinary play, choose [offline protection in the launcher](INSTALL.md#choose-offline-protection).

## Before you start

- Use a launcher build that supports `--modded`. Version 0.6.0 does not include this option.
- Allow space for another Hearthstone installation on the drive containing `%LOCALAPPDATA%`.
  The location is fixed at `%LOCALAPPDATA%\SoloStoneMods`.
- This copy has its own `saves` folder. It does not import your normal progress or update automatically.
  Keep the matching launcher and its `payload` folder together.
- The modded copy uses AppContainer. Use a standard Windows session, local NTFS storage and running
  Windows filtering services. Always start through SoloStone. Opening the copied game directly skips
  AppContainer protection.
- Plugins run code and can damage this copy's saves. Only install plugins you trust. Back up the saves
  before trying one. SoloStone still verifies its core files.

## Set up and play

1. Quit Hearthstone and Battle.net. Open PowerShell in the folder containing `SoloStone.exe` and `payload`.
   The default is `%LOCALAPPDATA%\SoloStone\app`.
2. Run setup once. Substitute your original Hearthstone folder and wait for setup to finish.

   ```powershell
   .\SoloStone.exe setup --modded --source "C:\Program Files (x86)\Hearthstone"
   ```

3. Put your plugin files in `%LOCALAPPDATA%\SoloStoneMods\client\BepInEx\plugins\Custom`.
4. Start this copy from PowerShell each time you want to play with plugins.

   ```powershell
   .\SoloStone.exe launch --modded
   ```

Your regular shortcut still opens your normal SoloStone installation.

## Recover or remove the modded copy

If setup was interrupted, run `.\SoloStone.exe recover --modded`. If setup stopped before saving its
installation record, follow the launcher's instructions to move the folder aside and keep your saves.

To remove the modded copy, close the game and move your plugins out of `Custom` first. Run
`.\SoloStone.exe uninstall --modded`. This removes the game copy and keeps its saves and reports.
