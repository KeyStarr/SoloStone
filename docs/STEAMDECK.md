# Installing SoloStone on Steam Deck

> [!WARNING]
> **Alpha.** SoloStone is in early playtesting, so bugs and blockers can happen. If anything goes wrong, tell us on
> [Discord](https://discord.gg/e45QgKHmC2) or open an [issue](https://github.com/KeyStarr/SoloStone/issues).

SoloStone is an unofficial offline single-player mod for Hearthstone®. It requires your own legally obtained Hearthstone client. Not affiliated with, endorsed by, or sponsored by Blizzard Entertainment. Hearthstone is a trademark or registered trademark of Blizzard Entertainment, Inc.

SoloStone on Steam Deck runs your own copy of Hearthstone under Steam's **Proton** inside a private network namespace (`bwrap --unshare-net`) with no internet access except loopback. Everything lives in `~/Games/SoloStone`.

You need:
- **Steam Linux Runtime 3.0 (sniper)** and a Proton version (e.g. **Proton 10.0** or **Proton - Experimental**) installed in Steam on your Deck.
- About **13.5 GB** free on the Deck's internal storage for the first install.
- One of the three SoloStone launchers:
  - **Windows launcher:** open **SoloStone** and click **Steam Deck…** in the bottom bar (uses your installed Windows Hearthstone copy).
  - **macOS launcher:** open **SoloStone** and click **Steam Deck…** in the bottom bar (or run `SoloStone --quiet deploy-deck` / `export-deck`).
  - **Linux launcher (CLI):** run `solostone deploy-deck` or `solostone export-deck --out <folder>`.

> **macOS note:** Steam Deck runs the **Windows** version of Hearthstone (`Hearthstone.exe`) under Proton, not the macOS `Hearthstone.app` bundle. On macOS, **Update Only** works out of the box for a Deck that already has SoloStone installed. For a **Full Install** from macOS, select an external Windows Hearthstone folder (containing `Hearthstone.exe`).

---

## Method 1: Over Wi-Fi / LAN (SSH) — Recommended

This does the full install remotely and makes every future SoloStone update a **1-click update** (no re-copying the 13 GB game).

1. **One-time setup on your Steam Deck:**
   - Switch to **Desktop Mode** and open **Konsole**.
   - Run:
     ```sh
     passwd && sudo systemctl enable --now sshd
     ```
   - Follow the prompts to set a password for the `deck` user (if you haven't already).
2. **From Windows or macOS (GUI):**
   - Click **Steam Deck…** → **Over Wi-Fi / LAN (SSH)**.
   - Enter your Deck's hostname (`steamdeck.local`) or local IP address, username (`deck`), and password (or pick an SSH private key). Your password is never saved to disk.
   - Click **Check Steam Deck**. Confirm the SSH host key fingerprint the first time you connect.
   - Optionally check **Copy my PC/Mac saves to Steam Deck** (existing Deck saves are always backed up first).
   - Click **Deploy to Steam Deck** (first time) or **Update Steam Deck** (later updates).
3. **From Linux (or macOS CLI):**
   ```sh
   solostone deploy-deck --host steamdeck.local --user deck
   # Update an already-installed Deck (keeps client and saves):
   solostone deploy-deck --update-only
   # Use an SSH key and copy local saves:
   solostone deploy-deck --key ~/.ssh/id_ed25519 --include-saves
   # Full install using a specific Windows Hearthstone folder:
   solostone deploy-deck --full --source /path/to/Hearthstone
   ```
   You will be prompted for your password (or set `SOLOSTONE_DECK_PASSWORD` / pass `--key`) and to confirm first-time or changed host key fingerprints. Pass `--trust-host-key` only for a first-time key in non-interactive scripts; changed keys always require interactive confirmation.

If Wi-Fi drops during the 13 GB first copy, just run deploy again — it resumes from the files already uploaded.

> **Why not a direct USB-C cable?** Stock SteamOS defaults to USB Host mode with no built-in MTP/mass-storage gadget mode, so your PC/Mac does not see a plugged-in Deck over a plain USB-C cable. Use SSH (above) or a USB flash drive / LocalSend (below).

---

## Method 2: Export Package (USB Drive / microSD Card / LocalSend)

No SSH, no password, and no terminal commands to type.

1. **From Windows or macOS (GUI):**
   - Click **Steam Deck…** → **Export Package (USB / LocalSend)**.
   - Choose either:
     - an **exFAT** USB flash drive or microSD card (FAT32 cannot hold files larger than 4 GB), or
     - a local folder to send wirelessly with **LocalSend** (available in Discover on Steam Deck and on Windows/macOS/Linux).
   - Pick **Full Install** (first time) or **Update Only** (later updates), and optionally check the saves checkbox. On macOS, **Full Install** asks for a Windows Hearthstone folder (`Hearthstone.exe`).
   - Click **Export Steam Deck Package**.
   - *(CLI equivalent on Linux or macOS with `--quiet`:)*
     ```sh
     solostone export-deck --out /path/to/usb-or-folder
     solostone export-deck --out /path/to/usb-or-folder --update-only
     solostone export-deck --out /path/to/usb-or-folder --full --source /path/to/Hearthstone
     ```
2. **On your Steam Deck (Desktop Mode):**
   - Open the exported `SoloStone-SteamDeck` folder in Dolphin.
   - Double-click **`Install SoloStone on Steam Deck.desktop`** (allow running if prompted).
   - *(Fallback: right-click inside the folder → **Open Terminal Here** → run `bash install-on-deck.sh`.)*

The script installs SoloStone into `~/Games/SoloStone` (or updates it in place if already installed) and adds a Non-Steam shortcut automatically.

---

## Playing in Gaming Mode

1. Return to **Gaming Mode** and find **SoloStone** under **Non-Steam Games**. SoloStone automatically adds the shortcut with its branded icon, library poster, wide recent-games tile, hero banner, and title logo.
2. Open its controller settings and set **Controller Layout** to Valve's **"Mouse Only"** template (touchscreen, right trackpad mouse, R2 left click, L2 right click).
3. Press **Play**. Do **not** force a Steam compatibility tool on the shortcut — SoloStone's launcher starts Proton itself inside the offline network namespace.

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
