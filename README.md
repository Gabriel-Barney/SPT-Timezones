# Main Timezones for SPT 4.1.6

Each map has an editable time offset relative to SPT's normal game clock. For example, when Customs is at 12:00, Woods is at 14:00 and Shoreline is at 16:00 with the supplied defaults. Time keeps advancing at SPT's normal rate.

The mod adjusts the map-selection clock and the actual raid clock used by the sky, watches, raid intro and client-side systems that read raid time. Both normal raid time choices keep their 12-hour separation. Factory keeps its fixed day/night starting times with its configured offset added.

## Install

Extract `MainTimezones-SPT-4.1.6-1.2.0.zip` into the SPT game folder containing `EscapeFromTarkov.exe`. The files should land here:

```text
BepInEx/plugins/MainTimezones/MainTimezones.dll
BepInEx/config/local.main.timezones.cfg
```

Restart the game. This is a BepInEx client plugin; no server mod is needed. The startup log should say `Main Timezones 1.2.0 loaded for SPT 4.1.6`.

When updating, preserve your existing config rather than extracting the ZIP's default config over it. `Build.ps1 -Install` automatically preserves existing settings.

## Customize

Open **F12 -> Main Timezones -> Map offsets (hours)**, or close the game and edit `BepInEx/config/local.main.timezones.cfg`.

- Positive values move a map ahead; negative values move it behind.
- Values are **game hours relative to SPT**, not real-world UTC zones. `1.5` means 1 hour 30 minutes.
- Allowed range: -23.99 to +23.99 hours. The clock wraps across midnight normally.
- Config changes affect the next raid. An active raid keeps its time, avoiding sudden lighting jumps.
- Set a map's offset to `0` for its normal SPT time. Set **Enabled** to false to disable the mod for subsequent raids.
- **Respect random time** defaults to true: choosing randomized raid time bypasses the offset. Turn it off to shift random times as well.
- **Respect custom start hour** (Fika only) defaults to true: a start hour the host picks in Fika's raid settings is used as chosen. Turn it off to shift a chosen hour by the map offset too.
- A custom map whose ID BepInEx cannot store as a config key (it contains `=`, `[`, `]`, quotes, `\`, a tab or a newline) keeps vanilla time; the log says so once.
- Selecting a custom map creates its own config entry using **New map default offset hours**. Map IDs are matched without case sensitivity. Icebreaker has an entry already.

| Map | Default offset | Config key |
| --- | ---: | --- |
| Customs | 0 | `bigmap` |
| Woods | +2 | `woods` |
| Shoreline | +4 | `shoreline` |
| Interchange | -2 | `interchange` |
| Reserve | -4 | `rezervbase` |
| Lighthouse | +6 | `lighthouse` |
| Streets of Tarkov | -6 | `tarkovstreets` |
| Ground Zero, both level variants | -8 | `sandbox`, `sandbox_high` |
| Factory day and night | +1 | `factory4_day`, `factory4_night` |
| The Lab | +3 | `laboratory` |
| Labyrinth | -3 | `labyrinth` |
| Terminal | +8 | `terminal` |
| Icebreaker backport | -10 | `icebreaker` |

Factory, Labs and other indoor maps may have baked or fixed lighting that does not visibly respond to a clock change. The indoor clock offset remains configurable. Ground Zero's two variants and Factory's two modes are separate entries, so you can split their offsets if desired.

## Compatibility and scope

Built against the locally installed SPT 4.1.6 / EFT 0.16.9 managed assemblies. The mod validates its patch targets on startup and removes its patches if initialization fails.

Hideout time, trader restocks, crafting, raid duration and weather settings are unaffected. Server-generated time-dependent spawns or loadouts still follow the server's own calculations; this client plugin changes the displayed and simulated raid time. A plugin that replaces raid weather initialization or resets the clock later may override the offset.

## Fika setup

Fika support is optional: the same plugin still works in ordinary single-player SPT. It uses the host/client role API described in the [Fika modding guide](https://wiki.project-fika.com/modding-fika). It was checked against the released **Fika client 2.4.3 and 2.4.6** DLLs and, from version 1.2.0, **Fika.Headless 1.5.3**, all for SPT 4.1.6.

1. Install this version on the raid host and every joining player's SPT installation.
2. If using a headless host, install it in that separate game installation too. A [Fika headless client](https://wiki.project-fika.com/advanced-features/headless-client) hosts the raid, so its config controls the map offsets. Version 1.1.0 loaded on a headless host but never shifted its clock; use 1.2.0 or later there.
3. Customize the host's `BepInEx/config/local.main.timezones.cfg`. Copy those settings to the other players for matching map-selection previews.
4. If the Fika server enforces a mod list, add `local.main.timezones` to the existing `mods.required` array in `fika.jsonc`, preserving the other entries. See Fika's [required/optional mods guide](https://wiki.project-fika.com/faqandguides/set-up-required-optional-mods).
5. Restart each game instance after installing or updating the DLL.

Only the actual raid host applies a map offset. Fika's existing clock synchronization carries the shifted clock to joining players. Fika keeps only the first host clock a joining player receives and does not hand it to the sky, so the mod binds the sky to that same accepted clock. Later host packets, which Fika ignores, never move the sky. A reconnect starts a new Fika game, which accepts the host clock again. No path adds a second offset. The host's time-flow settings remain intact.

The host's **Enabled**, **Respect random time** and **Respect custom start hour** settings govern the raid. A joining player's different offsets or disabled local toggle do not override the host clock. Pre-raid map-selection previews use each player's local config; they may differ until the host clock arrives if configs differ. When a headless instance hosts, the player who clicked **HOST RAID** is still a joining client for this purpose.

A headless host does not run the normal raid start-up that player hosts use. Fika.Headless creates its own `HeadlessGame`, which builds the raid clock itself and never calls `InitWeather`. The mod therefore patches `HeadlessGame.Create` and its `DoWeatherThings` step as well. As soon as Fika.Headless has finished setting the clock, and before Fika announces the new game to other mods, the mod shifts it once; that clock is shared by the headless world and sky and is the one sent to joining players. Headless Factory raids use Fika.Headless's fixed day/night times plus the configured offset, matching the menu preview.

Look for `Fika <version> detected: only the raid host applies offsets` at startup. A headless host also logs `Fika headless 1.5.3 detected: headless-hosted raids use this installation's map offsets`. Player hosts log `Map <map ID>: <offset> hours; local raid time ...`, headless hosts log `Map <map ID>: <offset> hours; headless raid time ...`, and joining clients log `Fika host clock received for <map ID>` when synchronized. If an incompatible Fika API is detected, the mod logs an error and removes its own patches. If only the Fika.Headless API is unrecognized, the mod logs an error and headless-hosted raids keep vanilla time; everything else keeps working.

Fika support has passed automated checks against the release DLLs and simulated host/client/headless callbacks with real Harmony. A live two-player raid, reconnect, headless raid and map transition have **not yet been tested**. Other Fika versions are not verified.

## Check in game

1. Select Customs, then Woods. With defaults, Woods should be two game hours ahead.
2. Enter a normal Woods raid and check the displayed time and lighting. Look for `Map Woods: +2 hours` in `BepInEx/LogOutput.log`.
3. Repeat with another map, a scav raid and Factory day/night.
4. Change an offset to `1.5`, then enter another raid. It should shift by 90 minutes.
5. Try a map transition: the destination raid should use that map's offset. Transitions have not been verified in a running game.

For a Fika check, deliberately set a different Woods offset on a joining client, then enter a host's Woods raid. After synchronization, the client and host should show the host's shifted time and lighting. Repeat after reconnecting and, if used, with a headless host. Compare their displayed time at the same moment; game time continues advancing.

The automated suite passed **104 regression and installed-DLL compatibility checks** with Fika 2.4.6 and Fika.Headless 1.5.3 supplied, plus **61 callback checks** using real Harmony with a test game/Fika/headless API. It covers midnight wrap, fractional offsets, defaults, repeated-clock protection, menu map switching, Factory, random-time and chosen-hour settings, disabling, invalid custom map IDs, host authority, conflicting client configs, repeated host packets while players load, reconnects and headless-hosted raids. Release-DLL checks verify Fika's clock serializer, its keep-the-first-clock guard, its chosen-hour handling and the patch targets. Headless checks verify that the headless host bypasses `InitWeather`, finalizes one shared clock in `DoWeatherThings` before announcing the game, never replaces it afterwards, and sends it to joining players. The callback fixture does not launch EFT or send real multiplayer traffic, so these checks do not substitute for live raid tests.

## Build from source

Requires a .NET 9 or newer SDK and an SPT 4.1.6 installation. Game references are read directly from that installation; no proprietary game DLLs are included in the ZIP.

```powershell
.\Build.ps1 -SptRoot 'F:\SPT 4.1.6 - Singleplayer'
.\Build.ps1 -SptRoot 'F:\SPT 4.1.6 - Singleplayer' -Install
```

The build compiles the plugin, runs regression and installed-game compatibility checks and the Harmony callback fixture, and creates the ZIP under `dist`. If `BepInEx/plugins/Fika/Fika.Core.dll` is installed, it also checks that release's clock API, plus `Fika.Headless.dll` from the same folder when present. To check a separate Fika release without installing it:

```powershell
.\Build.ps1 -SptRoot 'F:\SPT 4.1.6 - Singleplayer' -FikaAssembly 'C:\path\to\Fika.Core.dll' -FikaHeadlessAssembly 'C:\path\to\Fika.Headless.dll'
```

The release checks expect Fika 2.4.3 or 2.4.6 and Fika.Headless 1.5.3. Fika and game DLLs remain external references and are never packaged.

## Remove

Close the game and remove `BepInEx/plugins/MainTimezones/MainTimezones.dll`. The config can be kept for later or removed. No profile or SPT database edits are made.
