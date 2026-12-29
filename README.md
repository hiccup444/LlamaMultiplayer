# Llama Multiplayer

Play **Wish Upon A Llama** with up to eight players on Steam, including the host. You can start a new farm or make a co-op copy of one you already play.

![Eight farmers and their animals outside the barn](media/farm.png)

## Getting started

Everyone needs BepInEx 5, the same game build and the same version of Llama Multiplayer. Put `LlamaMultiplayer.dll` in `BepInEx\plugins` and launch the game through Steam.

### Hosting

Open **Multiplayer > Host** on the main menu.

| Option | What it opens |
| --- | --- |
| Create new world | A new farm. |
| Copy singleplayer world | A separate co-op copy. Your original save stays where it is. |
| Load world | A farm you've hosted before, including one you've played offline. |

Once you're on the farm, press **F7** and choose **Invite friends**. The lobby is visible to Steam friends.

### Joining

Accept the Steam invite or open **Multiplayer > Join** and select your friend's farm. If the host is invisible on Steam, ask for an invite.

Already playing when the invite arrives? Leave your farm and open **Multiplayer > Join > Accept invite** within five minutes.

Make your character the first time you join. Use the same Steam account to pick up where you left off.

## Playing together

You share the farm, animals, money and story. Everyone has their own inventory, clothes, mail, reputation and relationships. Open **Multiplayer > Money history** to see who earned or spent what.

- Select an item in your inventory, choose **Drop** and pick a quantity. Anyone with room in their bag can pick it up by walking over it.
- One person can use a chest at a time. If it's open, you'll see who's using it.
- Feeding and petting count toward the same daily limits for everyone. If you leave while leading or riding an animal, it goes home.
- When you're online, the clock runs while your menus are open. The host can press **F7** or **Select** and choose **Pause for everyone**. To keep playing, open the same menu and choose **Resume**.
- Use your bed to end the day. Everyone gets their own summary. Choose **Next Day** when you're done. The host can move on after 30 seconds if someone's still on that screen.

![Clover drops a carrot for Maple](media/sharing.gif)

## Finding each other

Open **Multiplayer > Players** to see where everyone is. Select a farmer's portrait on the map to track them. An arrow points their way when they're off screen. Select the portrait again to stop tracking. Right-click the map to mark a spot for everyone for 20 seconds.

| Default control | Action |
| --- | --- |
| **F7** (keyboard) or **Select** (controller) | Open Multiplayer. You can also get there from the pause menu. |
| **T** | Open chat, including while you're in bed. |
| **F8** | Drop one of the items you're holding. |
| **Backspace** | Ask the group to wait at the maze statue. |

## Maze Forest

At the entrance, go alone, start a group or join the group already inside. If you join late, you'll start on the deepest floor the group has reached.

You collect stars together. When the statue is ready, one player can take the group down a floor. You've got six seconds to ask them to wait. The farm keeps the deepest floor anyone has reached, including solo runs.

![Four friends near two stars with eight players on the floor](media/maze.png)

## The Green

Follow the signs from the farm or the waterfront. Guests can live in the farmhouse or pick one of seven free cottages. Walk up to an empty cottage and choose **Make this my home**. The carpenter upgrades the house you live in using your wood and the farm's money.

You can decorate the lawns and lay paths. Open **The Green** on the map to see who lives where. Check your home mailbox for letters. If you leave items behind in a maze, check the farm mailbox a minute after the last player leaves that floor.

![All seven cottages and their owners on The Green](media/cottages.png)

## Dating and marriage

Several players can date the same townie. Once they accept a proposal, anyone already dating them can keep dating them. Nobody else can start a romance or propose.

To date another player, stand next to them and open **Multiplayer > Players**. Select their name and choose **Ask out**. You can **Propose** from the same menu. Once you're engaged, either of you can choose **Start wedding**. Other players can watch from the benches.

![Two players getting married](media/wedding.png)

Choose **Invite to move in** to share your home with your spouse. Your letters stay separate even when you use the same mailbox. After the second house upgrade, stand together at home and choose **Have a child together**. If you both agree, the baby is due in ten days.

## Saves and offline play

The host's computer saves everyone's progress, including characters who are offline. Choose **Save farm** to save during the day or **Save and close farm** to end the session.

If you copied a singleplayer farm, opening its original slot gives you two choices. Both show the day you'll load.

- **Original Save** continues your singleplayer game.
- **Co-op Save** continues the multiplayer farm offline. Friends can't join. To invite friends again, open **Multiplayer > Host > Load world** and select the same farm. You'll keep everything you did offline.

The host can restore a backup through **Host > Load world > Backups**. Restoring creates a separate farm. Each farm keeps up to five recent saves and the last three mornings.

The host's co-op saves are in this folder on Windows.

`%USERPROFILE%\AppData\LocalLow\Millionhare Studios\Wish Upon A Llama\LlamaMultiplayer`

Removing the DLL leaves the co-op saves in place. You'll need the mod to open them.

## Wardrobe API

If the host uses [Wardrobe API](https://github.com/hiccup444/Wish-Upon-A-Llama-Wardrobe-API), everyone needs the same version and packs. The join screen lists any differences. If the host plays without it, turn it off before joining. Restart the game after changing packs.

Each player keeps their own outfits and dyes. The host's settings determine how often animal traits appear and how often townies request them.

## Building from source

Install the .NET SDK. The build reads the game and BepInEx 5 assemblies from your Steam installation. From the repo root, run the build script in PowerShell.

```powershell
.\Build.ps1
```

If Steam is installed elsewhere, pass the game folder to `-Game`.

```powershell
.\Build.ps1 -Game 'D:\SteamLibrary\steamapps\common\Wish Upon A Llama'
```

The script writes `LlamaMultiplayer.dll` to the repo root.

## License

Llama Multiplayer is available under the [MIT License](LICENSE). The game artwork shown in the screenshots and GIFs belongs to its respective owners.
