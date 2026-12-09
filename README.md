# Card Hand Limit

A Slay the Spire 2 mod that raises the combat hand limit to 30 by default. You can set it to any value from 10 to 60. Large hands use multiple rows with controller navigation between rows. Previously known as 30 Card Hand.

Click **Hide Hand** below **End Turn** or press **H** during combat to see the battlefield. In co-op, the button sits to the right of **Ping**. Use the same control to show the cards again. The hand reappears automatically when the game asks you to select cards.

[Install from Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3853098720)

## Settings and co-op

Install [BaseLib](https://steamcommunity.com/sharedfiles/filedetails/?id=3737335127) 3.4.9 or later. To change the limit in-game, enable the optional [RitsuLib](https://steamcommunity.com/sharedfiles/filedetails/?id=3747602295) and open **Mod Settings → Card Hand Limit → Maximum cards in hand**.

In solo play, the new limit applies as soon as you save the setting. In co-op, the host sets the shared limit and can update it during a fight. The update applies to everyone at the next safe point in the shared action queue. All players need the same mod version. Lowering the limit keeps cards already in hand.

## Compatibility

Co-op hand-limit synchronization was tested with Limitless 1.2.2 at its default settings in Slay the Spire 2 v0.114.0, with BaseLib 3.4.9 and RitsuLib 0.6.18. Both players used Card Hand Limit 1.2.2. The guest received the host's starting limit of 60 and both players applied the change to 47 during the same fight.

## Reporting issues

When [reporting an issue on GitHub](https://github.com/MIKEk8/sts2-hand-thirty/issues/new), include the game and mod versions, the active mod list, whether you were playing solo or in co-op, and the steps to reproduce the problem.

## Build from source

Use the .NET 9 SDK, a local copy of Slay the Spire 2, and BaseLib. Version 1.2.2 targets game version 0.114.0.

On Windows, run from the repository root in PowerShell. Set these paths to the Steam libraries where the game and BaseLib are installed.

```powershell
$steamApps = 'C:/path/to/SteamLibrary/steamapps'
$gameData = "$steamApps/common/Slay the Spire 2/data_sts2_windows_x86_64"
$baseLib = "$steamApps/workshop/content/2868840/3737335127/BaseLib/BaseLib.dll"
dotnet build HandThirty.csproj -c Release "-p:GameData=$gameData" "-p:BaseLibPath=$baseLib"
```

`GameData` must contain `sts2.dll`, `0Harmony.dll`, and `GodotSharp.dll`. The built mod is `bin/Release/net9.0/HandThirty.dll` and uses the accompanying `HandThirty.json` manifest from the repository root.
