# Getting Started

The game targets .NET 9 and uses MonoGame (DesktopGL) from NuGet, so no MonoGame
installer or Visual Studio extension is needed. Install the .NET 9 SDK, then:

```
dotnet tool restore
dotnet build RunAndGun/RunAndGun/Contravania.csproj
```

All Contra game data is read at runtime from your own Contra (USA) ROM, which the
game prompts for on first launch. No ROM data is stored in this repository.

# Playing the Game

Game defaults are in `RunAndGun/RunAndGun/appsettings.json`. For local changes,
create `RunAndGun/RunAndGun/appsettings.local.json` with only the settings to
override, for example:

```json
{
	"Game": {
		"WindowedMode": true,
		"PlayerStartingPosition": 3240
	}
}
```

The local file is ignored by Git and copied to the build output; rebuild after
editing it. The game reads the copy beside the executable. If you delete the
local source file, also delete its copy from the build output to stop applying
those overrides. Local settings are not included when publishing.

Game can be played 1 player with a keyboard. Buttons:

Direction pad - move character, point gun, and hit the deck
'A' - fire weapon
Space bar - jump
Enter - start
Escape - quit

# Gamepads

Up to 4 players can play with gamepads. The layout follows the Nintendo convention,
so the left face button fires and the right one jumps:

| Action | Gamepad button | NES controller |
|---|---|---|
| Move, aim, duck | D-pad | D-pad |
| Fire | A (or X) | B |
| Jump | B | A |
| Start | Start | Start |

Select/Back does nothing; use Escape on the keyboard to quit.

Tested with an "NES PC Game Pad" USB adapter (USB ID 1D57:0021) and an NES controller.

Xbox controllers are supported too, and Windows allows up to 4 at once, for example
wired controllers or several controllers paired with a wireless adapter. Players are
assigned in the order Windows numbers the controllers. With an Xbox controller, jump is
the B button and fire is A or X. Other controllers that Windows exposes as a standard
gamepad should work the same way.

Multi-port NES adapters (two or four NES controllers on one USB adapter) have not been tested.

To see how an unfamiliar controller's buttons are being read, turn on `DisplayDebugInfo`
in your `appsettings.local.json`. While playing, the top-left of the screen then lists the
buttons the game sees and the controller's raw buttons, axes and hat.

