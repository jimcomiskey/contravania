using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using RomExtractor.Core;
using RunAndGun.Actors;
using RunAndGun.GameObjects;

namespace RunAndGun
{
    /// <summary>
    /// The ROM's random running men (exe_soldier_generation). Apart from the soldiers placed in the level, the ROM keeps making them
    /// at the edges of the screen:
    ///
    ///  1. A timer (the stage's initial value, lowered by the strength of the players' weapon) counts down two per frame, but only one
    ///     on every other frame while the screen scrolls. When it runs out it is armed again, and a position is searched.
    ///  2. The search picks the left or right edge of the screen (the right edge only, until 30 men were made on a screen of the
    ///     jungle), and then looks for a floor in that column, in steps of 16 pixels: from the top of the screen, from the bottom, or
    ///     from the height of one of the players, going up. The first floor found is where the man stands.
    ///  3. On the next frame the man is only made when that spot is clear, the stage allows men on this screen, an enemy slot (of 7) is
    ///     free, no player is close to that edge of the screen, and the screen's odds allow it (some screens skip half or three
    ///     quarters of the chances). While the screen scrolls, a quarter of the men come as a group of three that runs in together.
    /// </summary>
    class RomSoldierGenerator
    {
        public const string ObjectGroupName = "SoldierGenerator";

        private enum Routine { Arm, Countdown, Place }

        private const int ScreenWidth = 256, RightHalfX = 0x80, FloorStep = 0x10, FirstRow = 0x40, LastRow = 0xE0, BottomStart = 0xF0;
        private const int ForcedRightEdgeX = 0xFC, ForcedRightEdgeLimit = 0x1E;
        private const int EnemySlots = 7;
        // A player closer than this to the edge a man would come from stops him: the left quarter of the screen, or the right quarter.
        private const int LeftPlayerLimit = 0x40, RightPlayerLimit = 0xC0;
        // The test point for the man's own space, in screen pixels from his edge of the screen.
        private const int RightTestOffset = -0x10, TestOffset = 8;
        private const int WeaponTimerStep = 5;
        private const int JungleLevel = 0, SnowFieldLevel = 4, WaterfallLevel = 2, LastSnowFieldScreenWithBothSides = 0x10;
        private const int SkipScreen = 0xFF, HalfSkipBit = 0x80, QuarterBit = 0x40, KindMask = 0x3F;
        private const int AttributeRunsRight = 1, AttributeTurnsAtLedges = 2, GroupStartDelayShift = 4, GroupSize = 3;
        private const int SoldierHeightAboveFloor = 0x10, VerticalScrollShift = 0x10;
        private const string FootSoldierName = "FootSoldier";

        // The generator's data, as the ROM has it.
        private readonly int _level;
        private readonly int _initialTimer;
        private readonly byte[] _screenAttributes;
        private readonly byte[] _initialAttributes;
        private readonly byte[] _initialX;
        private readonly byte[] _weaponStrengths;
        private readonly IDictionary<string, string> _soldierProperties;
        private readonly ContentManager _content;
        private readonly Random _random = new Random();

        private Routine _routine = Routine.Arm;
        private int _timer;
        private byte _frame;
        private int _screen;
        private int _generatedOnScreen;
        private float _previousCameraX;
        private bool _scrolling;
        private int _spawnX, _spawnY;
        private byte _groupCounter;

        private RomSoldierGenerator(ContentManager content, IDictionary<string, string> properties)
        {
            _content = content;
            _soldierProperties = properties;
            _level = int.Parse(properties["Level"]);
            _initialTimer = int.Parse(properties["Timer"]);
            _screenAttributes = Bytes(properties, "ScreenAttributes");
            _initialAttributes = Bytes(properties, "InitialAttributes");
            _initialX = Bytes(properties, "InitialX");
            _weaponStrengths = Bytes(properties, "WeaponStrengths");
        }

        private static byte[] Bytes(IDictionary<string, string> properties, string name)
        {
            return properties[name].Split(',').Select(byte.Parse).ToArray();
        }

        /// <summary>Reads the generator from the stage's map. A stage whose map has none (the ROM's timer is 0) has no random men.</summary>
        public static RomSoldierGenerator Load(ContentManager content, TiledSharp.TmxMap tmx, float cameraX)
        {
            if (!tmx.ObjectGroups.Contains(ObjectGroupName))
                return null;

            var generator = new RomSoldierGenerator(content, tmx.ObjectGroups[ObjectGroupName].Objects.Single().Properties);
            generator._previousCameraX = cameraX;
            return generator;
        }

        /// <summary>Runs one 60Hz frame of the generator, after the stage has scrolled.</summary>
        public void Update(Stage stage)
        {
            unchecked { _frame++; }
            _scrolling = stage.CameraPosition.X != _previousCameraX;
            _previousCameraX = stage.CameraPosition.X;

            int screen = (int)stage.CameraPosition.X / ScreenWidth;
            if (screen != _screen)
            {
                _screen = screen;
                _generatedOnScreen = 0;
            }

            switch (_routine)
            {
                case Routine.Arm:
                    ArmTimer(stage);
                    _routine = Routine.Countdown;
                    break;
                case Routine.Countdown:
                    Countdown(stage);
                    break;
                case Routine.Place:
                    Place(stage);
                    _routine = Routine.Arm;
                    break;
            }
        }

        // The ROM keeps no completion count here: the timer only gets shorter the stronger the players' weapons are.
        private void ArmTimer(Stage stage)
        {
            _timer = _initialTimer;
            for (int i = 0; i < WeaponStrength(stage); i++)
            {
                if (_timer < WeaponTimerStep)
                    break;
                _timer -= WeaponTimerStep;
            }
        }

        // The strongest weapon of the players that are still playing (PLAYER_WEAPON_STRENGTH).
        private int WeaponStrength(Stage stage)
        {
            int strength = 0;
            foreach (Player player in stage.Players.Where(p => p.IsInPlay))
                strength = Math.Max(strength, _weaponStrengths[RomWeapon(player.Gun.GunType)]);
            return strength;
        }

        // The index of the ROM's weapon_strength table; the rapid gun is only a faster regular one.
        private static int RomWeapon(GunType gun)
        {
            switch (gun)
            {
                case GunType.MachineGun: return 1;
                case GunType.Spread: return 3;
                case GunType.Flame: return 2;
                case GunType.Laser: return 4;
                default: return 0;
            }
        }

        private void Countdown(Stage stage)
        {
            if ((_frame & 1) != 0 && _scrolling)
            {
                if (--_timer == 0)
                    FindPosition(stage);
            }
            else if ((_timer -= 2) < 0)
            {
                FindPosition(stage);
            }
        }

        private void FindPosition(Stage stage)
        {
            ArmTimer(stage);

            // A random player's height, where player 2 being absent reads as 0 (the ROM's own slip).
            int playerIndex = (_frame + _random.Next(256)) & 1;
            int playerY = playerIndex < stage.Players.Count && stage.Players[playerIndex].IsInPlay ? stage.Players[playerIndex].RomScreenY : 0;

            int y, step;
            switch (_frame & 3)
            {
                case 0: y = 0; step = FloorStep; break;
                case 1: y = BottomStart; step = -FloorStep; break;
                default: y = playerY; step = -FloorStep; break;
            }

            int stop = y;
            int x = ChooseX();

            // The first test is at the start of the search, but its result is not used to stop.
            FloorAt(stage, x, y);
            while (true)
            {
                y = (y + step) & 0xFF;
                if (y == stop || FloorAt(stage, x, y))
                    return;
            }
        }

        private int ChooseX()
        {
            int x = _initialX[(_frame + _random.Next(256)) & (_initialX.Length - 1)];
            if (_level == JungleLevel && _generatedOnScreen < ForcedRightEdgeLimit)
                x = ForcedRightEdgeX;
            return x;
        }

        // A floor at the screen position, which is where a man can stand (his origin is a floor cell higher).
        private bool FloorAt(Stage stage, int x, int y)
        {
            if (CollisionCode(stage, x, y) != Stage.RomFloor)
                return false;

            _spawnX = x;
            _spawnY = (y - SoldierHeightAboveFloor) & 0xFF;
            _routine = Routine.Place;
            return true;
        }

        // The ROM looks up collision through the level's vertical scroll of 0xE0, which puts a screen position 16 pixels below the same row of the map
        // (and the first 16 pixels off the map). That is why a man found at a floor stands on it with his origin 16 above the tested point.
        private static int CollisionCode(Stage stage, int screenX, int screenY)
        {
            // The ROM has no collision data past the last row of the screen.
            if (screenY >= LastRow || screenY < VerticalScrollShift)
                return Stage.RomEmpty;
            return stage.GetRomCollisionCode((int)stage.CameraPosition.X + screenX, screenY - VerticalScrollShift);
        }

        private bool FromRight { get { return _spawnX >= RightHalfX; } }

        private void Place(Stage stage)
        {
            if (_level != WaterfallLevel && _spawnY < FirstRow)
                return;
            if (_spawnY >= LastRow || !stage.Players.Any(p => p.EnemiesMayAttack))
                return;
            if (_level == SnowFieldLevel && _screen > LastSnowFieldScreenWithBothSides && !FromRight)
                return;

            if (CollisionCode(stage, _spawnX, _spawnY) == Stage.RomSolid)
                return;
            int testX = (FromRight ? _spawnX + RightTestOffset : _spawnX) + TestOffset;
            if (CollisionCode(stage, testX, _spawnY) == Stage.RomSolid)
                return;

            if (FreeSlots(stage) == 0 || _screen == 0)
                return;

            int index = _screen - 1;
            if (index >= _screenAttributes.Length)
                throw new InvalidDataException("The ROM has no soldier generation data for screen " + _screen + ".");
            int attributes = _screenAttributes[index];
            if (attributes == SkipScreen)
                return;
            if ((attributes & HalfSkipBit) != 0 && (_frame & 1) != 0)
                return;
            if ((attributes & QuarterBit) != 0 && (_frame & 3) != 0)
                return;

            if (_generatedOnScreen < ForcedRightEdgeLimit && PlayerNearEdge(stage))
                return;

            if (_level != WaterfallLevel && _scrolling && (_random.Next(256) & 3) == 0)
                CreateGroup(stage);
            else
                CreateSoldier(stage, attributes);
        }

        // A player who is in the left or right quarter of the screen keeps men from coming out of that edge.
        private bool PlayerNearEdge(Stage stage)
        {
            foreach (Player player in stage.Players.Where(p => p.IsInPlay))
            {
                if (FromRight ? player.RomScreenX >= RightPlayerLimit : player.RomScreenX < LeftPlayerLimit)
                    return true;
            }
            return false;
        }

        // The ROM has 7 slots for what is in the level; a man can only be made while there is one free.
        private int FreeSlots(Stage stage)
        {
            return Math.Max(0, EnemySlots - stage.ActiveEnemies.Count);
        }

        private void CreateSoldier(Stage stage, int screenAttributes)
        {
            int kind = (screenAttributes & KindMask) * 4 + (_frame & 3);
            if (kind >= _initialAttributes.Length)
                throw new InvalidDataException("The ROM has no soldier attributes for screen kind " + (screenAttributes & KindMask) + ".");

            int attributes = _initialAttributes[kind];
            if (((_random.Next(256) + _frame) & AttributeTurnsAtLedges) != 0)
                attributes |= AttributeTurnsAtLedges;
            if (!FromRight)
                attributes += AttributeRunsRight;

            Add(stage, attributes);
            _generatedOnScreen++;
        }

        // The group comes in with the men one behind the other: the delay before each starts to run is in the attributes' upper bits.
        private void CreateGroup(Stage stage)
        {
            int direction = FromRight ? 0 : AttributeRunsRight;
            for (int i = GroupSize - 1; i >= 0; i--)
            {
                _groupCounter++;
                if (FreeSlots(stage) == 0)
                    return;
                Add(stage, (_groupCounter & AttributeTurnsAtLedges) + (i << GroupStartDelayShift) + direction);
            }
        }

        // The ROM's soldier position is its origin, on the screen; the engine's is the top left of its sprite, in the stage.
        private void Add(Stage stage, int attributes)
        {
            var position = new Vector2(stage.CameraPosition.X + _spawnX - SpriteSheets.OriginX, _spawnY - SpriteSheets.OriginY);
            stage.ActiveEnemies.Add(new FootSoldier(_content, position, stage, FootSoldierName, attributes, _soldierProperties));
        }
    }
}
