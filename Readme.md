# Getting Started

Opening this solution requires MonoGame 3.6 for Visual Studio, which can be downloaded here:

http://www.monogame.net/2017/03/01/monogame-3-6/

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

Game can be played with 1-4 players using XBox 360 Controllers. 

Coming soon: ability to play using USB Gamepad. Using a USB adapter, you could play this game with an old school NES controller!

