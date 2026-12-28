# Steam Online Multiplayer Guide (CerealKiller)

CerealKiller uses **Facepunch.Steamworks** (`.NET 10`) and a custom C# `SteamMultiplayerPeer` (`MultiplayerPeerExtension`) over Valve's **Steam Datagram Relay (SDR)** — **no port forwarding, router setup, or paid servers required**.

## How It Works Right Now (Dev AppID `480`)
- `steam_appid.txt` is set to **`480`** (Valve's free *Spacewar* test AppID).
- All lobbies are tagged with `"game" = "CerealKiller_v1"` so Spacewar lobbies from other developers are filtered out automatically.
- LAN / Direct-IP (ENet) remains intact on the **LAN / Direct IP** tab.

## Hosting & Joining Online Over Steam
1. Make sure **Steam desktop client** is open and logged in on both players' PCs.
2. Open CerealKiller → **Co-op / Online Play** → **Steam Online** tab.
3. **Host:** Pick your team & map, then click **Host Steam Lobby**.
   - Once in the match, press **Esc** to open the Pause Menu and click:
     - **Invite Steam Friend** (opens the Steam invite overlay — `Shift+Tab`), OR
     - **Copy Lobby ID** (send the number to your friend on Discord/chat).
4. **Friend:**
   - Accept the Steam invite directly (works in-game or launches the game via `+connect_lobby <id>`), OR
   - Click **Refresh Lobbies** and click **Join: `<Host>` · `<Map>` (`x/4`)**, OR
   - Paste the Lobby ID into **Paste Steam Lobby ID...** and click **Join Lobby ID**.

## Testing 2 Windows on One PC
Steam only allows **one logged-in Steam account per PC**. To test solo on one computer:
1. Open **Co-op / Online Play** → **LAN / Direct IP** tab.
2. Click **Host Game** (leave IP `127.0.0.1` and port `7777`).
3. Click **Open 2nd Local Window** to launch a second player on the opposite team.

## Exporting a Build for Friends
When exporting CerealKiller from Godot for Windows (`Win64`), make sure these two files sit next to your exported `.exe` (MSBuild copies them into the `.NET` output automatically, and placing them beside the `.exe` ensures Steam loads cleanly on any PC):
- `steam_api64.dll`
- `steam_appid.txt` (containing `480` while testing, or your own Steam AppID once published)

> For Linux/macOS exports, `CerealKiller.csproj` automatically references `ThirdParty/Steamworks/Facepunch.Steamworks.Posix.dll`. You will also need the matching native `libsteam_api.so` / `libsteam_api.dylib` next to the exported binary.

## Switching to Your Own Steam AppID (Later)
When you register CerealKiller on Steamworks:
1. Replace `480` in `steam_appid.txt` with your real Steam AppID.
2. Rebuild/export — `SteamService` reads `steam_appid.txt` automatically at startup.
3. Remove `steam_appid.txt` from final Steam store depot uploads (Steam supplies the AppID automatically when launched through Steam).
