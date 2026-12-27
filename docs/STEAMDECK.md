# Installing SoloStone on Steam Deck

> [!WARNING]
> **Alpha.** SoloStone is in early playtesting, so bugs and blockers can happen. If anything goes wrong, tell us on
> [Discord](https://discord.gg/e45QgKHmC2) or open an [issue](https://github.com/KeyStarr/SoloStone/issues).

SoloStone is an unofficial offline single-player mod for Hearthstone®. It requires your own legally obtained Hearthstone client. Not affiliated with, endorsed by, or sponsored by Blizzard Entertainment. Hearthstone is a trademark or registered trademark of Blizzard Entertainment, Inc.

SoloStone on Steam Deck runs your own copy of Hearthstone under Steam's **Proton** inside a private network namespace (`bwrap --unshare-net`) with no internet access except loopback. Everything lives in `~/Games/SoloStone`.

You need:
- **Steam Linux Runtime 3.0 (sniper)** and a Proton version (e.g. **Proton 10.0** or **Proton - Experimental**) installed in Steam on your Deck.
- Free space on the Deck's internal storage for the first install:
  - **~14 GB** when installing directly from an exFAT USB drive or microSD card.
  - **~27 GB** during transfer over **Wi-Fi** or **LocalSend** (temporary staging copy + final installed copy coexist until setup finishes; ~14 GB remains afterward).
- One of the three SoloStone launchers:
  - **Windows launcher:** open **SoloStone** and click **Steam Deck…** in the bottom bar (uses your installed Windows Hearthstone copy).
  - **macOS launcher:** open **SoloStone** and click **Steam Deck…** in the bottom bar (or run `SoloStone --quiet deploy-deck` / `export-deck`).
  - **Linux launcher (CLI):** run `solostone deploy-deck` or `solostone export-deck --out <folder>`.

> **macOS note:** First installation requires your **Windows** Hearthstone folder (`Hearthstone.exe`), not the macOS `Hearthstone.app` bundle. Copy the entire folder from a Windows PC using an external drive. If SoloStone is already installed on your Deck, **Update Only** works directly from your Mac.

---

## Method 1: USB Drive / microSD Card / LocalSend (No Terminal Setup)

No SSH password, no remote access, and the lowest free-space requirement when using a USB drive or microSD card (~14 GB).

1. **From Windows or macOS (GUI):**
   - Click **Steam Deck…** → **USB Drive / LocalSend (No Terminal)**.
   - Choose either:
     - an **exFAT** USB flash drive or microSD card (~14 GB; FAT32 cannot store files over 4 GB — use another drive or LocalSend, because formatting erases everything on a drive), or
     - a local folder to send wirelessly with **LocalSend** (available in Discover on Steam Deck and on Windows/macOS/Linux; needs ~27 GB free on Deck during first install).
   - Pick **Full Install** (first time) or **Update Only** (later updates).
   - Optionally check **Replace Deck saves and settings with mine** — this replaces active Deck saves and settings (current Deck saves are backed up first; progress from both devices cannot be combined).
   - Click **Create USB / LocalSend Folder**.
   - *(Linux CLI — defaults to Full Install):*
     ```sh
     solostone export-deck --out /path/to/usb-or-folder
     solostone export-deck --out /path/to/usb-or-folder --update-only
     solostone export-deck --out /path/to/usb-or-folder --full --source /path/to/Hearthstone
     ```
   - *(macOS CLI — defaults to Update Only; Full Install requires a Windows Hearthstone folder):*
     ```sh
     ./SoloStone --quiet export-deck --out /path/to/usb-or-folder --update-only
     ./SoloStone --quiet export-deck --out /path/to/usb-or-folder --full --source /path/to/Windows/Hearthstone
     ```
2. **On your Steam Deck (Desktop Mode):**
   - Open the exported `SoloStone-SteamDeck` folder in Dolphin.
   - Double-click **`Install SoloStone on Steam Deck.desktop`**.
   - If KDE asks whether to run it, click **Execute** or **Allow Executing**.
   - If it opens as a text file instead, right-click empty space inside the folder → **Open Terminal Here** → run:
     ```sh
     bash install-on-deck.sh
     ```

The installer verifies the package hashes before running anything, installs SoloStone into `~/Games/SoloStone` (or updates it in place for **Update Only** packages), and adds a Non-Steam shortcut automatically.

---

## Method 2: Over Wi-Fi (Easy Updates)

Best for **1-click updates** later (~45 MB, no re-copying the game). Keep both devices awake and plugged in during the first 13 GB transfer.

1. **One-time setup on your Steam Deck:**
   - Hold Power → **Switch to Desktop**.
   - Open the applications menu and search for **Konsole** (press **STEAM + X** to open the on-screen keyboard).
   - If you have not set a Desktop Mode password yet, type:
     ```sh
     passwd
     ```
     *(Already set a Desktop Mode password? Skip this step. Nothing appears while typing. When asked for your password again, enter the same one.)*
   - Allow Wi-Fi updates by typing:
     ```sh
     sudo systemctl enable --now sshd
     ```
     *Security note:* `enable --now` keeps SSH turned on across reboots on your local network. If you prefer temporary access only for this session, run `sudo systemctl start sshd` instead. To turn SSH off completely later, run `sudo systemctl disable --now sshd`.
2. **From Windows or macOS (GUI):**
   - Click **Steam Deck…** → **Over Wi-Fi (Easy Updates)**.
   - Keep **Host / IP** as `steamdeck.local` (or enter the IP from **STEAM → Settings → Internet → your Wi-Fi → IP Address**). Port (`22`), User (`deck`), and SSH key settings are under **Advanced**.
   - Enter your **Deck Desktop Mode password** (never saved to disk).
   - Click **Check Steam Deck**. On first connection, confirm your Deck's identity — you can verify the fingerprint in Konsole on your Deck with:
     ```sh
     ssh-keygen -lf /etc/ssh/ssh_host_ed25519_key.pub
     ```
   - Optionally check **Replace Deck saves and settings with mine** (replaces Deck saves and settings; current Deck saves are backed up first).
   - Click **Install on Steam Deck (~13 GB)** (first time) or **Update Steam Deck (~45 MB)** (later updates).
3. **From Linux CLI:**
   ```sh
   # First install:
   solostone deploy-deck --host steamdeck.local --full
   # Update later (keeps client and saves):
   solostone deploy-deck --host steamdeck.local --update-only
   # Use an SSH key and replace Deck saves:
   solostone deploy-deck --key ~/.ssh/id_ed25519 --include-saves
   ```
   **From macOS CLI** *(Full Install requires your Windows Hearthstone folder)*:
   ```sh
   # First install:
   ./SoloStone --quiet deploy-deck --host steamdeck.local --full --source /path/to/Windows/Hearthstone
   # Update later (keeps client and saves):
   ./SoloStone --quiet deploy-deck --host steamdeck.local --update-only
   ```
   You will be prompted for your password (prefer the hidden prompt or `SOLOSTONE_DECK_PASSWORD` over `--password`, which can appear in shell history/process lists; use `SOLOSTONE_DECK_KEY_PASSPHRASE` for encrypted keys). Changed host keys always require interactive confirmation.

If Wi-Fi drops during the 13 GB first copy, reconnect and run deploy again — it resumes using SHA-256 verification.

> **Why not a direct USB-C cable?** Stock SteamOS defaults to USB Host mode with no built-in MTP/mass-storage gadget mode, so your PC/Mac does not see a plugged-in Deck over a plain USB-C cable. Use a USB flash drive / LocalSend or Wi-Fi above.

---

## Playing in Gaming Mode

1. Return to **Gaming Mode** and find **SoloStone** under **Library → Non-Steam Games**. SoloStone automatically adds the shortcut with its branded icon, library poster, wide recent-games tile, hero banner, and title logo.
   - If the shortcut wasn't added automatically, in Desktop Mode open Steam → **Games → Add a Non-Steam Game → Browse**, and choose `~/Games/SoloStone/launcher/solostone`.
2. Open SoloStone's library page → tap the **Controller icon** → **Current Layout** → **Templates** → **"Mouse Only"**.
   - Right trackpad moves the mouse, **R2** clicks, **L2** right-clicks (touchscreen also works).
3. Press **Play**. Leave Steam's **Compatibility / Force Proton** setting unchanged — SoloStone's launcher starts Proton itself inside the offline network namespace.

Handheld UI defaults and battery frame-rate protection turn on automatically on Steam Deck. You can adjust them in **Options → SoloStone Options** inside the game.

---

## Where things are on your Deck

| What | Where |
|---|---|
| Launcher and mod bundle | `~/Games/SoloStone/launcher` |
| Proton prefix | `~/Games/SoloStone/compat/pfx` |
| Game copy | `~/Games/SoloStone/compat/pfx/drive_c/users/steamuser/AppData/Local/SoloStone/client` |
| Saves | `~/Games/SoloStone/compat/pfx/drive_c/users/steamuser/AppData/Local/SoloStone/saves` |
| Logs | `~/Games/SoloStone/compat/pfx/drive_c/users/steamuser/AppData/Local/SoloStone/reports` and `~/.local/state/solostone/launcher.log` |
| Launcher settings | `~/.config/solostone/linux.json` |

To uninstall later, run:
```sh
~/Games/SoloStone/launcher/solostone uninstall
```
Your saves stay unless you add `--delete-saves`.
