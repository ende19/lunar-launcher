# Lunar Roleplay Launcher

Windows launcher for the Lunar Roleplay HogwartsMP server. The player signs in with Discord, the launcher
checks they hold an allowed role (whitelist or staff), installs the ArcaneMP build approved by staff, then starts
the game through the ArcaneMP launcher with a join link:

```
arcanemp://<host>:<port>?password=<server password>&ticket=<Discord access token>
```

The game server verifies the ticket with Discord itself and links the player's signed ArcaneMP
`accountId` to their Discord account. The launcher is **not trusted**: it holds no secrets, and a
hand-made link still needs a real Discord sign-in with the role. Its own role check exists only to show a
clear message early.

This repository is public so anyone can check what the launcher does. It contains no secrets, server
addresses or passwords; those live only in a git-ignored `launcher.json`.

## What it does on your PC

- Opens your browser on Discord's official sign-in page. The launcher never sees your Discord password.
- Asks Discord only for `identify` (your user ID and name) and `guilds.members.read` (your roles in the
  Lunar Roleplay server). It cannot read messages, servers you are in, or your email.
- Listens on `127.0.0.1` (your own PC only, not the network) for up to 3 minutes to receive the sign-in.
- Remembers your Discord sign-in so you do not sign in every time: the access and refresh tokens are saved in
  `%LOCALAPPDATA%\LunarRoleplay\discord-session.bin`, encrypted with Windows DPAPI for your Windows user, so
  the file is useless on another PC or account. On **Avvia** the launcher renews the token without the browser
  and checks your role again. **Esci** deletes the file and asks Discord to revoke the sign-in. You can also
  remove the launcher's access in Discord under *Impostazioni → App autorizzate*. Like any saved sign-in, a
  program running as your Windows user could read it.
- Reads [`client-version.json`](client-version.json) from this repository to learn which ArcaneMP build is
  approved, downloads that build from MafiaHub's official server (`api.mafiahub.dev`), checks its SHA-256, and
  extracts only the `client` folder into the install folder you choose. The server folders
  in the same zip are skipped. The launcher never hosts or changes ArcaneMP files.
- Copies `ArcaneMP_launcher.json` (your Hogwarts Legacy folder) from an existing ArcaneMP install, if any, so
  you do not have to pick the game again.
- Reads your public ArcaneMP account ID from `client\logs\ArcaneMP.log` to show it for support. It never
  opens `account.key`, the private key that identifies you: never share that file with anyone. The key lives
  in `%LOCALAPPDATA%\MafiaHub`, so installs and updates never change your account ID.

## How it works

First the player signs in with **Accedi con Discord** (top right). It opens Discord's authorize page with the
scopes above, and Discord redirects to `http://127.0.0.1:<redirectPort>/callback`, where the launcher listens on
a raw loopback socket (no admin rights needed). The token is used against
`GET /users/@me/guilds/<guildId>/member` to read the display name and roles. Until the player is signed in with
an allowed role, the main button and **Ripara** stay disabled. Once signed in, the top right shows a chip with the
Discord picture (the server profile picture, else the account's, else Discord's default, from
`cdn.discordapp.com`), the name and **Esci** (from 0.4.8).

The main button then changes with the install state:

1. **Installa** (ArcaneMP not installed) opens a small setup window asking where to install. The default is
   `%LOCALAPPDATA%\LunarRoleplay\ArcaneMP`; picking a folder that already holds other files installs into a
   `Lunar Roleplay` subfolder of it. The folder must be empty or an earlier Lunar Roleplay install. The download
   shows a progress bar with size, speed and time left. The chosen folder is remembered in
   `%LOCALAPPDATA%\LunarRoleplay\settings.json`.
   **Hai già ArcaneMP? Collega la tua installazione** in the same window links an ArcaneMP the player already
   has, for when it is not found on its own: they pick its `client` folder (the one with `ArcaneMPLauncher.exe`)
   or the folder that holds it. If its key files match the approved build's hashes it is kept as it is, with no
   download; otherwise the approved build is installed into that folder (an update or a downgrade), replacing
   its `client` folder but keeping the game path setting and the logs. It then works like any other install.
   The folder must be writable; a client not kept in a folder named `client` is refused.
2. **Aggiorna** (staff approved a newer build) reinstalls in the same folder.
3. **Avvia** applies an approved update if one appeared meanwhile, renews the Discord sign-in and checks the
   role again, then starts `ArcaneMPLauncher.exe` directly with the link as its argument, not through the
   `arcanemp://` / `hogwartsmp://` URL handlers, which can point to an outdated exe. If the sign-in can no
   longer be renewed, it asks the player to sign in again at the top right.

**Ripara** downloads and reinstalls the approved build in the same folder.

## ArcaneMP version control

Staff decide when players update. The approved build is in [`client-version.json`](client-version.json) on
`main`; the launcher reads it from `raw.githubusercontent.com` each time **Avvia** is pressed.

| Field | Meaning |
| --- | --- |
| `version` | Shown to players, e.g. `1.15.1` |
| `modId`, `buildId` | The build's IDs in its MafiaHub download URL `https://api.mafiahub.dev/mods/<modId>/builds/<buildId>/download` |
| `clientFolder` | Folder inside the zip that holds the client, e.g. `ArcaneMP-1.15.1/client` |
| `sha256`, `size` | Checksum and size in bytes of the zip; a download that does not match is refused |
| `serverHost`, `serverPort` | Optional. Game server address used by **Avvia** and the server status; overrides the one built in from `launcher.json` |

The card shows the server status under the main button (from 0.4.3, in the title bar until 0.4.7): a green dot when a TCP connection to `serverHost:serverPort`
opens, a red one when it does not. It checks at start and every 30 seconds and sends no data, so the router must
forward TCP as well as UDP on the game port.

To move the game server to a new IP, change `serverHost` here and push to `main`: launchers from 0.4.1 on pick it
up at the next start, no new release needed. If GitHub cannot be reached, the address built into the launcher is
used.

On **Avvia** the launcher:

1. Reinstalls when the installed build differs from the approved one, or when `ArcaneMPClient.dll` or
   `ArcaneMPLauncher.exe` no longer match the hashes recorded at install (for example after ArcaneMP updated
   itself).
2. Downloads the zip with a progress readout, verifies size and SHA-256, extracts the client folder to a
   staging folder, then swaps it in. The previous client is kept until the swap succeeds. The game must be closed.
3. If `client-version.json` cannot be reached, keeps playing on the build already installed.

To approve a new build:

1. Update the game server to the new HogwartsMP/ArcaneMP version first, or at the same time.
2. Download the build's zip from its MafiaHub URL, then compute its checksum and size:
   ```powershell
   Get-FileHash ArcaneMP-x.y.z.zip -Algorithm SHA256   # sha256 (write it in lowercase)
   (Get-Item ArcaneMP-x.y.z.zip).Length               # size
   ```
3. Check the zip's top folder name for `clientFolder`, and put the SHA-256 of the extracted
   `client\ArcaneMPClient.dll` and `client\ArcaneMPLauncher.exe` under `files` (they let a linked install be
   recognised as the approved build; without them a linked install is always reinstalled). Update
   `client-version.json` and push it to `main`.
   Players get the new build the next time they press **Avvia** (GitHub may cache the file for a few minutes).

ArcaneMP's own launcher also checks MafiaHub for updates on start. If it moves to a newer build, the launcher
notices the changed files on the next **Avvia** and puts the approved build back.

## Game files

Lunar Roleplay adds a few files of its own to the game folder: today its Wwise sound banks, which the game only reads
from `Phoenix/Content/WwiseAudio/Windows/` (ArcaneMP cannot send them with a resource). `client-version.json` lists
them under `gameFiles` (from 0.4.9):

```json
"gameFiles": [
  { "path": "Phoenix/Content/WwiseAudio/Windows/lunar_sorting.bnk",
    "url": "https://github.com/ende19/lunar-assets/releases/download/audio-20261210-1306/lunar_sorting.bnk",
    "sha256": "<sha-256>", "size": 577053 }
]
```

On **Avvia**, after the ArcaneMP check and the sign-in, the launcher finds the game folder in ArcaneMP's own
setting (`game_path` in `client/ArcaneMP_launcher.json`), and for each file that is missing or differs from its
hash it downloads it (progress in the bar), checks size and SHA-256, and moves it into place. Then the game starts.

- Files come only from `ende19/lunar-assets` releases and go only to `Phoenix/Content/WwiseAudio/Windows/*.bnk`
  inside the game folder; one invalid entry drops the whole list (the rest of `client-version.json` still applies).
- Nothing here stops a player from joining: without a game path, a connection or write access, the game starts with
  the files it already has, and the next **Avvia** tries again. Launchers before 0.4.9 ignore `gameFiles`.
- Staff publish banks from the lunar-mod repo with `node scripts/audio/publish-banks.cjs`: it builds them, creates
  the `ende19/lunar-assets` release, downloads them back to check them, and writes and pushes `gameFiles` here.

## Launcher updates

The launcher updates itself. `client-version.json` carries a `launcher` entry with the latest release:

```json
"launcher": {
  "version": "0.4.5",
  "url": "https://github.com/ende19/lunar-launcher/releases/download/v0.4.5/LunarLauncher.exe",
  "sha256": "<sha-256 of the exe>",
  "size": 51431694
}
```

When `version` is newer than the running launcher, the main button becomes **Aggiorna** (it needs no Discord
sign-in, and **Avvia** waits until the launcher is updated). On click it downloads the exe (only from this
repository's GitHub releases), checks size and SHA-256, renames itself to `LunarLauncher.old.exe` (Windows allows renaming a
running exe, not overwriting it), moves the new exe into its place, starts it and closes. The new launcher deletes
the `.old.exe`, comes to the front and says it was updated. The exe keeps its name and folder, so shortcuts keep
working.

If the update fails (no connection, a folder it cannot write to such as `Program Files`), the launcher says so
and the button stays on **Aggiorna**; for an unwritable folder it also opens the release page. An invalid
`launcher` entry is ignored. Launchers before 0.4.5 ignore the entry entirely (they have to be downloaded by hand
once), and 0.4.5 updates without asking.

### Releasing

From a clean `main` that is pushed, raise `<Version>` in `src/LunarLauncher/LunarLauncher.csproj`, commit and push,
then in PowerShell:

```powershell
scripts/release.ps1 -Notes "Prima novità.", "Seconda novità." [-DryRun]
```

It builds the exe, creates the GitHub release `v<version>` with Italian notes and the SHA-256, checks the
uploaded file, then writes the `launcher` entry into `client-version.json` and pushes it, which is when installed
launchers start offering **Aggiorna**. `-DryRun` only builds and prints the notes and the entry.

## Discord application setup

1. In the [Discord Developer Portal](https://discord.com/developers/applications), create an application.
2. **OAuth2 → Redirects**: add exactly `http://127.0.0.1:53134/callback` (or your `redirectPort`).
3. **OAuth2 → Public Client**: turn it on for `authFlow: "pkce"`, so the code can be exchanged without a
   client secret. If Discord still answers `invalid_client`, set `authFlow` to `"implicit"`.
4. Never put the client secret in the launcher. It is not needed.

## Configuration

Copy `launcher.example.json` to `launcher.json` in the repository root and fill it in. `launcher.json` is
git-ignored and embedded into the exe at build time; a `launcher.json` next to the exe overrides it.

| Field | Meaning |
| --- | --- |
| `clientId` | Discord application ID (public) |
| `guildId` | Lunar Roleplay Discord server ID |
| `roleIds` | Role IDs that may play, e.g. the whitelist role and the staff role; any one is enough |
| `serverHost`, `serverPort` | Game server address (default port 27015) |
| `serverPassword` | Server password, or `""` |
| `redirectPort` | Loopback port registered as the Discord redirect |
| `authFlow` | `"pkce"` (preferred) or `"implicit"` |

Everything in `launcher.json` ends up inside the published exe and can be read by anyone who has it,
including `serverPassword`. Treat it as public; the whitelist on the server is what keeps people out.

## Build

Requires the .NET 9 SDK.

```powershell
dotnet build src/LunarLauncher                       # development build
dotnet publish src/LunarLauncher -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

The published `publish/LunarLauncher.exe` runs without installing .NET. It is unsigned, so Windows
SmartScreen warns on first launch until it is code-signed.

## Security notes

- The ticket is a Discord access token limited to `identify` and `guilds.members.read`. It passes to the game
  as a process argument. The launcher keeps it, with the refresh token, only in the DPAPI-encrypted file above.
  **Esci** revokes both (best effort; they also expire or stop working when access is removed in Discord).
- The server must treat the ticket as the only proof of Discord identity. Steam, Epic, Discord and hardware
  IDs reported by the game client can be forged.
- A future website with Discord login can issue the same link; the server check is the same.

## Assets

- `src/LunarLauncher/Assets/lunar-logo.png`, `lunar-icon.png`, `lunar.ico`: the Lunar Roleplay logo kit (logo, star
  mark, app icon). They belong to Lunar Roleplay.
- `src/LunarLauncher/Assets/Marcellus-Regular.ttf`: the Marcellus typeface by Astigmatic, used for headings and the
  main button, under the SIL Open Font License (`Marcellus-OFL.txt`).

- `src/LunarLauncher/Assets/social-*.png`: Instagram, TikTok, YouTube and Discord icons from
  [Simple Icons](https://simpleicons.org) (CC0), rendered white. The website icon is drawn in code.

Social links (bottom right) are set in `src/LunarLauncher/SocialLinks.cs`. An empty URL is a placeholder that shows
"in arrivo" on hover and does nothing.

The window has no Windows frame: drag it from any empty area; minimise and close are top right.

## Discord brand

The sign-in button follows Discord's [button guidelines](https://docs.discord.com/developers/discord-social-sdk/design-guidelines/branding-guidelines#buttons)
(Blurple style). `src/LunarLauncher/Assets/discord-logo-white.png` is the official white Discord logo from
[discord.com/branding](https://discord.com/branding), rendered from its SVG without changes. Discord and its logo
are trademarks of Discord Inc.; this launcher is not made or endorsed by Discord.
