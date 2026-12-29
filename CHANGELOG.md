# Changelog

## 1.0.25
- Fixed: Hostel Warehom put you in the wrong part of the building. It now puts you at the hostel counter, on the right floor.

## 1.0.24
- Fixed: a trip could drop you at a door you had never used, past a locked one (Redemption Militia from the Bazaar side). You now arrive only at a door you have walked through yourself; otherwise at the way you first came in.

## 1.0.23
- Fixed: some buildings were listed twice under two names. Bizarre (Bar Bizarre), Meatshop (Butchershop), OS Power Company (Power Company), Speakeasy and Shroom Farm now appear once.

## 1.0.22
- Fixed: places you had never entered were listed. The setting for that was on by default; it is now off (General > ListUnvisitedPlaces).
- Fixed: several shop names led to the wrong building: Textile Mill, Ankea, Meatshop, OS Clothing, OS Power Company and Pawn Shop.
- Fixed: Bazaar shops (Bank, Bizarre, Casino, General Trader, O-Iron and others) were listed under Tenement.
- Fixed: Mines > Tenement took you to the motel. It now takes you to the tenement mine entrance, and is listed once that marker is on your map.
- ATM, both Portapotties, Ore Drop Off and Elevator to Exit now put you beside the thing itself instead of inside a nearby building. They are listed once their marker is on your map.

## 1.0.21
- The trip now fades to black when you set off and fades back in when you have arrived, for every trip to another place. For a waypoint it fades in once you stand on it, so you never see the entrance first. Setting Arrival > BlackScreenUntilPlaced turns it off.
- New setting Arrival > FrontDoors: a whole-place trip comes in through the main door. By default Tenement B arrives from the Open Sewer street instead of the mine tunnels.

## 1.0.18
- Fixed: the window could still show no text on some systems. It now tries more fonts (Arial, Segoe UI, DejaVu, Unity's built-in font, then any installed font that draws) and only uses one that actually draws.

## 1.0.17
- Fixed: the Fast Travel window showed no text on systems without the typewriter fonts (Proton/Wine, some Windows installs). It now checks the font is installed and draws, and falls back to the game font otherwise.

## 1.0.16
- Fixed: travelling to a waypoint in another place now puts you on it with a single SET OFF (the game used to move you to the entrance afterwards, so you had to set off twice).

## 1.0.15
- New: waypoints of your own. Press NEW WAYPOINT in the list, type a name, and the spot you stand on is saved with the way you were looking and how high you were. Travelling there puts you on it and turns you the same way.
- New: DELETE WAYPOINT removes one of your waypoints, after a Yes / No question (Enter = Yes, Esc = No).
- In the name box, Enter saves the waypoint and Esc cancels it.
- Waypoints are kept in your save, per character.

## 1.0.10
- Fixed: after travelling from the search list, movement and menus stayed locked until restart.

## 1.0.9
- Searching with quotes, e.g. "Tenement", matches place names only, so the group and scene headers no longer pull in every place in that group.

## 1.0.8
- The search box works: type a place's name, group or scene to filter the list. Typing no longer triggers game hotkeys.
- Esc leaves the search box (the filter stays); a second Esc closes the list.

1.0.7
- F5 opens the "Where to?" list. It shows the places you have entered, the walk time to each, and the buildings and shops inside them.
- Travel by foot: the hours pass with the game's own waiting, and you arrive at the door you came in by. Buildings and shops put you at their spot.
- Esc closes the list instead of opening the pause menu.
- You can't set off while too hungry, thirsty, hurt or in a conversation, or while being arrested.
