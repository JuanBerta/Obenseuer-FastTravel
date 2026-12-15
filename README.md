# Obenseuer Fast Travel

A BepInEx 6 mod for Obenseuer. Travel to any place you have already been: pick it from the F5 list and the hours it would take to walk there pass while you wait.

Nexus Mods page: https://www.nexusmods.com/games/obeseuer/mods/96

## Features

- **F5** opens the "Where to?" list with the places you have entered.
- **Walk time from the map**: the metres walked inside each place plus a few minutes for every door, stair or gate on the way. Each trip shows its time before you set off.
- **Buildings and shops** are listed under their place (for example the Money Exchange or Hostel Warehom). Choosing one puts you at its spot.
- **Search box** at the top of the list filters it by name.
- **Your own waypoints**: press NEW WAYPOINT, name the spot, and it is saved where you stand with the way you were looking and your height. Travelling there puts you there and turns you the same way. DELETE WAYPOINT removes one. Waypoints are kept in your save.
- **Fade**: the screen fades to black while you travel and back in once you arrive (for a waypoint, once you stand on it), so you never see the entrance the game loads you at first.
- Uses the game's own waiting, so events and the danger checks still apply.

## Limits

- Only places you have entered are listed. Story progress is not read, so a place you have been to but are not meant to use yet can still show up.
- Some building and shop spots are matched to the nearest door, so a few may put you at an entrance instead of the spot itself.
- You can't set off while too hungry, thirsty or hurt (turn off `CheckNeeds` to allow it), in a conversation, or while being arrested.

## Install

1. Install BepInEx 6 (be.697 or newer, x64).
2. Extract the release archive into your Obenseuer folder (where `Obenseuer.exe` is), so the DLL ends up at `BepInEx\plugins\Obenseuer-FastTravel\Obenseuer-FastTravel.dll`.
3. Start the game and press F5.

## Configuration

`BepInEx\config\com.juanberta.obenseuer.fasttravel.cfg`

- **General**: `OpenKey` (F5)
- **Time**: `MinutesPer100Metres`, `MinutesPerDoor`, `MinimumMinutes`, `CheckNeeds`
- **Arrival**: `BlackScreenUntilPlaced` (fade on or off), `FrontDoors`

## Build

`dotnet build -c Release` (references the game's DLLs and BepInEx through the project file; see `Obenseuer-FastTravel.csproj`).
