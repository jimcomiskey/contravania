using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Audio;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Media;
using RunAndGun.Actors;
using RunAndGun.Animations;
using RunAndGun.GameObjects;
using RunAndGun.Helpers;

namespace RunAndGun
{
    public class Stage
    {
        public Game Game;
        public string StageID;
        private ContentManager _worldContent;
        //private TiledSharp.TmxMap tmx;
        public int MapHeight;
        public int MapWidth;
        private int _screenTileWidth;
        //public TiledSharp.TmxMap Map
        //{
        //    get { return tmx; }
        //}
        public List<StageTile> StageTiles = new List<StageTile>();
        private List<Texture2D> _backgroundTileSource = new List<Texture2D>();

        private int _tileSourceCurrentFrame = 0;
        private int _tileSourceFrameUpdates;
        private int _tileSourceFrameTicks = 1;

        //private Dictionary<string, Stage> portals;
        
        private System.Collections.Specialized.OrderedDictionary _portals = new System.Collections.Specialized.OrderedDictionary();

        private Texture2D[] _playerLifeIcons;
        
        //public enum TileLayers { Display = 0, Collisions = 1 };

        //private const int iTilePlatformDropOffset = 4;
        // The player is slightly inset into the platform tile.
        private const int iTilePlatformDropOffset = 4;
        public int TileWidth = 32;
        public int TileHeight = 32;
        public Vector2 CameraPosition;

        public List<Player> Players;
        public List<Projectile> Projectiles;
        public List<Actors.Enemy> ActiveEnemies;
        public List<Projectile> EnemyProjectiles;

        // enemies who are on the map, waiting for the player to arrive.
        // enemy is removed from this list and added to the activeEnemies collection when the enemy becomes visible on-screen.
        private const string WaitingEnemiesObjectGroupName = "WaitingEnemies";
        public List<Actors.Enemy> waitingEnemies = new List<Actors.Enemy>();

        private const string SpecialStageBackgroundObjectsGroupName = "BackgroundObjects";        
        public List<StageObject> uniqueBackgroundObjects = new List<StageObject>();
        private const string SpecialStageForegroundObjectsGroupName = "ForegroundObjects";
        public List<StageObject> uniqueForegroundObjects = new List<StageObject>();

        private const string GameObjectsGroupName = "GameObjects";
        public List<StageObject> gameObjects = new List<StageObject>();

        private List<Animation> _explosions;

        public bool ProgresstoNextLevel;
        /// <summary>World X that players cannot walk past, while a boss wall is standing. Null when there is none.
        /// It stays up after the boss dies, until the players' automatic exit through the tunnel begins.</summary>
        public float? BossBarrierX;
        public bool StageIsComplete;
        private float momentOfSilence = 0.5f; // amount of time to wait before playing stage complete tune, for dramatic effect
        private bool fanfarePlaying;
        
        // The stage's music comes from the player's ROM, played by the sound driver.
        private bool _useRomMusic;
        private int _romMusicId;
        private Enemy _completionBoss;

        // The rate at which the enemies appear
        private TimeSpan _enemySpawnTime;
        private TimeSpan _previousSpawnTime;

        private bool _autoScroll;
        public bool AutoScroll 
        { 
            get 
            { 
                return _autoScroll; 
            } 
            set 
            { 
                _autoScroll = value;
                RomAudio.PlayEffect(GameSounds.RedAlert);
            } 
        }


        // The ROM scrolls one screen at 1 pixel per frame to reveal the boss, starting 0x60 pixels before the last screen.
        private const int AutoScrollDistance = 0x60;

        private float LastCameraX { get { return TileWidth * (MapWidth - 1) - Game.iScreenModelWidth; } }

        public void BeginAutoScrollIfAtStageEnd()
        {
            if (!AutoScroll && CameraPosition.X >= LastCameraX - AutoScrollDistance)
                AutoScroll = true;
        }

        public Stage(ContentManager content)
        {
            CameraPosition = new Vector2(0, 0);
            _worldContent = content;
            Projectiles = new List<Projectile>();
            ActiveEnemies = new List<Enemy>();
            EnemyProjectiles = new List<Projectile>();
            _explosions = new List<Animation>();

            fanfarePlaying = false;
            StageIsComplete = false;
            ProgresstoNextLevel = false;
        }

        public void Initialize(Game game, ContentManager worldcontent, string stageid, int tilewidth, int tileheight)
        {
            StageID = stageid;
            this.Game = game;
            TileHeight = tileheight;
            TileWidth = tilewidth;
            
            _worldContent = worldcontent;

            TiledSharp.TmxMap tmx;

            if (!RomData.TryLoadSprite(game.Content, RomExtractor.Core.SpriteSheets.MedalsFileName, out Texture2D medals))
                throw new InvalidOperationException("The lives display needs the medal generated from your Contra (USA) ROM (" + RomExtractor.Core.SpriteSheets.MedalsFileName + "). Restart the game and select the ROM when asked.");
            // The ROM has medals for two players (the second frame is player 2's); the other players' medals are the first one recolored.
            _playerLifeIcons = new Texture2D[4];
            _playerLifeIcons[0] = medals;
            _playerLifeIcons[1] = medals;
            for (int player = 3; player <= _playerLifeIcons.Length; player++)
                _playerLifeIcons[player - 1] = TextureHelper.SwapPlayerColor(medals, player);

            // Contra stages are generated from the player's own ROM.
            if (!RomData.TryGetStageTmxPath(stageid, out string tmxFile))
                throw new InvalidOperationException("Contra stage '" + stageid + "' needs data generated from your Contra (USA) ROM. Restart the game and select the ROM when asked.");

            _useRomMusic = RomAudio.Available && RomData.TryGetStageMusicId(stageid, out _romMusicId);

            PlayMusic();

            if (!File.Exists(tmxFile))
                throw new FileNotFoundException(string.Format("Cannot load file: {0}", tmxFile));

            Trace.TraceInformation("Tmx file located: {0}", tmxFile);
            tmx = new TiledSharp.TmxMap(tmxFile);
            string tilesetPath = tmx.Tilesets[0].Image.Source;
            if (tmx.Properties.TryGetValue("TilesetFrames", out string tilesetFrames))
            {
                // The ROM cycles the background palettes; the export has one tileset image per cycle state.
                var loaded = new Dictionary<string, Texture2D>();
                foreach (string frame in tilesetFrames.Split(','))
                {
                    if (!loaded.TryGetValue(frame, out Texture2D frameTexture))
                    {
                        using (FileStream frameStream = File.OpenRead(Path.Combine(Path.GetDirectoryName(tilesetPath), frame)))
                            frameTexture = Texture2D.FromStream(game.GraphicsDevice, frameStream);
                        loaded[frame] = frameTexture;
                    }
                    _backgroundTileSource.Add(frameTexture);
                }
                _tileSourceFrameTicks = int.Parse(tmx.Properties["TilesetFrameTicks"]);
            }
            else
            {
                using (FileStream tilesetStream = File.OpenRead(tilesetPath))
                {
                    _backgroundTileSource.Add(Texture2D.FromStream(game.GraphicsDevice, tilesetStream));
                }
            }
            Trace.TraceInformation("Tmx file loaded.");
            _screenTileWidth = 8;

            // Initialize StageTiles
            InitializeStageTiles(tmx);

            InitializeWaitingEnemies(worldcontent, tmx);
            InitializeSpecialStageObjects(worldcontent, uniqueBackgroundObjects, tmx, tmx.ObjectGroups[SpecialStageBackgroundObjectsGroupName].Objects);
            InitializeSpecialStageObjects(worldcontent, uniqueForegroundObjects, tmx, tmx.ObjectGroups[SpecialStageForegroundObjectsGroupName].Objects);

            // Set the time keepers to zero
            _previousSpawnTime = TimeSpan.Zero;

            Random r = new Random();
            _enemySpawnTime = TimeSpan.FromMilliseconds(r.Next(500, 3000));
            
            // Used to determine how fast enemy respawns
            //enemySpawnTime = TimeSpan.FromSeconds(3.0f); 
        }

        private void InitializeStageTiles(TiledSharp.TmxMap tmx)
        {
            MapHeight = tmx.Height;
            MapWidth = tmx.Width;

            

            for (int i = 0; i < tmx.Layers[0].Tiles.Count; i++)            
            {
                StageTile st = new StageTile();
                st.X = tmx.Layers[0].Tiles[i].X;
                st.Y = tmx.Layers[0].Tiles[i].Y;
                st.BackgroundGID = tmx.Layers["Background"].Tiles[i].Gid;
                st.MetaGID = tmx.Layers["Meta"].Tiles[i].Gid;
                st.Status = StageTile.TileStatus.Active;
                
                TiledSharp.TmxTilesetTile t = tmx.GetTmxTilesetTileByGID(tmx.Layers["Meta"].Tiles[i].Gid);

                if (t != null)
                {
                    if (t != null & t.Properties != null & t.Properties.ContainsKey("Collision"))
                    {
                        if (t.Properties["Collision"] == "PlatformHalfdrop")
                            st.CollisionType = StageTile.TileCollisionType.PlatformHalfDrop;

                        if (t.Properties["Collision"] == "Impassable")
                            st.CollisionType = StageTile.TileCollisionType.Impassable;

                        if (t.Properties["Collision"] == "Platform")
                            st.CollisionType = StageTile.TileCollisionType.Platform;

                        if (t.Properties["Collision"] == "StairsLeft")
                            st.CollisionType = StageTile.TileCollisionType.StairsLeft;
                        if (t.Properties["Collision"] == "StairsRight")
                            st.CollisionType = StageTile.TileCollisionType.StairsRight;

                        if (t.Properties["Collision"] == "StairsBottomLeft")
                            st.CollisionType = StageTile.TileCollisionType.StairsBottomLeft;
                        if (t.Properties["Collision"] == "StairsBottomRight")
                            st.CollisionType = StageTile.TileCollisionType.StairsBottomRight;

                        if ((st.CollisionType == StageTile.TileCollisionType.Impassable || st.CollisionType == StageTile.TileCollisionType.Platform) && 
                            st.X > 0 && st.Y > 0 && st.X + 1 < this.MapWidth)
                        {
                            if (this.getStageTileByGridPosition(st.X-1, st.Y-1).CollisionType == StageTile.TileCollisionType.StairsLeft)
                            {
                                st.CollisionType = StageTile.TileCollisionType.StairsBottomLeft;
                            }
                            if (this.getStageTileByGridPosition(st.X+1, st.Y-1).CollisionType == StageTile.TileCollisionType.StairsRight)
                            {
                                st.CollisionType = StageTile.TileCollisionType.StairsBottomRight;
                            }
                        }

                    }
                    if (t.Properties.ContainsKey("Collision") && t.Properties.ContainsKey("WaterTile"))
                    {
                        if (t.Properties["WaterTile"] == "Yes")
                            st.CollisionType = StageTile.TileCollisionType.PlatformWater;
                    }
                    
                }

                t = tmx.GetTmxTilesetTileByGID(tmx.Layers["Background"].Tiles[i].Gid);
                if (t != null)
                {
                    if (t.Properties.ContainsKey("Portal"))
                    {
                        t.Properties.TryGetValue("Portal", out st.PortalID);
                    }
                }

                StageTiles.Add(st);
            }
        }
        private void InitializeWaitingEnemies(ContentManager content, TiledSharp.TmxMap tmx)
        {
            foreach (TiledSharp.TmxObjectGroup.TmxObject tmxObject in tmx.ObjectGroups[WaitingEnemiesObjectGroupName].Objects)
            {
                // object's Y-coordinate is oriented to the bottom of the placement of the object, and we need top.
                // so, we get the tile and look at its height and subtract that from the object's Y-coordinate to detemrine placement of object.
                float fObjectHeight = 0;

                int gid = tmxObject.Tile.Gid;
                for (int i = 0; i < tmx.Tilesets.Count; i++)
                {
                    fObjectHeight = (float)tmx.Tilesets[i].TileHeight;
                    if (gid > tmx.Tilesets[i].FirstGid)
                        continue;
                    if (gid <= tmx.Tilesets[i].FirstGid)
                        break;
                }

                Enemy e = null;
                var enemyLocation = new Vector2((float)tmxObject.X, (float)tmxObject.Y - fObjectHeight);
                switch (tmxObject.Type)
                {
                    case "FootSoldier":
                        int.TryParse(tmxObject.Properties.GetValueOrDefault("RomAttribute"), out int soldierAttribute);
                        e = new Actors.FootSoldier(content, enemyLocation, this, tmxObject.Type, soldierAttribute, tmxObject.Properties);
                        break;
                    case "Panel":
                        e = new Actors.Panel(content, enemyLocation, this, tmxObject.Properties);
                        break;
                    case "Sniper":
                        int.TryParse(tmxObject.Properties.GetValueOrDefault("RomAttribute"), out int sniperAttribute);
                        e = new Actors.Sniper(content, enemyLocation, this, tmxObject.Type, sniperAttribute, tmxObject.Properties);
                        break;
                    case "Turret":
                        int.TryParse(tmxObject.Properties.GetValueOrDefault("RomAttribute"), out int turretAttribute);
                        e = new Actors.Turret(content, enemyLocation, this, tmxObject.Type, turretAttribute, tmxObject.Properties);
                        break;
                    case "BossBombTurret":
                        e = new Actors.BossBombTurret(content, enemyLocation, this, tmxObject.Type, tmxObject.Properties);
                        break;
                    case "BossDoor":
                        e = new Actors.BossDoor(content, enemyLocation, this, tmxObject.Type, tmxObject.Properties);
                        break;
                    case "Capsule":
                        e = new Actors.Capsule(content, enemyLocation, this, tmxObject.Properties);
                        break;
                    case "Cannon":
                        e = new Actors.Cannon(content, enemyLocation, this, tmxObject.Type, tmxObject.Properties);
                        break;
                    default:
                        throw new Exception("Unexpected enemy type encountered: " + tmxObject.Type);
                }

                waitingEnemies.Add(e);
            }
        }

        private void InitializeSpecialStageObjects(ContentManager content, List<StageObject> stageObjects, TiledSharp.TmxMap tmx, TiledSharp.TmxList<TiledSharp.TmxObjectGroup.TmxObject> objectgroup)
        {
            // Initialize Special Background Objects
            foreach (TiledSharp.TmxObjectGroup.TmxObject tmxObject in objectgroup)
            {
                // object's Y-coordinate is oriented to the bottom of the placement of the object, and we need top.
                // so, we get the tile and look at its height and subtract that from the object's Y-coordinate to detemrine placement of object.
                float fObjectHeight = 0;

                StageObject s = null;
                switch(tmxObject.Type)
                {
                    case "Bridge":
                        s = new StageBridge();
                        s.Initialize(null, this, new Vector2((float)tmxObject.X, (float)tmxObject.Y - fObjectHeight));
                        {
                            int sections = tmxObject.Properties.ContainsKey("BridgeSections") ? int.Parse(tmxObject.Properties["BridgeSections"]) : 4;
                            int blankGid = tmxObject.Properties.ContainsKey("BlankGid") ? int.Parse(tmxObject.Properties["BlankGid"]) : 0;
                            ((StageBridge)s).InitializeBridge(content, new Point(tmxObject.X, tmxObject.Y), sections, blankGid, tmxObject.Properties);
                        }
                        s.Height = tmxObject.Height;
                        s.Width = tmxObject.Width;
                        break;

                    default:
                        int gid = tmxObject.Tile.Gid;
                        for (int i = 0; i < StageTiles.Count; i++)
                        {
                            if (gid < tmx.Tilesets[i].FirstGid)
                                break;

                            fObjectHeight = (float)tmx.Tilesets[i].TileHeight;
                            
                        }

                        s = new StageObject();
                        s.Initialize(content.Load<Texture2D>(tmxObject.Type), this, new Vector2((float)tmxObject.X, (float)tmxObject.Y - fObjectHeight));
                        break;
                }

                //e.Initialize(content, new Vector2((float)tmxObject.X, (float)tmxObject.Y), this, "Sniper");
                stageObjects.Add(s);
            }
        }

        public void PlayMusic()
        {
            if (_useRomMusic && !Game.LaunchParameters.ContainsKey("DoNotPlayMusic"))
            {
                if (RomAudio.IsPaused)
                    RomAudio.Resume();
                else
                    RomAudio.PlayMusic(_romMusicId);
            }
        }
        public void PauseMusic()
        {
            if (_useRomMusic)
            {
                RomAudio.Pause(GameSounds.Pause);
            }
            else
            {
                RomAudio.PlayEffect(GameSounds.Pause);
            }
        }

        public StageTile getStageTileByWorldPosition(int x, int y)
        {
            int xTile = x / TileWidth;
            int yTile = y / TileHeight;

            for (int i = 0; i < StageTiles.Count; i++)
            {
                if (StageTiles[i].X == xTile && StageTiles[i].Y == yTile)
                    return StageTiles[i];
            }

            return null;
        }
        public const int RomEmpty = 0, RomFloor = 1, RomWater = 2, RomSolid = 3;

        // The ROM's collision code for the 16x16 cell at a world position. A tile is two cells high and the map only keeps what its top cell is,
        // except for the half drop platform, which is empty above its floor; the cell under a floor or water surface is taken to be empty.
        public int GetRomCollisionCode(float worldX, float worldY)
        {
            if (worldX < 0 || worldY < 0)
                return RomEmpty;

            StageTile tile = getStageTileByGridPosition((int)worldX / TileWidth, (int)worldY / TileHeight);
            if (tile == null)
                return RomEmpty;

            bool topHalf = (int)worldY % TileHeight < TileHeight / 2;
            if (tile.IsImpassable())
                return RomSolid;

            switch (tile.CollisionType)
            {
                case StageTile.TileCollisionType.Platform: return topHalf ? RomFloor : RomEmpty;
                case StageTile.TileCollisionType.PlatformHalfDrop: return topHalf ? RomEmpty : RomFloor;
                case StageTile.TileCollisionType.PlatformWater: return topHalf ? RomWater : RomEmpty;
                default: return RomEmpty;
            }
        }

        // True when there's something to land on below a player standing on cells at the given position, as the ROM requires to drop through a floor.
        public bool HasRomCollisionBelow(float worldX, float feetY)
        {
            if (GetRomCollisionCode(worldX, feetY) == RomSolid)
                return false;

            for (int y = ((int)feetY / 16 + 1) * 16; y < MapHeight * TileHeight; y += 16)
            {
                if (GetRomCollisionCode(worldX, y) != RomEmpty)
                    return true;
            }
            return false;
        }

        public StageTile getStageTileByGridPosition(int x, int y)
        {
            for (int i = 0; i < StageTiles.Count; i++)
            {
                if (StageTiles[i].X == x && StageTiles[i].Y == y)
                    return StageTiles[i];
            }

            return null;
        }
        // Redraws a background tile at runtime (such as the boss wall's turrets and tunnel); the collision is only changed when one is given.
        public void ReplaceTile(int column, int row, int backgroundGid, StageTile.TileCollisionType? collision = null)
        {
            StageTile tile = getStageTileByGridPosition(column, row);
            if (tile == null)
                return;

            tile.BackgroundGID = backgroundGid;
            if (collision.HasValue)
            {
                tile.MetaGID = 0;
                tile.CollisionType = collision.Value;
            }
        }
        public int getTileIDByPosition(int x, int y, string layer)
        {
            int xTile = x / TileWidth;
            int yTile = y / TileHeight;

            return getTileIDByGridPosition(xTile, yTile, layer);
            
        }
        public int getTileIDByGridPosition(int xTile, int yTile, string layer)
        {

            for (int i = 0; i < StageTiles.Count; i++)
            {
                if ((StageTiles[i].X == xTile) && (StageTiles[i].Y == yTile))
                {
                    if (layer == "Background")
                        return StageTiles[i].BackgroundGID;
                    else if (layer == "Meta")
                        return StageTiles[i].MetaGID;
                }
            }
            return -1;
        }

        public Rectangle getTileBoundsByGridPosition(int x, int y)
        {
            return new Rectangle(x * TileWidth, (y * TileHeight) + iTilePlatformDropOffset, TileWidth, TileHeight);
        }
        public Rectangle getTileBoundsByWorldPosition(int x, int y)
        {
            return new Rectangle((x / TileWidth) * TileWidth, (y / TileHeight) * TileHeight, TileWidth, TileHeight);
        }
        public List<Platform> getTilePlatformBoundsByGridPosition(int x, int y)
        {

            ///int iTileID = this.getTileIDByGridPosition(x, y, "Meta");
            //bool bHalfDrop = false;
            StageTile stageTile = null;

            stageTile = getStageTileByGridPosition(x, y);
            //for (int i = 0; i < StageTiles.Count; i++)
            //{
            //    if ((StageTiles[i].X == x) && (StageTiles[i].Y == y))
            //    {
            //        stageTile = StageTiles[i];
            //        break;
            //        //if (StageTiles[i].CollisionType == StageTile.TileCollisionType.PlatformHalfDrop)
            //        //    bHalfDrop = true;                    
            //    }
            //}

            List<Platform> returnValue = new List<Platform>();

            if (stageTile != null)
            {

                if (stageTile.CollisionType == StageTile.TileCollisionType.PlatformHalfDrop)
                {
                    returnValue.Add(
                        new Platform(
                            new Rectangle(x * TileWidth, 
                            (y * TileHeight) + (TileHeight / 2) + iTilePlatformDropOffset, 
                            TileWidth, 
                            1), 
                            Platform.PlatformTypes.Normal));
                }
                else if (stageTile.CollisionType == StageTile.TileCollisionType.StairsBottomLeft)
                {
                    returnValue.Add(
                        new Platform(
                            new Rectangle(
                                x * TileWidth,
                                (y * TileHeight) + iTilePlatformDropOffset,
                                TileWidth / 2,
                                4), 
                            Platform.PlatformTypes.StairsBottom)
                            );

                    returnValue.Add(new Platform(new Rectangle(
                        x * TileWidth,
                        (y * TileHeight) + iTilePlatformDropOffset,
                        TileWidth, 1), Platform.PlatformTypes.Normal));
                }
                else if (stageTile.CollisionType == StageTile.TileCollisionType.StairsBottomRight)
                {
                    returnValue.Add(
                        new Platform(
                        new Rectangle(
                        (x * TileWidth) + (TileWidth / 2),
                        (y * TileHeight) + iTilePlatformDropOffset,
                        TileWidth / 2,
                        4), Platform.PlatformTypes.StairsBottom));

                    returnValue.Add(new Platform(new Rectangle(
                        x * TileWidth,
                        (y * TileHeight) + iTilePlatformDropOffset,
                        TileWidth, 1), Platform.PlatformTypes.Normal));

                }
                else if (stageTile.CollisionType == StageTile.TileCollisionType.StairsLeft)
                {
                    // stairs going up to the left
                    // upper left
                    returnValue.Add(new Platform(new Rectangle(
                        x * TileWidth, 
                        (y * TileHeight) + iTilePlatformDropOffset, 
                        TileWidth / 2, 
                        4), Platform.PlatformTypes.Stairs));
                    // bottom right
                    returnValue.Add(new Platform(new Rectangle(
                        (x * TileWidth) + (TileWidth / 2), 
                        (y * TileHeight) + iTilePlatformDropOffset + (TileHeight / 2), 
                        TileWidth / 2, 
                        4), Platform.PlatformTypes.Stairs));
                }
                else if (stageTile.CollisionType == StageTile.TileCollisionType.StairsRight)
                {
                    // stairs going up to the right
                    // bottom left
                    returnValue.Add(new Platform(new Rectangle(
                        x * TileWidth, 
                        (y * TileHeight) + iTilePlatformDropOffset + (TileHeight / 2), 
                        TileWidth / 2, 
                        4), Platform.PlatformTypes.Stairs));
                    // upper right
                    returnValue.Add(new Platform(new Rectangle(
                        (x * TileWidth) + (TileWidth / 2), 
                        (y * TileHeight) + iTilePlatformDropOffset, 
                        TileWidth / 2, 
                        4), Platform.PlatformTypes.Stairs));
                }
                else
                {
                    returnValue.Add(new Platform(new Rectangle(
                        x * TileWidth, 
                        (y * TileHeight) + iTilePlatformDropOffset, 
                        TileWidth, 1), Platform.PlatformTypes.Normal));
                }
            }

            return returnValue;
        }

        public Rectangle? getStairTopBoundsByGridPosition(int x, int y)
        { 
            StageTile stageTile = null;

            stageTile = this.getStageTileByGridPosition(x, y);

            Rectangle? returnValue = null;

            if (stageTile != null)
            {
                if (stageTile.CollisionType == StageTile.TileCollisionType.StairsLeft)
                {
                    // stairs going up to the left
                    returnValue = new Rectangle(x * TileWidth, (y * TileHeight) + iTilePlatformDropOffset, TileWidth / 2, 4); 
                }
                else if (stageTile.CollisionType == StageTile.TileCollisionType.StairsRight)
                {
                    // stairs going up to the right                    
                    returnValue  = new Rectangle((x * TileWidth) + (TileWidth / 2), (y * TileHeight) + iTilePlatformDropOffset, TileWidth / 2, 4);
                }
            }

            return returnValue;
        }


        //public bool isTilePlatform(int x, int y)
        //{
        //    for (int i = 0; i < StageTiles.Count; i++)
        //    {
        //        if ((StageTiles[i].X == x) && (StageTiles[i].Y == y))
        //        {
        //            if (StageTiles[i].CollisionType == StageTile.TileCollisionType.Platform || StageTiles[i].CollisionType == StageTile.TileCollisionType.PlatformHalfDrop || StageTiles[i].CollisionType == StageTile.TileCollisionType.PlatformWater) 
        //                return true;
        //        }
        //    }            
        //    return false; 
        //}

        //public bool isTileStairs(int x, int y)
        //{
        //    for (int i = 0; i < StageTiles.Count; i++)
        //    {
        //        if ((StageTiles[i].X == x) && (StageTiles[i].Y == y))
        //        {
        //            if (StageTiles[i].CollisionType == StageTile.TileCollisionType.StairsLeft || StageTiles[i].CollisionType == StageTile.TileCollisionType.StairsRight)
        //                return true;
        //        }
        //    }
        //    return false;
        //}
        //public bool isTileImpassible(int x, int y)
        //{
        //    for (int i = 0; i < StageTiles.Count; i++)
        //    {
        //        if ((StageTiles[i].X == x) && (StageTiles[i].Y == y))
        //        {
        //            if (StageTiles[i].CollisionType == StageTile.TileCollisionType.Impassable)
        //                return true;
        //        }
        //    }
        //    return false;
        //}

        //public bool isTileWaterPlatform(int x, int y)
        //{
        //    for (int i = 0; i < StageTiles.Count; i++)
        //    {
        //        if ((StageTiles[i].X == x) && (StageTiles[i].Y == y))
        //        {
        //            if (StageTiles[i].CollisionType == StageTile.TileCollisionType.PlatformWater)
        //                return true;
        //        }
        //    }
        //    return false; 
        //}
        public Rectangle ScreenCoordinates()
        {            
            return new Rectangle((int)CameraPosition.X, (int)CameraPosition.Y, (int)Game.iScreenModelWidth, (int)Game.iScreenModelHeight);
        }

        

        public void Draw(SpriteBatch spriteBatch, Vector2 cameraPosition)
        {
            //Debug.WriteLine("Stage Draw");

            int cameraTileIndex = (int)Math.Floor(cameraPosition.X / TileWidth);

            for (int i = 0; i < StageTiles.Count; i++)
            {
                StageTile t = StageTiles[i];

                if (t.X >= cameraTileIndex && t.X <= cameraTileIndex + _screenTileWidth)
                {
                    int x, y;

                    if (t.BackgroundGID > 0)
                    {
                        x = (((int)(t.BackgroundGID) - 1) * TileWidth) % _backgroundTileSource[0].Width;
                        y = ((((int)(t.BackgroundGID) - 1) * TileWidth) / _backgroundTileSource[0].Width) * TileHeight;
                        float drawX = (t.X * TileWidth) - cameraPosition.X;
                        spriteBatch.Draw(_backgroundTileSource[_tileSourceCurrentFrame], new Vector2(drawX, t.Y * TileHeight), new Rectangle(x, y, TileWidth, TileHeight), Color.White);
                    }                    

                }

            }

            foreach (StageObject s in uniqueBackgroundObjects)
            {
                if (s.VisibleRectangle().Intersects(this.ScreenCoordinates()))
                    s.Draw(spriteBatch);
            }

            if (Game.LaunchParameters.ContainsKey("DebugCollision") && Game.LaunchParameters["DebugCollision"] == "true")
            {
                DrawCollisionOverlay(spriteBatch, cameraPosition, cameraTileIndex);
            }

            for (int i = 0; i < ActiveEnemies.Count; i++)
            {
                if (Game.LaunchParameters.ContainsKey("DebugBounds") && Game.LaunchParameters["DebugBounds"] == "true")
                {
                    ActiveEnemies[i].DrawDebug(spriteBatch);
                }
                ActiveEnemies[i].Draw(spriteBatch);
            }

            // Draw the explosions
            for (int i = 0; i < _explosions.Count; i++)
            {
                _explosions[i].Draw(spriteBatch, Player.PlayerDirection.Right, 1f);
            }

            const int leftOffset = 5;

            for (int i = 0; i < Players.Count; i++)
            {
                if (Players[i].LifeCount > 1)
                {
                    Texture2D lifeIcon = _playerLifeIcons[Math.Min(i, _playerLifeIcons.Length - 1)];
                    var medal = new Rectangle(i == 1 ? RomExtractor.Core.SpriteSheets.MedalWidth : 0, 0, RomExtractor.Core.SpriteSheets.MedalWidth, RomExtractor.Core.SpriteSheets.MedalHeight);
                    for (int j = 1; j <= Math.Min(Players[i].LifeCount, 5) - 1; j++)
                    {   
                        spriteBatch.Draw(lifeIcon, new Rectangle(leftOffset + (i * 65) + ((j-1) * 12), 10, medal.Width, medal.Height), medal, Color.White);
                    }
                }
            }

        }

        public void DrawForegroundObjects(SpriteBatch spriteBatch)
        {
            foreach (StageObject s in uniqueForegroundObjects)
            {
                if (s.VisibleRectangle().Intersects(this.ScreenCoordinates()))
                    s.Draw(spriteBatch);
            }
        }

        private Texture2D _debugPixel;

        private void FillDebug(SpriteBatch spriteBatch, Rectangle area, Color color)
        {
            if (_debugPixel == null)
            {
                _debugPixel = new Texture2D(spriteBatch.GraphicsDevice, 1, 1);
                _debugPixel.SetData(new[] { Color.White });
            }
            spriteBatch.Draw(_debugPixel, new Rectangle(area.X - (int)CameraPosition.X, area.Y - (int)CameraPosition.Y, area.Width, area.Height), color);
        }

        private void OutlineDebug(SpriteBatch spriteBatch, Rectangle area, Color color)
        {
            FillDebug(spriteBatch, new Rectangle(area.Left, area.Top, area.Width, 1), color);
            FillDebug(spriteBatch, new Rectangle(area.Left, area.Bottom - 1, area.Width, 1), color);
            FillDebug(spriteBatch, new Rectangle(area.Left, area.Top, 1, area.Height), color);
            FillDebug(spriteBatch, new Rectangle(area.Right - 1, area.Top, 1, area.Height), color);
        }

        // What the ROM tests: where each player's origin (yellow) has to be for an enemy, bullet or item to touch him (red, orange for items), and the
        // spot under his feet (cyan) where the ground is looked for. The green outline is the box that keeps him out of walls.
        public void DrawRomHitboxes(SpriteBatch spriteBatch)
        {
            foreach (Player player in Players)
            {
                if (!player.Visible)
                    continue;

                OutlineDebug(spriteBatch, player.BoundingBox(), Color.Lime * 0.6f);
                FillDebug(spriteBatch, new Rectangle(player.FeetPoint.X, player.FeetPoint.Y, 1, 1), Color.Cyan);

                foreach (Enemy enemy in ActiveEnemies)
                {
                    bool item = enemy is PlayerItem;
                    if (!item && !enemy.CollisionIsHazardous)
                        continue;
                    Rectangle region = player.HitRegion(enemy.RomOrigin, enemy.RomCollisionCode);
                    FillDebug(spriteBatch, region, (item ? Color.Orange : Color.Red) * 0.3f);
                    OutlineDebug(spriteBatch, region, item ? Color.Orange : Color.Red);
                    FillDebug(spriteBatch, new Rectangle((int)enemy.RomOrigin.X, (int)enemy.RomOrigin.Y, 1, 1), Color.White);
                }

                foreach (Projectile bullet in EnemyProjectiles)
                {
                    Rectangle region = player.HitRegion(bullet.WorldPosition, bullet.RomCollisionCode);
                    FillDebug(spriteBatch, region, Color.Red * 0.3f);
                    OutlineDebug(spriteBatch, region, Color.Red);
                }

                FillDebug(spriteBatch, new Rectangle(player.HitPoint.X - 1, player.HitPoint.Y - 1, 3, 3), Color.Yellow);
            }

            // Where the player's bullets count as hitting: the bullet is the white dot, and the box of each enemy that can be shot is green.
            foreach (Enemy enemy in ActiveEnemies)
            {
                if (!enemy.VulnerableToBullets)
                    continue;
                Rectangle box = enemy.BulletBox();
                OutlineDebug(spriteBatch, new Rectangle(box.X + 1, box.Y + 1, box.Width, box.Height), Color.LimeGreen);
            }
            foreach (Projectile bullet in Projectiles)
            {
                FillDebug(spriteBatch, new Rectangle((int)bullet.WorldPosition.X, (int)bullet.WorldPosition.Y, 1, 1), Color.White);
            }
        }

        // Impassable = red, Platform = green, HalfDrop = yellow, Water = blue, Stairs = magenta.
        private void DrawCollisionOverlay(SpriteBatch spriteBatch, Vector2 cameraPosition, int cameraTileIndex)
        {
            if (_debugPixel == null)
            {
                _debugPixel = new Texture2D(spriteBatch.GraphicsDevice, 1, 1);
                _debugPixel.SetData(new[] { Color.White });
            }

            foreach (StageTile tile in StageTiles)
            {
                if (tile.CollisionType == StageTile.TileCollisionType.None || tile.X < cameraTileIndex || tile.X > cameraTileIndex + _screenTileWidth)
                    continue;

                Color color = tile.CollisionType switch
                {
                    StageTile.TileCollisionType.Impassable => Color.Red,
                    StageTile.TileCollisionType.Platform => Color.LimeGreen,
                    StageTile.TileCollisionType.PlatformHalfDrop => Color.Yellow,
                    StageTile.TileCollisionType.PlatformWater => Color.DeepSkyBlue,
                    _ => Color.Magenta
                };

                Rectangle area = new Rectangle((int)(tile.X * TileWidth - cameraPosition.X), tile.Y * TileHeight, TileWidth, TileHeight);
                spriteBatch.Draw(_debugPixel, area, color * 0.45f);
                // Outline so adjacent tiles can be told apart.
                spriteBatch.Draw(_debugPixel, new Rectangle(area.X, area.Y, area.Width, 1), color);
                spriteBatch.Draw(_debugPixel, new Rectangle(area.X, area.Y, 1, area.Height), color);
            }
        }

        public void Update(CVGameTime gameTime, List<Player> players)
        {

            // The game's update rate is fixed, so count updates rather than milliseconds to keep the ROM's 8-frame step exact.
            if (++_tileSourceFrameUpdates >= _tileSourceFrameTicks)
            {
                _tileSourceFrameUpdates = 0;
                if (++_tileSourceCurrentFrame >= _backgroundTileSource.Count)
                    _tileSourceCurrentFrame = 0;
            }


            if (ProgresstoNextLevel)
            {

                UpdateExplosions(gameTime);
                
                UpdateEnemies(gameTime);

                if (_explosions.Count == 0 && ActiveEnemies.Where(e => !e.IsDead).Count() == 0)
                {
                    if (momentOfSilence > 0.0f)
                    {
                        // do nothing- wait for enemies to die (they should), explosions to finish.     
                        momentOfSilence = MathHelper.Clamp(momentOfSilence - (float)gameTime.ElapsedGameTime.TotalSeconds, 0.0f, 5.0f);
                    }
                    else if (!fanfarePlaying)
                    {
                        fanfarePlaying = true;
                        Vector2 bossExit = _completionBoss is Actors.BossDoor door ? door.TunnelEntrance : _completionBoss.WorldPosition;
                        foreach (Player player in Players)
                        {
                            player.BeginBossExit(bossExit, CameraPosition.X + Game.iScreenModelWidth);
                        }
                        if (_useRomMusic)
                            RomAudio.PlayMusic(GameSounds.Fanfare);
                    }
                    else if (_useRomMusic ? !RomAudio.IsPlaying : MediaPlayer.State == MediaState.Stopped)
                    {
                        StageIsComplete = true;
                    }

                        
                }
                
            }
            else
            {

                if (AutoScroll)
                {
                    if (CameraPosition.X < LastCameraX)
                        CameraPosition.X = Math.Min(CameraPosition.X + 1f, LastCameraX);
                }

                if (!Game.LaunchParameters.ContainsKey("DoNotSpawnEnemies"))
                {
                    SpawnEnemies(gameTime);
                }

                UpdateEnemies(gameTime);

                UpdateExplosions(gameTime);

                
            }

            UpdateStageObjects(gameTime, uniqueBackgroundObjects);
            UpdateStageObjects(gameTime, uniqueForegroundObjects);


            if (!ProgresstoNextLevel)
                HandleCollisions(gameTime, players);

        }

        private void HandleCollisions(CVGameTime gameTime, List<Player> players)
        {
            Rectangle rectangle1;
            Rectangle playerBoundingBox;

            // Player Projectile vs Enemy Collision
            for (int i = 0; i < Projectiles.Count; i++)
            {
                // The ROM tests the bullet's position, a single point, against the enemy's bullet box; a bullet that hit stops there.
                Point bulletPoint = new Point((int)Projectiles[i].WorldPosition.X, (int)Projectiles[i].WorldPosition.Y);
                for (int j = ActiveEnemies.Count - 1; j >= 0 && Projectiles[i].Active; j--)
                {
                    Enemy enemy = ActiveEnemies[j];
                    if (enemy.VulnerableToBullets)
                    {
                        if (RomPlayerBoxes.BulletInside(enemy.BulletBox(), bulletPoint))
                        {
                            if (!enemy.BulletProof)
                            {
                                enemy.SustainDamage(gameTime, Projectiles[i].Damage);
                                if (enemy.Health > 0)
                                    Projectiles[i].PlayHitSound();
                            }
                            if (Projectiles[i].Active)
                                AddExplosion(Projectiles[i].WorldPosition, RomPlayerBullets.HitRing(Projectiles[i].WorldPosition, this), GameSounds.None);
                            Projectiles[i].Active = false;
                        }
                    }
                }
            }

            // player Collision: enemies, portals
            foreach (Player player in players)
            {
                playerBoundingBox = player.HurtBox();
                //playerBoundingBox = player.BoundingBox();
                if (player.IsVulnerable())
                    {                    
                    for (int i = 0; i < EnemyProjectiles.Count; i++)
                    {
                        if (player.Hits(EnemyProjectiles[i].WorldPosition, EnemyProjectiles[i].RomCollisionCode))
                        {
                            player.Die(gameTime);
                            EnemyProjectiles[i].Active = false;
                        }
                    }
                }

                for (int i = 0; i < ActiveEnemies.Count; i++)
                {
                    if ((ActiveEnemies[i].CollisionIsHazardous && player.IsVulnerable()) || ActiveEnemies[i].GetType() == typeof(PlayerItem))
                    {
                        bool touching = player.Hits(ActiveEnemies[i].RomOrigin, ActiveEnemies[i].RomCollisionCode);

                        if (touching && ActiveEnemies[i].CollisionIsHazardous)
                        {
                            player.Die(gameTime);
                        }
                        if (touching && ActiveEnemies[i].GetType() == typeof(PlayerItem))
                        {
                            // if item acquired is a Gun, equip it to the player.
                            if (((PlayerItem)ActiveEnemies[i]).Gun != null)
                            {
                                var itemGun = ((PlayerItem)ActiveEnemies[i]).Gun;
                                if (itemGun.GunType == GunType.Rapid)
                                {
                                    player.Gun.Rapid = true;
                                }
                                else if (itemGun.GunType != player.Gun.GunType)
                                {
                                    // Picking up the weapon the player already has changes nothing; a different one drops rapid fire.
                                    itemGun.TakeOver(player.Gun);
                                    player.Gun = itemGun;
                                }
                            }
                            ActiveEnemies[i].Die(gameTime);
                        }
                    }
                }

                for (int i = 0; i < StageTiles.Count; i++)
                {
                    if (StageTiles[i].PortalID != null)
                    {
                        rectangle1 = getTileBoundsByGridPosition(StageTiles[i].X, StageTiles[i].Y);
                        if (playerBoundingBox.Intersects(rectangle1))
                        {
                            player.CurrentStage = (Stage)this._portals[StageTiles[i].PortalID];
                            player.WorldPosition.X = 0;
                            player.Update(gameTime);
                        }
                    }
                }
            }
        }

        public void AddExplosion(Vector2 position, Animation explosion, int explosionSound, int delayStart)
        {
            explosion.DelayStart = delayStart;
            AddExplosion(position, explosion, explosionSound);
        }
        public void AddExplosion(Vector2 position, Animation explosion, int explosionSound)
        {
            //explosion.Initialize(explosionTexture, position, 36, 36, 3, 150, Color.White, 1f, false, false, this);
            if (explosion != null)
            {
                explosion.WorldPosition = position;
                _explosions.Add(explosion);
            }

            RomAudio.PlayEffect(explosionSound);
        }
        public void SpawnEnemies(CVGameTime gameTime)
        {
            //if (!Game.LaunchParameters.ContainsKey("DoNotSpawnRandomEnemies"))
            //{
            //    // randomly spawwn foot soldiers

            //    if (gameTime.TotalGameTime - _previousSpawnTime > _enemySpawnTime && ActiveEnemies.Count <= 3)
            //    {
            //        _previousSpawnTime = gameTime.TotalGameTime;

            //        float fVerticalSpawnLocation = 0;
            //        float fHorizontalSpawnLocation = CameraPosition.X + Game.iScreenModelWidth;
            //        if (CameraPosition.X + Game.iScreenModelWidth < this.MapWidth * this.TileWidth)
            //        {
            //            int iYTile = 0;
            //            for (iYTile = 0; iYTile < MapHeight; iYTile++)
            //            {

            //                if (this.getStageTileByGridPosition((int)fHorizontalSpawnLocation / TileWidth, iYTile).IsPlatform())
            //                {
            //                    fVerticalSpawnLocation = iYTile * TileHeight;
            //                    break;
            //                }
            //            }
            //        }

            //        Vector2 enemySpawnPosition = new Vector2(CameraPosition.X + Game.iScreenModelWidth, fVerticalSpawnLocation);

            //        if (this.Game.CurrentGame == Game.GameType.Contra)
            //        {
            //            AddEnemy("EnemyFootSoldier", enemySpawnPosition);
            //        }
            //        else
            //        {
            //            AddEnemy("Zombie", enemySpawnPosition);
            //        }
                    

            //        Random r = new Random();
            //        _enemySpawnTime = TimeSpan.FromMilliseconds(r.Next(200, 1500));
            //    }
            //}

            bool onlyCapsules = Game.LaunchParameters.ContainsKey("OnlySpawnCapsules");

            for (int i = waitingEnemies.Count-1; i >= 0; i--)
            {
                Enemy e = waitingEnemies[i];
                if (e.SpawnConditionsMet() && (!onlyCapsules || e is Capsule))
                {
                    ActiveEnemies.Add(e);
                    waitingEnemies.Remove(e);
                }
            }

        }        
        public void UpdateEnemies(CVGameTime gameTime)
        {
            // Update the Enemies
            for (int i = ActiveEnemies.Count - 1; i >= 0; i--)
            {
                ActiveEnemies[i].Update(gameTime);

                if (ActiveEnemies[i].Active == false)
                {
                    // If not active and health <= 0
                    //if (ActiveEnemies[i].Health <= 0 && !ActiveEnemies[i].IsDead)
                    //{
                    //    // Add an explosion
                    //    AddExplosion(ActiveEnemies[i].WorldPosition, ActiveEnemies[i].ExplosionAnimation, ActiveEnemies[i].ExplosionSound);
                    //    ActiveEnemies[i].Die(gameTime);

                    //    // Play the explosion sound
                        

                    //    //Add to the player's score
                    //    //score += enemies[i].Value;
                    //}
                    ActiveEnemies.RemoveAt(i);                    
                }
            }
        }

        private void UpdateExplosions(CVGameTime gameTime)
        {
            for (int i = _explosions.Count - 1; i >= 0; i--)
            {   
                _explosions[i].Update(gameTime);
                if (_explosions[i].Active == false)
                {
                    _explosions.RemoveAt(i);
                }
            }
        }
        private void UpdateStageObjects(CVGameTime gameTime, List<StageObject> lStageObjects)
        {
            for (int i = lStageObjects.Count - 1; i >= 0; i--)
            {
                if (lStageObjects[i].Active)
                    lStageObjects[i].Update(gameTime);
                else
                    lStageObjects.RemoveAt(i);
            }
        }

        
        public void StartComplete(CVGameTime gameTime, Enemy boss)
        {
            _completionBoss = boss;

            // destroy all enemies on screen
            for (int i = 0; i < this.ActiveEnemies.Count; i++)
            {
                if (boss != this.ActiveEnemies[i])
                {
                    this.ActiveEnemies[i].Die(gameTime);
                }
            }

            MediaPlayer.Stop();
            if (_useRomMusic)
                RomAudio.Stop();

            ProgresstoNextLevel = true;

            // from here, the Update method will wait until explosions are done, pause for a moment of silence of the awesomeness that just occurred, and then play the fanfare song.
            // then, the update method will wait for that song to be finished, and game will end.

        }

    }
}
