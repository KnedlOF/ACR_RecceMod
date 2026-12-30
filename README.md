# ACR Recce

Recce for Assetto Corsa Rally, done like the real thing: drive the stage slowly, call the corners out loud, check your notes on a second pass, then have them read to you. Unofficial fan tool. No game file is changed.

[![YouTube](https://img.shields.io/badge/YouTube-FF0000?style=for-the-badge&logo=youtube&logoColor=white)](https://www.youtube.com/@KnedlOF) [![Discord](https://img.shields.io/badge/Discord-5865F2?style=for-the-badge&logo=discord&logoColor=white)](https://discord.com/invite/FfVAAgvqkJ) [![Ko-fi](https://img.shields.io/badge/Ko--fi-FF5E5B?style=for-the-badge&logo=kofi&logoColor=white)](https://ko-fi.com/knedlof)

## Install

1. Download `ACR_Recce.zip` from [Releases](https://github.com/KnedlOF/ACR_RecceMod/releases/latest), unpack it anywhere and open `ACR Recce.exe`. Keep the folder: your notes are saved in it.
2. Start Steam and press **Install and start**. That puts Recce into the game, with the mod loader (UE4SS) if there is none yet.

From then on, **Play** in Steam starts the game with Recce, and with your other in-game mods. The game opens ACR Recce by itself, out of sight, with an icon by the clock, and it closes with the game. If you recorded something, your notes open instead.

**With ACR Launcher** (not needed): close the game and drop the zip on the launcher's window. It shows up on the **Mods** page as **ACR Recce**. Then open `ACR Recce.exe` once in the game's folder, under `acr\Binaries\Win64\ue4ss\Mods\ACR Recce`, and press the same button. Your notes are then in `Documents\ACR Recce`.

If you have the older version called AcrRecce, just drop the new zip: the old one is switched off by itself, and your notes are taken over. You can then delete AcrRecce on the Mods page.

For a new version, close the app and the game and unpack the new zip over the old folder, then open the app once. If you installed it with ACR Launcher, drop the new zip there; deleting the mod in the launcher leaves your notes alone.

## Stage data

The download holds no roads, trees or pacenotes of the game. The first time a stage loads in the game, in any offline mode, the mod notes its road, its start and finish and which pacenote table it uses. That happens by itself, once per stage, and stays on your PC in `link\learned`. From then on the stage has its map, and the co-driver can read your own notes there.

## Start

1. Press **Play** in Steam or ACR Launcher. Or start Steam, open `ACR Recce.exe` and press **Start game**. The app then works in the background, with an icon by the clock: it does the listening and keeps your notes. If it isn't running, the game opens it by itself. Closing its window during the game only hides it; to see it, click **Open the editor** on the Pacenotes page or open `ACR Recce.exe` again. **Quit** on the icon's menu really stops it.
2. In the game choose **Racing > Recce**, pick a stage and a car, choose the traffic in **Session Settings** and press **Start Recce**. There is no start procedure: no red circle, no countdown, just drive off. There is no timer either; the bar at the top shows how far along the stage you are, from the start line on. There are no time penalties, and you can drive through people without being put back on the road. Leaving the road doesn't put you back either, unless you end up far from it or far below it. If the car is stuck or upside down, use the game's own respawn button. Open the Recce tile with the mouse or Enter; a gamepad or wheel button doesn't open it.

Your notebook, the wheel numbers and the suggestions are drawn by the game itself. The game's own co-driver is silent in Recce. The other modes stay as they were, unless you pick your own notes for them (next section).

**If the mod doesn't start with the game:** Steam sometimes runs with a Windows protection that blocks add-on files in the game's folder, and the mod loader is one. Close Steam and open it from its own shortcut. If that doesn't help, use **Start game** in the app, or press **Mod doesn't start?** there: it gives you a line for the game's launch options in Steam. Both start only this game without that protection; Steam's overlay doesn't show then. Clear the line before you delete or move the mod, or the game won't start from Steam. Only put mods you trust in the game's folder.

To remove the Recce mode again: **Settings** > "Show all settings" > "Take it out of the game". The mod loader goes too, if ACR Recce put it there and no other mod needs it. UE4SS is by its own authors and comes with its licence (MIT), in `ue4ss\LICENSE`.

3. Drive and say the corners. When you quit the game, your notes open in the app by themselves.

## Pacenotes on the main page

The game's first page has a **Pacenotes** button. Your stages are on the left, the sets of notes for the one you picked on the right.

- **Click a set** to use it. The game's own co-driver then reads it in Rally, Time Attack and Free Practice, with his usual voice and signs: nothing of ours is on the screen there. Recce opens the set too, and if you have ACR Launcher it is switched on there as well.
- **The game's own notes** gives him the game's notes back. If you also used **Put in game** in ACR Launcher for that stage, close the game and press it once more.
- **New notes** makes an empty set for your next Recce.
- **Open the editor** shows the app with that stage.

Online the mod changes nothing. A set that covers only part of the stage is silent on the rest.

## Several sets of notes for one stage

Every stage can have as many sets of notes as you like: Notes 1, Notes 2, or names of your own. The one marked **Drive with this** is the one that opens when you drive.

- **In the game:** Racing > Recce > **Pacenotes** (where Personal Leaderboards is in the other modes). Click the set you want, or **New notes** for an empty one, then go back and start. A set picked here is used in the other modes too, like on the main page. A stage you never drove has nothing to choose yet: the first drive writes Notes 1.
- **In the app:** click a set on the start screen to drive with it, or press **New notes**. The **...** button renames, copies or deletes a set. A copy is handy for trying changes without touching the original.

If you change your mind in the middle of a drive, restart the stage: it opens the set you picked last.

## Long stages and their shorter versions

Many stages are a piece of a longer one: Sommet de Munster is the second half of Vallée de Munster Montée. Write the notes once and copy them to the others.

- **...** on a set of notes (or **More** when it is open) > **Copy to another stage** lists every stage on the same road in the same direction. Each corner lands where it belongs, whatever the kilometres say there.
- Pick **new notes**, or a set you already have. In a set only the shared part changes, so notes from two short stages can make up a long one. What was there goes to its deleted notes (**More > Get back deleted notes**).
- **Get notes from another stage** does the same the other way: it fills the set you are in.

A stage has to have been loaded once in the game before it is in the list. The same road the other way round is not offered, because every corner is different there. This works for stages from mods too.

## Write notes by hand, without driving

- **A stage you have driven:** press **New notes** on its card, then **Write by hand**. Or open any set and press **Write by hand** at the top.
- **Any other stage:** press **+ Open any stage** on the start screen and pick it. **Corners filled in** writes a note for every corner of the road, ready to change; **Empty notes** leaves the writing to you. When you drive the stage later, these notes open by themselves.

Type the call, like `left 4 long into right 3` or just `l4 long into r3`, and press **Enter**. The app then goes on to the next corner by itself. **Write "..."** takes over what the road looks like there, **Skip this corner** leaves it out, and a click on the road goes to that place.

A stage you have loaded once in the game has its road and its corners. Before that there is no map: write with the kilometres from the start, and the map comes by itself once the stage has loaded. **More > Write all the corners for me** then fills them in. The two Livigno circuits get their map from your first drive.

## See the stage

The map shows the road. Under it is the view from the driver's seat, with the ups and downs of the stage.

- **Ride** drives you through the stage, with your notes standing at the road.
- Click the road on the map, drag along the bottom, or scroll over the view to look somewhere else. Picking a note takes you there.
- **More > Show or hide the road view** makes room for a bigger map. **More > Write all the corners for me** fills in every corner that has no note yet.

Woods and houses only show if you have made the full stage files yourself (folder `game\stages`, see `src\stagefiles`). They are made from the game's own files, so they are not part of the download.

## New notes or old ones

When you start a stage, the page says which it is:

- **NEW**: no notes for this stage yet, you are writing new ones.
- **EDIT**: you are changing the notes you already have. To begin again instead, press **Num pad *** twice at the start of the stage. That starts a new set; the old one is kept.

## Review and edit in the app

Open a stage with **Review and edit**. The map shows the road with your notes on it: orange is left, blue is right.

- **Zoom** with the mouse wheel, **move the map** by dragging it, **Whole stage** shows everything again.
- **Move a note** by dragging its dot. It follows the road.
- **Change a note**: click it on the map or in the list, then press the buttons on the right, or type the words and press Enter.
- **Add a special sign** like rocks, ice or handbrake: type a few letters in **Add another sign** and pick it from the list, or press **All signs** to see them all. The green buttons take a sign off again.
- **Add a note**: double-click the road, or press **Add note**. Dotted circles are corners measured on your drive that have no note yet; double-click one to write it.
- **Undo** (Ctrl+Z) takes back every change, one at a time. Changes are saved by themselves.
- **More** has the paper notebook, renaming, deleting, and sending to ACR Launcher.

## Three passes

1. **Write.** Drive the stage at 40-60 km/h. As you see a corner, hold **Talk** and call it. It is written at once, word for word, and repeated back to you. Nothing is written that you didn't say.
   - The coloured symbol at the top is only a suggestion, in the game's own pacenote symbols. Num pad 7 writes it if you agree.
   - Got one wrong? Say "correct it to right four", or delete it.
2. **Check.** Drive it again. This starts by itself once you have written the stage to the end. The notes are read to you; press Faster or Tighter to correct the call on the top line, or say it again.
3. **Flat out.** Press Num pad 9 and the co-driver reads your notes at full speed.

The page says EDIT in this pass, because you are changing notes you already have.

Num pad 9 always moves to the next pass.

A new recce drive over the same road replaces the calls you say again and keeps the rest.

## How to call a corner

In English: **corner**, details, distance. Up to three corners in one breath.

- "left four long", or "four left long": either order works, and it is written the way you said it
- "caution right three tightens don't cut"
- "right five one hundred left two"
- "left six into right four"
- On their own: "over crest", "jump", "don't cut", "one fifty"

To change the call you wrote last:

- "correct it to left three", "correct that to...", "change it to...", "change that to...", "it should be...", "I meant..."
- "make it four" changes only the number, "change it to right" only the side, "make it don't cut" adds a detail
- "make it faster", "make it tighter"

To delete and get back:

- "delete that" or "delete right four": the page shows numbered lines with that note struck through. Say "yes", "no", a line number, "up" or "down". Buttons work too: Num pad . is yes, 4 is no, 8 / 2 move. Without an answer nothing is deleted. Calling the next corner also cancels it.
- "remove last three" or "delete the last 4 notes": strikes through that many, up to seven, and asks once. "bring it back" brings all of them back together.
- "undo" or "bring it back" (or Num pad 4) returns the last one to its place.
- In the app, **More** > "Get back deleted notes" lists every deleted note of the stage. "Get back deleted" on the start screen lists deleted stages.

Other words it knows: watch out / careful (caution), tightening, opening, no cut, stay left / right, bumpy, rocks, tree, logs, ditch, ice, snow, mud, wet, handbrake and so on. **Pacenote guide.pdf** shows every sign and every word, and marks the few you can only type in the app.

Corners: left / right with one to six, hairpin, square, flat, kink or chicane. 1 is the tightest, 6 the fastest.

## The notebook

It is written like a real co-driver's: "2R" for two right, "R2" for right two, ">" tightens, "<" opens, an arrow for into, a hump for a crest, a red "!" for caution, a red DC for don't cut, distances underlined. **More** > "See it as a paper notebook" shows all pages, and "What the signs mean" explains every sign. Prefer whole words? Turn the shorthand off in **Settings**.

To choose the button you hold to speak, click **Talk button** on the start screen, then press any key or wheel button.

## Buttons (change them in Settings; wheel buttons work)

| Num pad | Does |
|---|---|
| 0 (hold) | Talk |
| 7 | Write the suggested corner |
| 8 / 2 | Corner is faster / tighter |
| 1 / 3 | Caution / don't cut, on and off |
| 5 | Crest here |
| . | Delete a note (asks first) |
| 4 | Bring back the last deleted note |
| 6 | Trip meter to zero |
| + | Write the trip meter's distance |
| 9 | Next pass |
| * | Start a new set of notes (at the start of a stage, press twice) |

Num Lock must be on. Only the first 32 buttons of a wheel can be used.

## Suggestions

In the Recce mode they come before each corner. A corner you have just written isn't suggested again.

## Backing up

Missed something? Just reverse. Say a corner again and it replaces the note you wrote there before, so nothing is written twice. When you go on, notes stay in the order you say them: "brake" and then "three right" is one line, even when you already stand in the corner.

## Moving the notebook

Move the mouse while you drive and a pointer shows. Drag the notebook where you want it; it stays there the next time too. The pointer goes away by itself. To put it back, switch "Notebook on the left of the screen" in Settings on and off.

## Trip meter

The box under the notebook counts metres, like the trip meter real crews use to measure the distance between corners. The big number starts again by itself at the end of each corner you wrote; the small one is the whole drive.

Going backwards counts down, and below zero when you back up past the place it was zeroed. So you can also zero it, back up to the corner before, and read the distance.

1. Write a corner and drive on.
2. At the start of the next corner press **Num pad +** (or say "write the distance"). The metres go behind the corner before it, rounded to a distance the co-driver knows.

**Num pad 6** (or "reset trip") sets it to zero by hand. Under 30 m it writes nothing: say "into" instead. To count only by hand, turn off "Trip meter starts again after each corner you wrote" in Settings.

## Traffic

A real recce is driven on open roads, so other cars use the stage in Recce: some come towards you, some go your way. They slow for bends, pull over when you meet and stop if you block the road. They are solid: hit one and you stop, and it is shoved along. On narrow stages move over too. In the flat out pass the road is closed. Choose none, a few cars, a busy road or a traffic jam in **Session Settings** on the game's Recce page before you start, or in the app under **Settings**. The other cars are in the replay too, when you open it while you are on the stage.

**Traffic jam** is 18 cars in groups of three to five, both ways, at 20 to 30 km/h, with open road between the groups. Oncoming ones move over. Stay behind a slow one for about five seconds and it pulls over and lets you by.

## The co-driver's voice

Your notes are read by the game's own recorded co-driver, a man, straight from your installed game. He repeats a corner in the order you said it: "two right" is a recording as it is, "right two" is joined from two of them. Only "acute hairpin" always comes in the recorded order. For the word "delete" he has no recording: a Windows voice says that. Change the voice in Settings; the second co-driver knows fewer words and leaves out the ones he doesn't have, such as "gravel" or "rocks".

## Your notes in ACR Launcher

A set you pick in the game is sent to ACR Launcher and switched on there by itself, and again after a drive that changed it. You only need the last step below if you want the game's co-driver to read it when the game runs without ACR Recce.

1. Pick the set in the game. Or in the app press **...** next to a set of notes, or **More** in an open stage, then **Use in ACR Launcher**.
2. In the launcher open **Pacenotes** and the stage. Your notes are there as **Recce Notes 1** (or the name you gave them), switched on already.
3. Close the game and press **Put in game**.

This works for every stage with pacenotes that you have loaded once in the game, and you don't need to open it in the launcher first. Each set gets its own name there, so you can send several. The last one sent is switched on and the others for that stage are switched off, not deleted. If you changed the notes in the launcher, the app asks before it replaces them; in the game it keeps yours and sends the new ones under another name.

The finish and "stop at the marshals" calls are added for you. The game's voice knows distances from 40 m up; shorter ones are left out. 

## If something is off

- **No Recce tile or Pacenotes button:** the game was started without the mod. See "If the mod doesn't start with the game" above.
- **The game doesn't start from Steam:** you put our line in its launch options and moved or deleted ACR Recce. Clear the launch options in Steam, or paste the new line.
- **The page says "Open ACR Recce.exe":** the game couldn't open the app, or you quit it. Open it and carry on.
- **Without the Recce mode:** open a stage in the app while the game runs. Buttons for writing, hearing and co-driver appear above the map, and an overlay shows over the game (borderless or windowed).
- **Suggestions have left and right swapped:** press **More** > "Left and right are the wrong way round" once.
- **Try it without the game:** press **Settings** > **Practise**, then **Write notes**.

- **The notebook covers something:** it can go on the left instead, in Settings.

Notes are in `notebooks`, one file per stage. Each time a notebook is opened for a drive, a copy goes to `notebooks/backup` (the last 20 are kept). `build.bat` rebuilds the app from `src`; `test.bat` runs the checks, and `package.bat public` makes the zip for others.

## License

The code is under the MIT License, see `LICENSE`. UE4SS, in `game\loader`, is by its own authors and also under the MIT License; its text is installed with it. Assetto Corsa Rally, its stages and its artwork belong to their owners and are not covered by this license. This is an unofficial fan project, not connected to the makers of the game.
