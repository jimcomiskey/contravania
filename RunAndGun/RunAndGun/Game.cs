using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Audio;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Media;
using RunAndGun.Actors;
using RunAndGun.GameObjects;
//using SharpDX.DirectInput;

namespace RunAndGun
{
    // Command Line Arguments:
    //
    // [/StartupGame:TitleScreen||Contra||ContraVania]
    // [/PlayerStartingPosition:[X] - pixels added to the default start (the left edge, or one column in for Contra)
    // PlayerCount - number of players (1-4), instead of the number picked on the title screen
    // LifeCount - starting lives per player, default 3
    // PlayerStartingLevel - ROM stage number for Contra, default 0 (Jungle); 4 = Snow Field

    // WindowedMode
    // StartupStage
    // DoNotSpawnEnemies - when setting is present, do not spawn enemies
    // DoNotSpawnRandomEnemies
    //

    public class Game : Microsoft.Xna.Framework.Game
    {
        public const float iScreenModelWidth = 256f;
        public const float iScreenModelHeight = 240f;
        public const bool bDrawBoundingBox = false;
        public enum GameType { ContraVania = 1, Contra = 2 }

        public enum GameState { TitleScreen, Initializing, Playing };
        public GameState CurrentGameState;

        public GameType CurrentGame;

        private int _startingLifeCount = 3;

        private GraphicsDeviceManager _graphics;
        private ContentManager _worldContent;

        private SpriteBatch _spriteBatch;
        private RenderTarget2D _renderTarget;

        //Player player1;
        private List<Player> _players;
        private Stage _currentStage;
        // The font used to display UI elements
        private BitmapFont _font;
        //private Texture2D titleScreen;
        private TitleScreen _titleScreen;

        private bool gamePaused;
        public bool GamePaused { get { return gamePaused; } }
        //TextWriterTraceListener tr1 = new TextWriterTraceListener(System.IO.File.CreateText("Trace.txt"));

        public Game()
        {
            CurrentGameState = GameState.TitleScreen;

            IsFixedTimeStep = true;
            TargetElapsedTime = TimeSpan.FromSeconds(1.0 / 60.0);

            _graphics = new GraphicsDeviceManager(this);
            _graphics.GraphicsProfile = GraphicsProfile.HiDef;
            _graphics.PreferredBackBufferWidth = 1024;
            _graphics.PreferredBackBufferHeight = 768;
            _graphics.IsFullScreen = true;
            _graphics.ApplyChanges();

            // Non-World-Specific Game Content: Player sprite, Generic sound effects, etc.
            Content.RootDirectory = "Content";
        }

        protected override void Initialize()
        {
            gamePaused = false;

            InitializeGameLaunchParameters();

            base.Initialize();
        }

        private void InitializeGameLaunchParameters()
        {
            if (this.LaunchParameters.ContainsKey("StartupGame") && this.LaunchParameters["StartupGame"] != "TitleScreen")
            {
                string startupGame = this.LaunchParameters["StartupGame"];
                if (startupGame == "Contra")
                {
                    CurrentGame = GameType.Contra;
                }
                else if (startupGame == "ContraVania")
                {
                    CurrentGame = GameType.ContraVania;
                }
                else
                {
                    throw new System.Exception(string.Format("Unexpected StartupGame Launch Parameter: {0}", startupGame));
                }
                CurrentGameState = GameState.Initializing;
            }

            if (!LaunchParameters.ContainsKey("WindowedMode") || LaunchParameters["WindowedMode"] == "false")
            {
                _graphics.IsFullScreen = true;
                _graphics.ApplyChanges();
            }
            else
            {
                _graphics.PreferredBackBufferWidth = 768;
                _graphics.PreferredBackBufferHeight = 720;
                _graphics.IsFullScreen = false;
                Window.AllowUserResizing = true;
                _graphics.ApplyChanges();
            }

            if (LaunchParameters.ContainsKey("LifeCount"))
            {
                _startingLifeCount = int.Parse(LaunchParameters["LifeCount"]);
            }
        }

        protected override void LoadContent()
        {

            _players = new List<Player>();

            _spriteBatch = new SpriteBatch(GraphicsDevice);
            _renderTarget = new RenderTarget2D(
                GraphicsDevice,
                (int)iScreenModelWidth,
                (int)iScreenModelHeight,
                false,
                SurfaceFormat.Color,
                DepthFormat.None,
                0,
                RenderTargetUsage.DiscardContents);

            _font = BitmapFont.Load(Content);

            if (!LaunchParameters.ContainsKey("DoNotUseRomAudio"))
                RomAudio.Initialize();

            _titleScreen = new TitleScreen();
            _titleScreen.Initialize(Content, _font);


        }
        protected override void UnloadContent()
        {
            MediaPlayer.Stop();
            RomAudio.Shutdown();
        }

        protected override void Update(GameTime gameTime)
        {
            RomAudio.Update();

            if (GamePad.GetState(PlayerIndex.One).Buttons.Back == ButtonState.Pressed || Microsoft.Xna.Framework.Input.Keyboard.GetState().IsKeyDown(Keys.Escape))
                this.Exit();

            var cvGameTime = new CVGameTime(gameTime);

            switch (CurrentGameState)
            {
                case GameState.TitleScreen:
                    {
                        if (_titleScreen.Update(gameTime, this) == GameState.Playing)
                        {
                            CurrentGameState = GameState.Initializing;
                        }

                        break;
                    }

                case GameState.Initializing:
                    {
                        // if playing ContraVania, load world content from ContraVania folder.
                        // otherwise, assume we are playing Contra, which loads from Content folder, same as Core Game Content.
                        //if (CurrentGame == GameType.ContraVania)
                        //{
                        //    _worldContent = new ContentManager(this.Services);
                        //    _worldContent.RootDirectory = "ContraVania";
                        //}
                        //else
                        //{
                        _worldContent = Content;
                        //}

                        //var directInput = new DirectInput();

                        //IList<DeviceInstance> devices = null;

                        //if (App.Default.InputType == "USB Gamepad")
                        //{
                        //    // TODO: only acquire devices if setting is specified in the application.
                        //    devices = directInput.GetDevices(DeviceType.Joystick,
                        //        DeviceEnumerationFlags.AllDevices);
                        //}

                        _currentStage = new Stage(_worldContent);

                        int playerCount = _titleScreen.NumPlayers;
                        if (this.LaunchParameters.ContainsKey("PlayerCount"))
                        {
                            playerCount = int.Parse(this.LaunchParameters["PlayerCount"]);
                        }

                        for (int iPlayerID = 1; iPlayerID <= playerCount; iPlayerID++)
                        {
                            var newPlayer = new Player(iPlayerID, this);
                            _players.Add(newPlayer);

                            //if (devices.Count >= iPlayerID)
                            //{
                            //    newPlayer.InitializeJoystick(devices[iPlayerID-1].InstanceGuid, directInput);
                            //}

                        }
                        //players.Add(new Player(2, this));

                        // Contra starts one column in so that the first jungle platform is under the player instead of the water.
                        int playerStartingPosition = CurrentGame == GameType.Contra ? _currentStage.TileWidth : 0;
                        if (this.LaunchParameters.ContainsKey("PlayerStartingPosition"))
                        {
                            playerStartingPosition += int.Parse(this.LaunchParameters["PlayerStartingPosition"]);
                        }

                        string initialStage;
                        if (this.LaunchParameters.ContainsKey("StartupStage"))
                        {
                            initialStage = this.LaunchParameters["StartupStage"];
                        }
                        else
                        {
                            if (CurrentGame == GameType.Contra)
                            {
                                int playerStartingLevel = 0;
                                if (this.LaunchParameters.ContainsKey("PlayerStartingLevel"))
                                {
                                    playerStartingLevel = int.Parse(this.LaunchParameters["PlayerStartingLevel"]);
                                }
                                if (!RomData.TryGetStageIdForLevel(playerStartingLevel, out initialStage))
                                {
                                    throw new System.ArgumentException("PlayerStartingLevel " + playerStartingLevel + " is not supported yet (0 = Jungle, 4 = Snow Field).");
                                }
                            }
                            else
                            {
                                initialStage = "Castlevania1-1-1";
                            }
                        }

                        foreach (Player player in _players)
                            player.Initialize(Content,
                                            new Vector2(
                                            GraphicsDevice.Viewport.TitleSafeArea.X + ((player.ID - 1) * _currentStage.TileWidth) + playerStartingPosition,
                                            GraphicsDevice.Viewport.TitleSafeArea.Y),
                                            _currentStage, _startingLifeCount);


                        if (CurrentGame == GameType.Contra)
                        {

                            _currentStage.Initialize(this, _worldContent, initialStage, 32, 32);
                        }
                        else
                        {
                            _currentStage.Initialize(this, _worldContent, initialStage, 16, 16);
                        }
                        _currentStage.Players = _players;

                        this.ResetElapsedTime();
                        CurrentGameState = GameState.Playing;
                        break;
                    }


                case GameState.Playing:
                    {

                        if (_currentStage.StageIsComplete)
                            this.Exit();

                        // as part of Player update, get total life count between the two players.
                        int iLifeCount = 0;
                        foreach (Player player in _players)
                        {
                            player.Update(cvGameTime);
                            iLifeCount += player.LifeCount;
                        }

                        // if all players are out of lives, Game Over.
                        if (iLifeCount <= 0)
                            this.Exit();

                        if (!gamePaused)
                        {
                            UpdateProjectiles(cvGameTime, _currentStage.Projectiles);
                            UpdateProjectiles(cvGameTime, _currentStage.EnemyProjectiles);

                            _currentStage.Update(cvGameTime, _players);

                        }

                        // TODO: update code so that currentStage doesn't advance until all players advance.
                        // (already-advanced players will be inactive until game stage advances. //
                        if (_players[0].CurrentStage.StageID != _currentStage.StageID)
                        {
                            _currentStage = _players[0].CurrentStage;
                            // Sections created by a portal are never handed the players during startup.
                            _currentStage.Players = _players;
                        }

                        break;
                    }
            }

            base.Update(gameTime);
        }

        public void TogglePause()
        {
            gamePaused = !gamePaused;
            if (gamePaused)
            {
                _currentStage.PauseMusic();
            }
            else
            {
                _currentStage.PlayMusic();
            }
        }


        private void UpdateProjectiles(CVGameTime gameTime, List<Projectile> lstProjectiles)
        {
            // Update the Projectiles
            for (int i = lstProjectiles.Count - 1; i >= 0; i--)
            {

                lstProjectiles[i].Update(gameTime, _currentStage.CameraPosition);

                if (lstProjectiles[i].Active == false)
                {
                    lstProjectiles.RemoveAt(i);
                }
            }
        }


        /// <summary>
        /// This is called when the game should draw itself.
        /// </summary>
        /// <param name="gameTime">Provides a snapshot of timing values.</param>
        protected override void Draw(GameTime gameTime)
        {
            GraphicsDevice.SetRenderTarget(_renderTarget);
            GraphicsDevice.Clear(Color.Black);
            _spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, null, null, null);

            switch (CurrentGameState)
            {
                case GameState.TitleScreen:
                    {
                        _titleScreen.Draw(_spriteBatch);
                        break;
                    }

                case GameState.Playing:
                    {
                        _currentStage.Draw(_spriteBatch, _currentStage.CameraPosition);

                        foreach (Player player in _players)
                        {
                            if (player.Visible)
                            {
                                if (LaunchParameters.ContainsKey("DebugBounds") && LaunchParameters["DebugBounds"] == "true")
                                {
                                    player.DrawDebug(_spriteBatch);
                                }
                                player.Draw(_spriteBatch);
                            }
                        }

                        _currentStage.DrawForegroundObjects(_spriteBatch);

                        for (int i = 0; i < _currentStage.Projectiles.Count; i++)
                        {
                            _currentStage.Projectiles[i].Draw(_spriteBatch, _currentStage.CameraPosition);
                        }

                        for (int i = 0; i < _currentStage.EnemyProjectiles.Count; i++)
                        {
                            _currentStage.EnemyProjectiles[i].Draw(_spriteBatch, _currentStage.CameraPosition);
                        }

                        if (this.LaunchParameters.ContainsKey("DisplayDebugInfo"))
                        {
                            _font.DrawString(_spriteBatch, _players[0].WorldPosition.X.ToString(), new Vector2(GraphicsDevice.Viewport.TitleSafeArea.X, GraphicsDevice.Viewport.TitleSafeArea.Y), Color.Red);
                            _font.DrawString(_spriteBatch, (_players[0].BoundingBox().Bottom / _currentStage.TileHeight).ToString(), new Vector2(GraphicsDevice.Viewport.TitleSafeArea.X, GraphicsDevice.Viewport.TitleSafeArea.Y + 20), Color.Red);

                            _font.DrawString(_spriteBatch, string.Format("ON GROUND {0}", _players[0].IsOnGround), new Vector2(GraphicsDevice.Viewport.TitleSafeArea.X, GraphicsDevice.Viewport.TitleSafeArea.Y + 40), Color.Blue);

                            // Tile under the player's feet, in map coordinates (a ROM screen is 8 tiles wide).
                            Rectangle debugBounds = _players[0].BoundingBox();
                            int debugCol = ((debugBounds.Left + debugBounds.Right) / 2) / _currentStage.TileWidth;
                            int debugRow = (debugBounds.Bottom - 1) / _currentStage.TileHeight;
                            StageTile debugTile = _currentStage.getStageTileByGridPosition(debugCol, debugRow);
                            _font.DrawString(_spriteBatch, string.Format("TILE X{0} Y{1} S{2}.{3}", debugCol, debugRow, debugCol / 8, debugCol % 8), new Vector2(GraphicsDevice.Viewport.TitleSafeArea.X, GraphicsDevice.Viewport.TitleSafeArea.Y + 60), Color.Yellow);
                            _font.DrawString(_spriteBatch, debugTile?.CollisionType.ToString() ?? "off map", new Vector2(GraphicsDevice.Viewport.TitleSafeArea.X, GraphicsDevice.Viewport.TitleSafeArea.Y + 80), Color.Yellow);
                        }

                        break;
                    }
            }

            _spriteBatch.End();

            GraphicsDevice.SetRenderTarget(null);
            GraphicsDevice.Clear(Color.Black);

            int backBufferWidth = GraphicsDevice.PresentationParameters.BackBufferWidth;
            int backBufferHeight = GraphicsDevice.PresentationParameters.BackBufferHeight;
            int targetWidth = (int)iScreenModelWidth;
            int targetHeight = (int)iScreenModelHeight;
            float scaleX = backBufferWidth / (float)targetWidth;
            float scaleY = backBufferHeight / (float)targetHeight;
            float scale = Math.Min(scaleX, scaleY);

            int renderWidth = (int)(targetWidth * scale);
            int renderHeight = (int)(targetHeight * scale);
            Rectangle destinationRect = new Rectangle(
                (backBufferWidth - renderWidth) / 2,
                (backBufferHeight - renderHeight) / 2,
                renderWidth,
                renderHeight);

            _spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, null, null, null);
            _spriteBatch.Draw(_renderTarget, destinationRect, Color.White);
            _spriteBatch.End();

            base.Draw(gameTime);
        }


    }
}
