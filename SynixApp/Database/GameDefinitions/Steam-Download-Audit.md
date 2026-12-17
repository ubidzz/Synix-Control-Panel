# Steam dedicated-server download audit

## December 13, 2026 — Windows server downloads

The [catalog](../../../docs/Game-List.md) contains **300 profiles**. Of these, **295** select a Steam server package, **three** use direct server downloads and **two** have to download game files with the server. Of the 297 SteamCMD profiles, 29 require a Steam account. Access to a server tool can depend on owning the game even when the client is never downloaded.

| Profile | Download and launch behavior |
| --- | --- |
| Terraria | Synix resolves the current [standalone PC server](https://terraria.wiki.gg/wiki/Server) through [Terraria.org](https://terraria.org/api/get/dedicated-servers-names). The 1462 package supplied the Windows server and four DLLs. An installation check preserved an existing configuration and sample world. |
| Minecraft and BeamMP | The direct installers download their respective server distributions. |
| Counter-Strike 2 | [App 730](https://steamdb.info/app/730/depots/) includes the client and server. Synix requires `game\bin\win64\cs2.exe` with `-dedicated` as the first argument. |
| Stormworks | [App 573090](https://steamcommunity.com/sharedfiles/filedetails/?id=1995371855) includes the game and `server64.exe`. A fresh install of [tool 1247090](https://steamdb.info/depot/1247091/) supplied two 13 KiB programs that display a relocation notice. Synix rejects that obsolete launcher. |
| Darkest Hour | Following the [developer instructions](https://github.com/Darklight-Games/DarkestHour/wiki/Dedicated-Server-Installation), Synix installs Windows server 223240 followed by server mod 1290. It starts `System\ucc.exe server` with the mod settings. ID 1280 identifies the running mod only. |

The [review record](steam-download-audit.json) tracks the package, login, branch, configuration and Windows program of every profile. Of 297 SteamCMD profiles, 269 had matching Windows file manifests and another 17 matched Steam launch entries. The remaining 11 used depot listings and server documentation. These checks also corrected the launch paths for Killing Floor, Red Orchestra 2, Painkiller Hell & Damnation, Monday Night Combat and The Haunted. Setup and catalog details flag both shared game downloads. A metadata match alone cannot confirm a live multiplayer session.

## December 12, 2026

The first pass repaired 19 existing profiles. Windows depot file lists identified 17 launcher changes. These include CryoFall's .NET entry point and Out of Reach's Java launcher. Anonymous access failed for [Assetto Corsa Competizione](https://steamdb.info/sub/245453/apps/) and [Serious Sam HD: The Second Encounter](https://steamdb.info/app/41015/subs/). Both now use the Steam sign-in flow.

| Batch | Catalog order | Profiles | Download route |
| --- | --- | ---: | --- |
| Recent releases and new server tools | 228–241 | 14 | 13 anonymous and Past Fate with Steam sign-in |
| Additional owner packages | 242–249 | 8 | Steam sign-in |
| Dedicated launch options and game settings | 250–267 | 18 | Anonymous |
| Packaged launchers and server configuration | 268–287 | 20 | Anonymous |
| Remaining Windows tools | 288–307 | 20 | Anonymous |

The [download audit](steam-download-audit.json) records the Windows launch path and the reviewed manifest or Steam package for each addition. The 71 anonymous additions had readable Windows file lists. The other nine had a Windows launch entry and a Steam package containing the game and tool. Download access, first startup, saved settings and multiplayer connections still need live testing. Historical verification results are unchanged.

### First-start considerations

- Counter-Strike 2 and Brickadia use separate server tokens. Their SteamCMD downloads are anonymous. Synix masks tokens in previews and disables launch-file export for these profiles.
- LIMP MODE and Kaironia require local settings before starting. Renown needs the publisher's service settings in its local Engine.ini. Synix does not distribute those values.
- Assetto Corsa EVO, Legends of Aria Eternal and SCP: Containment Breach 2 open their dedicated launchers. Start and stop the session there.
- Deadswitch 3 needs Node.js. Its supplied script installs npm dependencies. Microsoft Allegiance needs manual DirectPlay setup and interactive registration. Review the game-specific instructions before using either launcher.
- The review set aside 37 tools with unresolved access and seven entries with outstanding release, Windows compatibility or service availability questions. A calendar listing alone does not establish that a dedicated server is available.

## September 29, 2026

The original review covered 227 built-in profiles and 217 distinct positive Steam AppIDs. Removing seven entries left 220 profiles, including 218 Steam downloads.

### Corrected downloads and selectors

- **Terraria** moved from obsolete [tool 105610](https://steamdb.info/app/105610/depots/) to game package 105600 in September. The December review replaced this route with the standalone PC server.
- **Stormworks:** 1247090 → **573090**, requiring Steam login/ownership. The separate Tool's public content consists of two 13 KiB launchers; the developer documents running `server64.exe` from the game installation. [Tool content](https://steamdb.info/depot/1247091/), [current game package](https://steamdb.info/app/573090/depots/), [developer guide](https://steamcommunity.com/sharedfiles/filedetails/?id=1995371855).
- **The Isle:** both profiles correctly use **412680**. Legacy now explicitly selects `public`; Evrima selects `evrima`. Legacy's map list no longer offers Evrima maps. [SteamDB branches](https://steamdb.info/app/412680/depots/).
- **GoldSrc:** all eight profiles correctly use **90**. Each supplies its game-specific `90 mod ...` setting before the update. Half-Life now explicitly selects `valve` rather than inheriting a previously used game's setting. [SteamDB shared game depots](https://steamdb.info/app/90/depots/).

A Steam AppID identifies the download package, not a unique Synix game. Do not replace a shared server ID with a retail client ID simply to make the column unique. Bundled dedicated executables are an explicitly documented exception.

### Removed from the Windows installer catalog

These removals do **not** mean the games have no dedicated servers on any platform. They mean the configured public download does not provide the Windows dedicated-server installation offered by this profile. Restricted provider downloads and Linux-only servers are not supported by this Windows installer. No installed folders, saved servers, worlds or backups are deleted. Removed source definitions remain recoverable in Git history.

| Removed profile | Previous download | Reason |
| --- | --- | --- |
| Battle Splash 2.0 | [761080](https://steamdb.info/app/761080/depots/) | The public server content is Linux-only (depots 761082/761083); Windows redistributables are not a Windows game server. |
| BattleBit Remastered | [689410](https://steamdb.info/app/689410/depots/) | App 689410 currently references an old Playtest depot, not the configured BattleBitDedicated.exe. A working public dedicated-server download for this profile was not established. |
| Deadside | [1275530](https://steamdb.info/app/1275530/depots/) | The public server depot contains only a 6-byte placeholder, with server.txt configured as the launch file. |
| DUCKSIDE | [2690320](https://steamdb.info/app/2690320/depots/) | The public Windows server depot contains only an 18-byte placeholder; restricted provider builds are not a supported public download. |
| Pavlov VR | [622970](https://steamdb.info/app/622970/depots/) | The dedicated-server content depot 622971 is Linux-only; the configured Windows server executable is not supplied. |
| Quake Live | [349090](https://steamdb.info/app/349090/depots/) | The dedicated-server content depot 349091 is Linux-only; the configured Windows server executable is not supplied. |
| Risk of Rain 2 | [1180760](https://steamdb.info/app/1180760/depots/) | The public Windows dedicated-server depot 1180761 is empty (0 bytes). |

## Distribution and test limits

- BeamMP, Minecraft and Terraria use direct downloads. AppID `0` identifies a non-Steam installer.
- A `Tool` label alone is insufficient evidence; a `Game` label alone does not rule out a bundled dedicated server.
- No historical manifest is pinned and no private branch or entitlement is bypassed.
- Catalog removals preserve saved server records, but a removed profile is no longer available for creating/installing a server and its previous built-in management behavior is not guaranteed.
- These changes take effect in a newly built Synix executable. Published installers retain their original catalogs.
