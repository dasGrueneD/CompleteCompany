# LethalFlow

> **Made for Nvidia graphics cards.** Jarvis understands speech with Whisper on the graphics card (CUDA) and the more accurate "small" model, both included. Without an Nvidia card everything still works: Jarvis then uses the CPU and the smaller "base" model, which is a bit slower and less accurate.

LethalFlow merges many small Lethal Company mods into one refined, multiplayer-ready mod, and adds its own features on top: Jarvis, a voice companion that runs on your PC, a skill tree, an in-game settings menu and a lot of ship and space features.

Made by **Green.D**, built together with Claude (Anthropic), tested with Nate.

## Feedback

- Discord: **Green.D** for questions and ideas. LethalFlow is also presented in the Lethal Company Modding Discord.
- GitHub: source code and bug reports via Issues at [github.com/dasGrueneD/CompleteCompany](https://github.com/dasGrueneD/CompleteCompany). Please attach `BepInEx/LogOutput.log` when reporting a bug.

## Installation

- Install with the Thunderstore Mod Manager, or unpack the folder `LethalFlow` into `BepInEx/plugins/`.
- Every player in a lobby needs LethalFlow with the same version and the same mod list.
- If you used one of the original mods listed under Credits, disable it. LethalFlow replaces it, and its own module stays off while the original is active.
- Libraries such as LethalLib, MoreCompany and TooManyEmotes stay separate mods.

## Modify Flow

LethalFlow has its own settings menu called **Modify Flow**, in the main menu and the pause menu.

- Every module can be switched on or off. Changes to modules take effect after a restart.
- Settings that change the game for everyone are marked **HOST**. Only the host can change them, and teammates see the host's values.
- Settings that only affect you (display, graphics, sound, keys, your own colours, your own Jarvis) stay with each player.
- A mods page lets you switch other installed mods on and off, and shows the settings of all other mods.
- English and German can be switched at the top of the menu.
- **Font size** and font weight can be changed under Modify Flow > Skill Tree.

## Jarvis

Jarvis is a voice companion that runs on your PC without internet. He listens for his name or a key, understands fixed commands and answers with a voice. Teammates can hear your Jarvis.

- **About you:** status, health, weight, inventory, battery, time, what is this worth
- **Round:** quota, money, how many credits do we still need, loot, weather, sales, contract, ship status, how dangerous is it here
- **Ship:** lights, door, new suit, teleporter, inverse teleporter, land, take off, horn, show a teammate on the terminal, fly to a moon
- **Shopping:** "buy two flashlights", "how much is a shovel". Jarvis says the price and asks before buying.
- **Communication:** messages to a teammate, to everyone or to yourself. With a switched-on walkie messages go out anywhere, without one they wait until you are back at the ship.
- **Building:** with a switched-on walkie open and close doors, switch off turrets, mines and all traps, find the exit, show the way back
- **Drone:** "drone, get the loot"
- **Emergency:** play the blackbox message of a dead teammate, revive a teammate at the bunk bed, fire a flare
- **Fun:** jokes, stories, music
- **Controls:** "stop" makes him quiet at once, "be quiet" switches his warnings off, "talk again" switches them on

Jarvis warns about monsters and hints at things, but keeps the game mysterious. He never reports deaths directly, only through the ship.

### Chat commands

The most important commands also work in the chat with "!":

`!status` `!health` `!battery` `!inventory` `!time` `!quota` `!money` `!loot` `!weather` `!sale` `!monsters` `!contract` `!ship` `!lights` `!door open` `!door close` `!tp name` `!inverse` `!land` `!takeoff` `!horn` `!wayback` `!drone` `!flare` `!crew` `!info name` `!joke` `!stop`

- Answer Jarvis' questions with `!yes` or `!no`.
- `!help` or `!commands` shows the list in the chat.
- `!name text` sends a message to a teammate, `!me text` saves a note for yourself.

### Optional AI

Jarvis can optionally ask an AI (Claude, ChatGPT or Gemini) when he does not know a command. This only happens if the host adds their own API key. The spoken sentences are then sent to the chosen provider. Without a key everything stays on your PC.

## Skill tree

Instead of having everything at once, abilities are unlocked in a skill tree with a personal tree and a team tree. Meeting the quota at the company gives points for both. The skill tree can be switched off for classic play.

## Features

### Ship and space
- **Ship windows** with shutters and a space sky
- **Planet look:** smooth planets with their own colour, clouds and storms
- **Space sky:** twinkling stars, a galaxy and a distant sun, with eclipses
- **Light from the sky:** the Milky Way tints the ship in orbit
- **Drone:** a visible drone behind the ship in space and above the roof on the moon
- **Drone view:** the outside camera monitor shows a live image from the drone in orbit
- **Plants:** grass, leaves and bushes stay visible from both sides
- **Landing approach:** space stays outside the windows until the ship really starts landing
- **Outside in space:** walk onto the catwalk and up the roof ladder in orbit
- **Two radar maps:** the terminal has its own radar map
- **Bodycam:** the right ship monitor shows the head camera of the selected player
- **Touchscreen:** use the big radar monitor directly with E
- **Ship monitors:** quota with days, loot in the ship, collected and existing loot, credits
- **Terminal:** extra commands such as door, lights, teleporter, lever, loot, refund and random moon, plus colours and a start screen
- **Hidden moons:** Embrion appears in the moons list

### Winter look
Every year from November 15 to January 31, by the host's date. Purely visual and only on your own PC. Every part can be switched off, and it takes effect immediately.
- **Snowfall** and a **white ground** on the moons, snow on roofs, rocks, trees and the ship
- **Fir garland with fairy lights** on the ship's railing, also in orbit
- Three **Christmas trees** on the ship: by the door, at the stern and on the roof (host setting)
- **White footprints** for the first steps inside a building, **breath clouds** outside
- **Christmas song** from the delivery rocket
- **Sleigh bells** when the ship takes off and a few Christmas lines from Jarvis

### Player and gear
- **Stamina** and **Regeneration** by host rules
- **Inventory plus:** more slots, number keys, quick drop, battery bar
- **Utility slot visible:** the TAB slot is shown next to the inventory
- **Drop everything** with Q
- **Flare** with L (skill): fires a red signal flare from the tank on your back, up to three per day. Monsters hear the bang
- **Fist fight** with F
- **Shop:** shotgun, ammo and knife in the store
- **Assault rifle** and revolver
- **Bigger batteries** and **dimming flashlights**
- **Spray can:** change colour and size, erase, never runs empty
- **Alone's emotes:** 64 extra emotes with music when Alone's TooManyEmotes is installed
- **Posters:** the ship shows different posters at every game start. The host puts own images (PNG/JPG) into `%AppData%\LethalFlow\poster` and everyone in the lobby sees them. A few starter posters are included. Poster packs made for LethalPosters still work
- **Signature colour:** your own colour for glowing trails and spray paint

### Display
- **HUD** for health, stamina and battery. Weight in lb or kg. Three display styles to choose from (oscilloscope box, lens with pixel face, visor edge), switchable or off in Modify Flow without a restart
- **Sonar map** (skill): the green ship map around you, right in the Jarvis display. Three levels for 10, 15 and 20 m, showing doors and radar boosters, then mines, then turrets. Never shows monsters or loot. The old line drawing is still there under "Map look". "Jarvis, drone sonar" shows the area around the drone for 5 seconds
- **Crosshair**, **hit marker** and bigger **name tags**
- **Ping:** middle mouse button marks a spot for all teammates
- **Scan list** and **hold scan**
- **Stats page:** deaths, scrap, kills, emotes, distance and more, for you across all saves and for the whole crew in a lobby
- **Sales on landing** and **moon visits**
- **Chat in frame** with scrolling
- **HD graphics:** higher render resolution and better fog, LOD and textures

### Late game and fairness
- **Save loot:** part of the loot stays when the whole crew dies
- **Revive at the bed** for credits
- **Keep purchases** when the crew is fired
- **Fairer giants**
- **Weather bonus:** scrap is worth more in dangerous weather
- **Remnants:** items and bodies of earlier crews on the moons
- **Own scrap items** with their own effects, for example an old television that shows facts about your crew while you carry it

### Monsters and traps
- **Traps hit monsters:** turrets, mines and quicksand also affect monsters
- **Masked crew:** masked enemies in crew suits that Jarvis takes for teammates
- **Possessed masks** that push themselves into your hand
- **Monster voices:** monsters sometimes speak with voice snippets of your teammates, only in memory
- **Hunt contract:** a monster to hunt per landing, with a reward
- **Laser pointer mines:** a laser pointer detonates a landmine from afar
- **Jester pops earlier**
- **Butler music:** turn the game's own butler attack music on or off
- **Watch monsters** while dead
- **Last scream:** you can still hear a teammate who just died for two seconds
- **Glowing trails:** your own footsteps glow as the way back
- **Mask ship door:** a closed ship door stops masked enemies

### Fixes
- **Vanilla fixes:** many small game bugs
- **Monster sounds:** missing or wrong monster sounds
- **Item fixes:** items lie correctly on floors and shelves
- **Melee fixes**, **weed killer fixes**, **bunker spider fix**
- **More sounds:** up to 128 sounds at once
- **Emote fix** for TooManyEmotes addon emotes
- **Performance:** outdoor NavMesh built in the background, settings applied once

## Credits

Code or files from these mods. Their licenses are in `THIRD-PARTY-NOTICES.md` and `licenses/`.

- TwoRadarMaps by Zaggy1024
- LethalFixes by 1A3Dev
- EnemySoundFixes, MeleeFixes and WeedKillerFixes by ButteryStancakes
- Matty's Fixes by mattymatty
- UnityVertexLibrary by LethalCompanyModding
- SpiderPositionFix by Fandovec03
- TooManyEmotesAddonFix by davesco
- HotbarPlus by FlipMods
- NameplateTweaks by taffyko
- Hitmarker by Zehs
- SpectateEnemies by AllToasters
- FairGiants by LegoMaster3650
- Hold Scan Button by FutureSavior
- BuyableShotgun and BuyableShotgunShells by MegaPiggy
- Remnants by KawaiiBone
- CrossHair by CTNOriginals
- Elads HUD by EladNLG
- Huntdown by doggosuki
- ShipWindows by TestAccount666
- Piggy's Variety Mod 1.4.2 by Piggy (assault rifle and revolver), used with permission. 3D models: "Low-Poly M4a1" by TastyTony and "Low-Poly Python Revolver" by notcplkerry (Sketchfab, CC BY 4.0)

Ideas from these mods, rebuilt with our own code:

- DiscountAlert by akechii
- BiggeryBattery by alexanderjoe
- Alone's TooManyEmotes by aloneluvsya, used at runtime when installed
- LethalConfig by AinaVT
- DimmingFlashlights by blink9803
- MaskedEnemyOverhaul by Coppertiel
- darmuhsTerminalStuff and OpenLib by darmuh
- MoreScreams by egeadam
- UsualScrap by etherealemil
- LethalPosters by femboytv
- BetterStamina by FlipMods
- FairAI by GoldenKitten
- LCMaxSoundsFix by Hardy
- Buyable Kitchen Knives by iyeq
- LaserPointerDetonator by Kittenji
- MoonVisitedCount by La_chips
- HDLCPatch by MintyMods
- SaveOurLoot by MrHydralisk
- Glow Steps by NicholaScott
- UnstableJester by Nebulaetrix
- Possessed Masks by OE_Tweaks
- BetterItemScan by PopleZoo
- Skinwalkers by RugbugRedfern
- LethalHands by Slap It Now
- BetterShipScreens by Swaggies
- BetterSprayPaint by taffyko
- PersistentPurchases by TheBeeTeam
- Touchscreen by TheDeadSnake
- LethalRegeneration by Toskan4134
- BunkbedRevive by ViViKo
- OpenBodyCams by Zaggy1024

Jarvis uses Vosk and Vosk models by Alpha Cephei, Piper by Rhasspy, espeak-ng, whisper.cpp by Georgi Gerganov and the ggml authors, OpenAI Whisper, onnxruntime by Microsoft and the NVIDIA CUDA runtime. Voices: pavoque and bryce from the Piper voices. Details in `jarvis/LICENSES.txt`.

Lethal Company is made by Zeekerss. LethalFlow ships no game files.

## AI notice

The code of LethalFlow was written with the help of AI (Claude by Anthropic).

## License

GNU General Public License v3.0, see `LICENSE`.
