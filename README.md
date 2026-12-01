<p align="center"><img src="branding/horizon-logo.svg" width="160" alt="HORIZON logo"></p>
<p align="center">
  <img src="https://img.shields.io/github/stars/Chazut/HORIZON?style=flat-square&label=STARS&color=007ec6" />
  <img src="https://img.shields.io/github/issues/Chazut/HORIZON?style=flat-square&label=ISSUES&color=44cc11" />
  <img src="https://img.shields.io/github/downloads/Chazut/HORIZON/total?style=flat-square&label=DOWNLOADS&color=44cc11" />
</p>

# HORIZON

**Your raid ends. The world keeps going.**

Keep watching your SPT raid after death or extraction. Fly around the map and see what the bots do next.

**HORIZON 1.4.1 for SPT 4.1.6.** Solo uses Terkoiz Freecam 1.4.8 or later. Co-op uses Fika's built-in spectator camera.

## What it does

- Continue after death, extraction, or both.
- Use the mouse wheel to jump between **PMCs only** or **all living bots**.
- Follow a bot, either looking in its direction or orbiting around it with the mouse.
- When it dies or extracts, stay where you are in Freecam. Automatic switching is optional and OFF by default.
- Drag the spectator panels and watch without lingering player injury or flash effects.
- Scale the interface for your monitor, automatically or manually, and zoom with Ctrl + mouse wheel.
- Show information above bots on screen: name, type, health, SAIN personality, carried value and current action. Supports SAIN, ORBIT, COMET, QuestingBots and LootingBots when installed.
- Optionally open a list of living bots grouped and colored by squad, then click to visit. OFF by default.
- Choose HORIZON labels, BotDebug's overlay or neither. BotDebug remains optional and is never enabled by default.
- Wait for Killcam to finish, if installed.
- Keep your original raid result, loot and play time. Spectating adds no survival time.

Transits work normally. The raid timer still applies.

## Install

1. For solo SPT, install **Terkoiz Freecam 1.4.8 or later**. Fika already provides its own camera.
2. Extract the HORIZON archive into your SPT game folder. The same `BepInEx/plugins/HORIZON/HORIZON.dll` works in solo SPT and Fika. For co-op, install it on the raid host (graphical or headless) and each player PC that will use HORIZON. The SPT backend needs no installation.
3. Open **F12 > HORIZON** to change your settings.

Plugin GUID: `com.chazut.horizon`. Settings are saved in `BepInEx/config/com.chazut.horizon.cfg`; older Raid Spectator settings are imported automatically on first launch.

Updating from a build installed in `BepInEx/plugins/RaidSpectator`? Remove that old plugin folder first; keep its config to import your settings.

ORBIT, BotDebug and Killcam are optional. With ORBIT, enable **Wake for spectators** to observe awake bots.

If you use ODT's **SatelliteOverlay**, its minimap can also follow HORIZON after death or extraction. In freecam the arrow follows your camera. When you follow a bot or teammate, it tracks that actor. The minimap uses your SatelliteOverlay filters and zoom. Hold **Left Alt** or open the HORIZON menu and drag the minimap to save its spectator position. Toggle **Use SatelliteOverlay minimap** in HORIZON to turn the integration on or off. Tested with SatelliteOverlay 0.4.9.

Dynamic Maps 1.3.1 shows its own camera marker in Freecam and Fika, including when you orbit a bot or teammate. In a normal raid, use Dynamic Maps' position shortcut (**Ctrl+Shift+Z** by default). While spectating, hold **Left Alt** or open the HORIZON menu and drag the minimap. HORIZON saves that position separately for future raids.

HORIZON leaves camera tracking entirely to Dynamic Maps on version 1.3.1 and later. On older supported builds, the **Track spectator on DynamicMaps** option controls HORIZON's legacy tracking of the camera or followed actor. Older forks that backport the native camera marker also use their own tracking.

## Controls

**Fika:** Enable `allowSpectateFreeCam` on the server to use the camera, zoom and **F6** menu after death or extraction. Enable `allowSpectateBots` as well to cycle through bots, follow them and toggle BotInfo with **F3**. The raid host sends the spectator each requested bot's squad ID, current action, SAIN personality, ORBIT Ghost state, health and estimated carried value. AI mod integrations use the mods installed on the raid host. The graphical host can keep playing while a teammate spectates. Without a compatible host, the overlay shows "Host action unavailable". The separate BotDebug overlay runs on the graphical host only. Use Fika's extract shortcut (**F8** by default) to leave.

Use Freecam's usual movement controls. **Mouse wheel** visits bots; **Escape** opens the spectator menu, where you can change the bot filter, toggle BotDebug or choose **Leave raid** to save and exit.

**Bot info** is the default overlay. Press **F3** to hide or show labels while spectating. The next raid starts with the overlay selected in your settings. You can rebind F3 in F12.

Open **Bot info fields** in the spectator menu to choose what each label shows. Name, type, faction or role, SAIN personality, bot difficulty, distance, health, carried value, ORBIT Ghost status, current action and COMET squad tactics are all on by default. Each has its own switch. Use **- / +** beside a field to choose its line. Fields assigned to the same line appear together and empty lines are skipped. You can show a squad tactic on its own, or turn every field off to hide the labels. The same switches are in **F12 > HORIZON**.

In Fika, other living players get a label with their name and health. Labels show distance in metres from the free camera or from the player or bot you are following. **Show player labels** and **Show distance on labels** are both on by default. All bot actions are visible by default. Enable **Show actions only for followed bot** to hide action lines on the other labels. In freecam that filter hides every action line.

With Satellite installed in solo or on the Fika raid host, F3 uses the action labels from its live map. The default layout puts the active squad tactic above the name and the current action directly below it. A third line can explain the action, such as why a squad is extracting. **Current action** and **COMET squad tactics** can be toggled separately. Custom row assignments still apply. Without Satellite, F3 reads the available AI mods directly.

**PMC level** shows the profile level beside a USEC or BEAR bot's name. **Animate bot loot pickups** briefly displays the item name and stack count above bots that pick up gear within 25 metres of the spectator camera. Moving out of range hides the text immediately. Adjust **Loot pickup distance** in F12. The animation also respects **Show actions only for the followed bot**.

Labels have a transparent background and outlined text. They show through scenery at any distance while the bot is on screen. Use the spectator menu or F12 to limit their range, require line of sight, or choose **BotDebug** or **Off**.

Carried value estimates the entire equipped inventory, including gear and item stacks, using handbook prices. It is refreshed every five seconds; it is not profit earned during the raid. No Raid Review installation is needed.

Enable **Show bot list** in the menu or F12. Hold **Left Alt** or open **Escape**, then click a bot to move the camera or drag the list by its title. The list includes all living bot types regardless of your mouse-wheel filter. A click preserves follow mode if it was already enabled.

Press **F** to attach the camera and orbit the bot with your mouse. **R** locks the camera to the bot's viewing direction or returns to mouse orbit. Press **F** again to detach. Both keys, mouse sensitivity and camera distance are configurable in F12. Hold **Left Alt** to drag the help panel by its title, or drag the open menu by its title. Their positions are saved.

With **Follow Fika selection** enabled (default), F uses the teammate or bot selected in Fika. Clicking a name in HORIZON's bot list gives that selection priority. The server controls permission to spectate bots.

Enable **Override spectator FOV** to set a vertical field of view between 30 and 110 degrees. The camera keeps its native FOV by default. **Hide extracted weapon** is on by default and hides your held item's model locally while you spectate after extraction. Both settings are in the spectator menu and F12.

Hold **Left Ctrl + mouse wheel** to move closer/further without switching bots. In follow mode it adjusts the distance to the bot; in Freecam it moves along your viewing direction. Change the shortcut and speed in F12.

The interface automatically grows with your resolution (2x at 4K). Adjust **Interface size** in the spectator menu or **F12 > HORIZON > Interface**; disable automatic scaling if you prefer a fixed size.

---

Thanks to **Terkoiz** (Freecam), **DrakiaXYZ** (BotDebug) and **maschine** (Killcam).

[Build & testing](docs/TESTING.md) · [Changelog](CHANGELOG.md) · [MIT license](LICENSE)
