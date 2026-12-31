# Discord Status

A [ChaosGate](https://github.com/dotChaosGate/ChaosGate) plugin for .hack//Epitaph. It shows your character and where you are as your Discord status:

```
Playing Epitaph
Izik, Lv 50 Heavy Axeman
Δ: Dungeon
```

The second line is the server's symbol and `Area`, `Dungeon` or `Root Town`. Turn the plugin on and keep the Discord desktop app open; there is nothing else to set up.

## Settings

Press square on the game's Status screen: the box at the bottom shows what you share. Up and down pick a line, circle or left and right change it, and square or cross closes it. The same options are in the plugin's settings, and in the game under **AddOns** with [AddOns Menu](https://github.com/Iziksquirel/AddOnsMenu).

- **Show where I am**: everywhere (default), only in areas and dungeons, or only in root towns. Elsewhere the status says `Δ: Area Hidden`.
- **Show my name, level and class**: on by default.
- **Show the area's name**: off by default. When on, the status says `Δ: Cursed Imprisoned Altar` or `Δ: Mac Anu`.
- **Own Discord app ID (optional)**: use a Discord app of your own, for example for another name after "Playing".

If the status doesn't show, check that sharing your activity is allowed in Discord's settings.

## How it works

- Reads only your own character's name, level and class, the server, the town and the three words of the current area. The game shows all of these to you. No login data or server address is read.
- Automates nothing. The only thing it changes in the game is the Status screen's box at the bottom, for the options. That is a code cave with three jumps ([`status_page.asm`](dev/status_page.asm)), put in only when the game's code is exactly that of client 0.1.825a. In other versions the options are in the plugin's settings only. While the Custom HUD plugin draws the game's menus, the options and their hint are drawn in its look.
- Talks only to the Discord app on the same PC, through its local pipe (`discord-ipc-0` to `-9`). Discord then shows the status to the people who can see your activity.
- Finds the game's field and town scenes with two root watches. The signatures come from [AreaMap](https://github.com/dotChaosGate/AreaMap) (MPL-2.0).
- [`AreaWords.cs`](DiscordStatus/AreaWords.cs) lists the game's area words by number. Made for client 0.1.825a as updated on December 31, 2026.

## Build

With the .NET 8 SDK, against a ChaosGate checkout or an install:

```
dotnet build DiscordStatus -c Release -p:ChaosGateRepo=<full path to a ChaosGate checkout>
dotnet build DiscordStatus -c Release -p:ChaosGateFramework=<ChaosGate install>\framework
```

## License

[MIT](LICENSE)
