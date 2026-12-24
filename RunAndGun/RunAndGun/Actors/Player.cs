using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Audio;
using RunAndGun.GameObjects;
using RunAndGun.Animations;
//using SharpDX.DirectInput;

namespace RunAndGun.Actors
{
    public class Player : Actors.Actor
    {

        public int ID;
        private Game _game;
#region "Declarations"

        public enum PlayerDirection { Left = -1, Right = 1};
        public PlayerDirection playerDirection;
        public PlayerGun Gun;
        public enum GunDirection { StraightUp, High, Low, Neutral, StraightDown };
        public GunDirection gunDirection;

        private enum BossExitPhase { None, Drop, Approach, Jump, Run, Complete }
        private BossExitPhase _bossExitPhase;
        private float _bossExitTakeoffX;
        private float _bossExitInteriorX;
        private float _bossExitEndX;
        private float _bossExitInteriorY;
        private bool _bossExitJumpStarted;

#endregion

        // The size of the sprites the collision boxes were made for. The ROM's player sprite origin is 16 pixels above the feet on the ground.
        private const int SpriteWidth = 32, SpriteHeight = 48, OriginAboveFeet = 16;

        // The ROM leaves the player lying dead for a while before the next life starts; this is 1.2 seconds, at 60 frames per second.
        private const int DeathDuration = 72;

        // Horizontal screen positions of the ROM's player origin: the stage scrolls once he passes the scroll point (shifted right with two players),
        // and he can't walk further left or right than the outer limits. CenterOffsetX is the origin's distance from WorldPosition.X while standing.
        private const int CenterOffsetX = 15, RomMinScreenX = 0x1A, RomMaxScreenX = 0xE6, RomScrollPoint = 0x80, RomTwoPlayerScrollPoint = 0xB0, RomOtherPlayerMinScreenX = 0x21, RomSpawnScreenX = 48;

        public bool IsInPlay { get { return LifeCount > 0; } }

        // What the ROM's soldier generator reads of a player: his sprite origin's screen X, his Y (the feet), and whether enemies attack
        // (ENEMY_ATTACK_FLAG is set while a player is alive and past the invincibility of a new life).
        public int RomScreenX { get { return RomOriginX() - (int)CurrentStage.CameraPosition.X; } }
        public int RomScreenY { get { return FeetY(); } }
        public bool EnemiesMayAttack { get { return IsInPlay && !IsDying && _spawnTimeRemaining <= 0; } }

        private float ScrollPointX()
        {
            foreach (Player other in CurrentStage.Players)
                if (other != this && other.IsInPlay)
                    return RomTwoPlayerScrollPoint;
            return RomScrollPoint;
        }

        // The ROM won't scroll the stage when the other player would be left behind at the edge of the screen.
        private bool CanScrollStage()
        {
            foreach (Player other in CurrentStage.Players)
                if (other != this && other.IsInPlay && other.WorldPosition.X + CenterOffsetX - CurrentStage.CameraPosition.X < RomOtherPlayerMinScreenX)
                    return false;
            return true;
        }

        #region Content Objects

        private Texture2D _sheet;
        private readonly RomPlayerPose _pose = new RomPlayerPose();

        #endregion

        
        private bool _isProne;   // is player ducking
        private bool _spawnDrop = true; // dropping into the stage at the start of a life, which the ROM shows as a jump

        private bool _isInWater; // set to true when user is on a water platform (wading, jungle stage 1)

        
        // Amount of lives the player has, including the current one.
        public int LifeCount;
        private float _spawnTimeRemaining;
        private const float _spawnTime = 3.0f;
        private int _spawnAnimationElapsedTime; // control flicker of player while spawning.
        public bool Visible;

        private Guid _USBGamePadId { get; set; }
        //private SharpDX.DirectInput.Joystick _joystick;

        private InputState _previousUSBGamePadState;
        private InputState _currentUSBGGamePadState;
        

        public InputState CurrentInputState;
        public InputState PreviousInputState;

        // Keyboard states used to determine key presses
        //public KeyboardState currentKeyboardState;
        //public KeyboardState previousKeyboardState;
        
        // Gamepad states used to determine button presses
        //public GamePadState currentGamePadState;
        //private GamePadState previousGamePadState;

        //public float movement;

        // The ROM keeps the player's vertical speed in 1/256 pixels per frame, and the remainder of the position, which carries over between jumps.
        private int _yVelocity;
        private int _yFraction;
        private bool _edgeFall;      // falling after walking off a ledge or dropping through a floor, which the ROM doesn't count as a jump
        private int _edgeFallEndY;   // the sprite height from which the ROM lets a fall land, and the d-pad steer it
        private int _airDirection;   // -1, 0 or 1: the way the player keeps moving through the air, until the d-pad says otherwise
        private bool _jumpStartedThisFrame;

        // The speed and pull of gravity of the ROM's jump, in 1/256 pixels per frame.
        private const int RomJumpVelocity = -0x410, RomDeathVelocity = -0x280, RomGravity = 0x23;
        // How far the ROM's feet are under its sprite origin, and how far a fall off a ledge goes before it can land.
        private const int FeetBelowOrigin = 16, EdgeFallDistance = 20, CeilingHeight = 10;
        // The sprite origin is 24 pixels below WorldPosition.Y (the bounding box bottom is 40 below it, 16 under the origin).
        private const int OriginBelowPosition = 24;

        public override int Width
        {
            get { return SpriteWidth; }
        }
        
        public Player(int playerID, Game game)
        {
            //PlayerMoveSpeed = 1.5f;
            //MaxGroundVelocity = 1f;

            this._game = game;
            Name = "Player" + playerID.ToString();
            ID = playerID;
            _spawnTimeRemaining = _spawnTime;
            JumpInProgress = true;
            MaxGroundVelocity = 1.0f; // the ROM walks at exactly 1 px/frame

            // X, Y - Y velocity is 0.0 by default, and increases/decreases depending on if player is jumping or falling.
            Velocity = new Vector2(0.0f, 0.0f);

            Gun = CreateStartingGun(game);

            _USBGamePadId = Guid.Empty;
            
        }

        // StartingWeapon (Standard, Machine, Flame, Laser or Spread) and StartingRapid are debugging settings; a bad value is an error.
        private static PlayerGun CreateStartingGun(Game game)
        {
            GunType gunType = GunType.Standard;
            if (game.LaunchParameters.TryGetValue("StartingWeapon", out string weapon))
            {
                gunType = weapon switch
                {
                    "Standard" => GunType.Standard,
                    "Machine" => GunType.MachineGun,
                    "Spread" => GunType.Spread,
                    "Flame" => GunType.Flame,
                    "Laser" => GunType.Laser,
                    _ => throw new InvalidOperationException($"StartingWeapon '{weapon}' must be Standard, Machine, Flame, Laser or Spread.")
                };
            }

            var gun = new PlayerGun();
            gun.Initialize(game.Content, gunType);
            gun.Rapid = game.LaunchParameters.TryGetValue("StartingRapid", out string rapid) && rapid == "true";
            return gun;
        }
        //public void InitializeJoystick(Guid joystickId, DirectInput directInput)
        //{
        //    _USBGamePadId = joystickId;            
        //    //_joystick = new SharpDX.DirectInput.Joystick(directInput, joystickId);

        //    //_joystick.Properties.BufferSize = 128;

        //    //_joystick.Acquire();
            
        //}
        // The ROM's player state (see RomPlayerBoxes) and the point, his sprite origin, that is tested against the enemies' boxes.
        private int HitState
        {
            get { return _isInWater ? RomPlayerBoxes.InWater : JumpInProgress ? RomPlayerBoxes.Jumping : _isProne ? RomPlayerBoxes.Crouching : RomPlayerBoxes.Standing; }
        }

        public Point HitPoint
        {
            get { return new Point(RomOriginX(), _isInWater ? FeetY() : RomY()); }
        }

        public Point FeetPoint
        {
            get { return new Point(RomOriginX(), FeetY()); }
        }

        public Rectangle HitRegion(Vector2 enemyOrigin, int collisionCode)
        {
            return RomPlayerBoxes.Region(HitState, collisionCode, new Point((int)enemyOrigin.X, (int)enemyOrigin.Y));
        }

        // Whether an enemy (or bullet) with the given origin and collision code touches the player, as the ROM tests it: the player is his sprite origin.
        public bool Hits(Vector2 enemyOrigin, int collisionCode)
        {
            // a player crouching in the water can't be seen by the enemies
            if (_isInWater && CurrentInputState.DirectionDown)
                return false;

            return HitRegion(enemyOrigin, collisionCode).Contains(HitPoint);
        }

        public bool IsVulnerable()
        {
            if (_spawnTimeRemaining > 0 || IsDying)
                return false;
            else if (_isInWater && _isProne)
                return false;
            else
                return true;
        }
        
        // Initialize the player
        public void Initialize(ContentManager content, Vector2 position, Stage stage, int lifeCount)
        {

            // Set the player life count
            LifeCount = lifeCount;

            CurrentStage = stage; 

            playerDirection = PlayerDirection.Right;
            
            _sheet = RomPlayer.Load(content, ID);

            // Set the starting position of the player around the middle of the screen and to the back            
            WorldPosition = position; 

            
        }

        // Update the player animation
        public void Update(CVGameTime gameTime)
        {
            if (_bossExitPhase != BossExitPhase.None)
            {
                if (!_game.GamePaused)
                    UpdateBossExit(gameTime);
                return;
            }

            this.GetInput();

            if (!PreviousInputState.StartButtonPressed && CurrentInputState.StartButtonPressed)
                _game.TogglePause();                

            if (!_game.GamePaused)
            {
                if (_spawnTimeRemaining > 0)
                    _spawnTimeRemaining -= (float)gameTime.ElapsedGameTime.TotalSeconds;

                this.UpdateAnimations(gameTime);

                this.Move(gameTime);

                this.ApplyPhysics(gameTime);

                if (this.LifeCount > 0)
                {
                    if (IsDying && _pose.DeathTime >= DeathDuration)
                    {
                        // dead player has been lying there long enough, re-spawn player.
                        this.Spawn();
                    }

                    if (this._spawnTimeRemaining > 0)
                    {
                        this.UpdateSpawnFlicker(gameTime);
                    }
                    else
                    {
                        this.Visible = true;
                    }
                }
                else
                {
                    // player is inactive.
                    this.Visible = false;
                }
            }

        }

        public void BeginBossExit(Vector2 bossPosition, float screenRightX)
        {
            const float openingFloorOffset = 33f;
            const float runningFeetOffset = 40f;
            _bossExitTakeoffX = bossPosition.X - Width;
            _bossExitInteriorX = bossPosition.X + Width;
            _bossExitEndX = screenRightX + Width;
            _bossExitInteriorY = bossPosition.Y + openingFloorOffset - runningFeetOffset;
            _bossExitJumpStarted = false;
            playerDirection = PlayerDirection.Right;
            Velocity = Vector2.Zero;
            IsJumping = false;
            JumpInProgress = false;
            _spawnDrop = false;
            _isProne = false;
            IsDying = false;
            Visible = true;
            StartFalling(0, 0);
            _bossExitPhase = BossExitPhase.Drop;
        }

        private void UpdateBossExit(CVGameTime gameTime)
        {
            playerDirection = PlayerDirection.Right;
            IsJumping = false;
            CurrentInputState.Reset();
            PreviousInputState.Reset();

            switch (_bossExitPhase)
            {
                case BossExitPhase.Drop:
                    Velocity.X = 0;
                    ApplyRomPhysics(gameTime);
                    if (IsOnGround)
                    {
                        _bossExitPhase = BossExitPhase.Approach;
                    }
                    break;

                case BossExitPhase.Approach:
                    CurrentInputState.DirectionRight = true;
                    CurrentInputState.Movement = 1f;
                    Move(gameTime);
                    ApplyPhysics(gameTime);
                    if (WorldPosition.X >= _bossExitTakeoffX)
                        _bossExitPhase = BossExitPhase.Jump;
                    break;

                case BossExitPhase.Jump:
                    CurrentInputState.DirectionRight = true;
                    CurrentInputState.Movement = 1f;
                    if (IsOnGround && !_bossExitJumpStarted)
                    {
                        StartJump();
                        _bossExitJumpStarted = true;
                    }
                    Move(gameTime);
                    ApplyPhysics(gameTime);
                    if (WorldPosition.X >= _bossExitInteriorX)
                    {
                        WorldPosition.Y = _bossExitInteriorY;
                        Velocity.Y = 0;
                        JumpInProgress = false;
                        _isInWater = false;
                        gunDirection = GunDirection.Neutral;
                        _bossExitPhase = BossExitPhase.Run;
                    }
                    break;

                case BossExitPhase.Run:
                    JumpInProgress = false;
                    IsOnGround = true;
                    Velocity.X = MaxGroundVelocity;
                    WorldPosition.X += MaxGroundVelocity;
                    WorldPosition.Y = _bossExitInteriorY;
                    if (WorldPosition.X >= _bossExitEndX)
                    {
                        Velocity = Vector2.Zero;
                        Visible = false;
                        _bossExitPhase = BossExitPhase.Complete;
                    }
                    break;

                case BossExitPhase.Complete:
                    return;
            }

            UpdateAnimations(gameTime);
        }

        public void Spawn()
        {
            //Position.X = currentStage.CameraPosition + new Vector2(5, 0);
            playerDirection = PlayerDirection.Right;
            WorldPosition = CurrentStage.CameraPosition + new Vector2(RomSpawnScreenX - CenterOffsetX, 0);
            //Position.Y = 0;
            this.WorldPosition.Y = 0;
            WorldPosition.Y = 0;
            Velocity = new Vector2(0f, 0f);
            IsDying = false;
            _spawnDrop = true;
            _spawnTimeRemaining = _spawnTime;
            _yFraction = 0;
            _yVelocity = 0;
            _edgeFall = false;
            _airDirection = 0;
            JumpInProgress = true;
            IsOnGround = false;
            
        }
        private void UpdateSpawnFlicker(CVGameTime gameTime)
        {
            _spawnAnimationElapsedTime += (int)gameTime.ElapsedGameTime.TotalMilliseconds;
            const int spawnFlickerTime = 15;
            if (_spawnAnimationElapsedTime >= spawnFlickerTime)
            {
                // toggle visibility to create flicker effect.
                Visible = !Visible;
                _spawnAnimationElapsedTime = 0;
            }
        }
        
        private void UpdateAnimations(CVGameTime gameTime)
        {
            _pose.Update(PoseState());
        }

        private RomPlayerPose.Aim CurrentAim()
        {
            switch (gunDirection)
            {
                case GunDirection.StraightUp: return RomPlayerPose.Aim.Up;
                case GunDirection.High: return RomPlayerPose.Aim.High;
                case GunDirection.Low: return RomPlayerPose.Aim.Low;
                case GunDirection.StraightDown: return RomPlayerPose.Aim.Down;
                default: return RomPlayerPose.Aim.Neutral;
            }
        }

        // In the water the ROM puts the player's origin on the water line instead of 16 pixels above the feet.
        private bool IsWading
        {
            get { return _isInWater && IsOnGround && !JumpInProgress && !IsDying; }
        }

        private RomPlayerPose.State PoseState()
        {
            return new RomPlayerPose.State
            {
                Dying = IsDying,
                FacingLeft = playerDirection == PlayerDirection.Left,
                OnGround = IsOnGround,
                Jumping = JumpInProgress || _spawnDrop,
                SpawnDrop = _spawnDrop,
                OnWater = IsWading,
                Prone = _isProne,
                Walking = Math.Abs(Velocity.X) > 0 ||
                    CurrentInputState.DirectionLeft != CurrentInputState.DirectionRight,
                Aim = CurrentAim()
            };
        }

        // The origin of the ROM's player sprite, in the world.
        private Vector2 SpriteOrigin()
        {
            return new Vector2(RomOriginX(), FeetY() - (_pose.OriginInWater ? 0 : OriginAboveFeet));
        }

        public void GetInput()
        {   
            GamePadState currentXBox360GamePadState;
            Microsoft.Xna.Framework.Input.KeyboardState currentKeyboardState;

            // Save the previous state of the input so we can determine single key/button presses
            if (CurrentInputState != null)
            {
                PreviousInputState.CopyFrom(CurrentInputState);
                CurrentInputState.Reset();
            }
            else
            {
                PreviousInputState = new InputState();
                CurrentInputState = new InputState();
            }

            if (_USBGamePadId != Guid.Empty)
            {
                if (_currentUSBGGamePadState != null)
                {
                    //ProcessUSBInput();
                    
                }
                else
                {
                    _previousUSBGamePadState = new InputState();
                    _currentUSBGGamePadState = new InputState();
                }

            }

            

            currentXBox360GamePadState = GetGamePadInput(); 
            // only handle keyboard input for player #1. other players must use gamepads.
            currentKeyboardState = Microsoft.Xna.Framework.Input.Keyboard.GetState();                
            
            if ((currentXBox360GamePadState.IsButtonDown(Buttons.DPadUp)) || (this.ID == 1 && currentKeyboardState.IsKeyDown(Keys.Up)) || (_currentUSBGGamePadState != null && _currentUSBGGamePadState.DirectionUp))
                CurrentInputState.DirectionUp = true;
            if ((currentXBox360GamePadState.IsButtonDown(Buttons.DPadDown)) || (this.ID == 1 && currentKeyboardState.IsKeyDown(Keys.Down)) || (_currentUSBGGamePadState != null && _currentUSBGGamePadState.DirectionDown))
                CurrentInputState.DirectionDown = true;
            if ((currentXBox360GamePadState.IsButtonDown(Buttons.DPadLeft)) || (this.ID == 1 && currentKeyboardState.IsKeyDown(Keys.Left)) || (_currentUSBGGamePadState != null && _currentUSBGGamePadState.DirectionLeft))
                CurrentInputState.DirectionLeft = true;
            if ((currentXBox360GamePadState.IsButtonDown(Buttons.DPadRight)) || (this.ID == 1 && currentKeyboardState.IsKeyDown(Keys.Right)) || (_currentUSBGGamePadState != null && _currentUSBGGamePadState.DirectionRight))
                CurrentInputState.DirectionRight = true;
            // Nintendo-style layout: the bottom/left face button (Xbox A, NES B) fires and the right one (Xbox B, NES A) jumps.
            if ((currentXBox360GamePadState.IsButtonDown(Buttons.A)) || (currentXBox360GamePadState.IsButtonDown(Buttons.X)) || (this.ID == 1 && currentKeyboardState.IsKeyDown(Keys.A)) || (_currentUSBGGamePadState != null && _currentUSBGGamePadState.WeaponButtonPressed))
                CurrentInputState.WeaponButtonPressed = true;
            if ((currentXBox360GamePadState.IsButtonDown(Buttons.B)) || (this.ID == 1 && currentKeyboardState.IsKeyDown(Keys.Space)) || (_currentUSBGGamePadState != null && _currentUSBGGamePadState.JumpButtonPressed))
                CurrentInputState.JumpButtonPressed = true;
            if ((currentXBox360GamePadState.IsButtonDown(Buttons.Start)) || (this.ID == 1 && currentKeyboardState.IsKeyDown(Keys.Enter)) || (_currentUSBGGamePadState != null && _currentUSBGGamePadState.StartButtonPressed))
                CurrentInputState.StartButtonPressed = true;

            if (!IsDying && !_game.GamePaused)
            {
                DetermineAnalogHorizontalMovement(currentXBox360GamePadState, currentKeyboardState);                
            }
        }

        //private void ProcessUSBInput()
        //{
        //    _previousUSBGamePadState.CopyFrom(_currentUSBGGamePadState);

        //    _joystick.Poll();

        //    var datas = _joystick.GetBufferedData();
        //    foreach (var state in datas)
        //    {
        //        switch (state.Offset)
        //        {
        //            case JoystickOffset.Buttons4:
        //            case JoystickOffset.Buttons3:
        //                _currentUSBGGamePadState.WeaponButtonPressed = state.Value == 128 ? true : false;
        //                break;
        //            case JoystickOffset.Buttons2:
        //            case JoystickOffset.Buttons1:
        //                _currentUSBGGamePadState.JumpButtonPressed = state.Value == 128 ? true : false;
        //                break;
        //            case JoystickOffset.Buttons9:
        //                _currentUSBGGamePadState.StartButtonPressed = state.Value == 128 ? true : false;
        //                break;
        //            case JoystickOffset.X:
        //                if (state.Value < 32767)
        //                {
        //                    _currentUSBGGamePadState.DirectionRight = false;
        //                    _currentUSBGGamePadState.DirectionLeft = true;
        //                }
        //                else if (state.Value > 32767)
        //                {
        //                    _currentUSBGGamePadState.DirectionLeft = false;
        //                    _currentUSBGGamePadState.DirectionRight = true;
        //                }
        //                else
        //                {
        //                    _currentUSBGGamePadState.DirectionLeft = false;
        //                    _currentUSBGGamePadState.DirectionRight = false;
        //                }
        //                break;
        //            case JoystickOffset.Y:
        //                if (state.Value < 32767)
        //                {
        //                    _currentUSBGGamePadState.DirectionUp = true;
        //                    _currentUSBGGamePadState.DirectionDown = false;
        //                }
        //                else if (state.Value > 32767)
        //                {
        //                    _currentUSBGGamePadState.DirectionUp = false;
        //                    _currentUSBGGamePadState.DirectionDown = true;
        //                }
        //                else
        //                {
        //                    _currentUSBGGamePadState.DirectionDown = false;
        //                    _currentUSBGGamePadState.DirectionUp = false;
        //                }
        //                break;
        //        }
        //    }
        //}

        private void DetermineAnalogHorizontalMovement(GamePadState currentGamePadState, Microsoft.Xna.Framework.Input.KeyboardState currentKeyboardState)
        {
            CurrentInputState.Movement = currentGamePadState.ThumbSticks.Left.X * MoveStickScale;

            // Ignore small movements to prevent running in place.
            if (Math.Abs(CurrentInputState.Movement) < 0.5f)
                CurrentInputState.Movement = 0.0f;

            if (currentGamePadState.IsButtonDown(Buttons.DPadLeft))
                CurrentInputState.Movement = -1.0f;
            if (ID == 1 && currentKeyboardState.IsKeyDown(Keys.Left))
                CurrentInputState.Movement = -1.0f;

            if (currentGamePadState.IsButtonDown(Buttons.DPadRight))
                CurrentInputState.Movement = 1.0f;
            if (ID == 1 && currentKeyboardState.IsKeyDown(Keys.Right))
                CurrentInputState.Movement = 1.0f;
        }
        private GamePadState GetGamePadInput()
        {
            GamePadState currentGamePadState;
            if (ID == 1)
                currentGamePadState = GamePad.GetState(PlayerIndex.One);
            else if (ID == 2)
                currentGamePadState = GamePad.GetState(PlayerIndex.Two);
            else if (ID == 3)
                currentGamePadState = GamePad.GetState(PlayerIndex.Three);
            else if (ID == 4)
                currentGamePadState = GamePad.GetState(PlayerIndex.Four);
            else
                throw new Exception("ID: " + ID.ToString() + " not supported.");

            return currentGamePadState;
        }

        public override void Move(CVGameTime gameTime)
        {
            if (this.IsDying && !this.IsOnGround)
            {
                // player knocked BACKWARDS at full velocity while in midair dying animation
                Velocity.X = -(int)this.playerDirection * MaxGroundVelocity;
            }
            else
            {
                Velocity.X = CurrentInputState.Movement * MaxGroundVelocity;
                if (this.Velocity.X > 0)
                    this.playerDirection = Player.PlayerDirection.Right;
                else if (this.Velocity.X < 0)
                    this.playerDirection = Player.PlayerDirection.Left;
            }

            if (!IsDying)
            {
                #region Walk Left or Right
                // like the ROM, pressing both makes him go right
                if (CurrentInputState.DirectionRight)
                {
                    this.Velocity.X = MaxGroundVelocity;
                    this.playerDirection = Player.PlayerDirection.Right;
                }
                else if (CurrentInputState.DirectionLeft)
                {
                    this.Velocity.X = -MaxGroundVelocity;
                    this.playerDirection = Player.PlayerDirection.Left;
                }
                #endregion

                #region Player Ducking
                // player only stays prone as long as he is pressing down.
                this._isProne = CurrentInputState.DirectionDown && this.Velocity.X == 0 && this.IsOnGround;
                #endregion

                #region Begin Jump/Drop Down
                // A player in the water can't jump
                if (!this.PreviousInputState.JumpButtonPressed && this.CurrentInputState.JumpButtonPressed && this.IsOnGround && !this._isInWater)
                {
                    bool onlyDown = CurrentInputState.DirectionDown && !CurrentInputState.DirectionLeft && !CurrentInputState.DirectionRight;
                    if (!onlyDown)
                    {
                        StartJump();
                    }
                    else if (CurrentStage.HasRomCollisionBelow(RomOriginX(), FeetY()))
                    {
                        // down and jump drops through the floor, if there is anything below to land on
                        _isProne = false;
                        StartFalling(EdgeFallDistance, 0);
                    }
                }
                #endregion

                #region Point Gun
                if (CurrentInputState.DirectionUp && !CurrentInputState.DirectionLeft && !CurrentInputState.DirectionRight)
                    gunDirection = GunDirection.StraightUp;
                else if (CurrentInputState.DirectionDown && !CurrentInputState.DirectionLeft && !CurrentInputState.DirectionRight && JumpInProgress)
                    gunDirection = GunDirection.StraightDown;
                else if (CurrentInputState.DirectionUp && (CurrentInputState.DirectionLeft || CurrentInputState.DirectionRight))
                    gunDirection = GunDirection.High;
                else if (CurrentInputState.DirectionDown && (CurrentInputState.DirectionLeft || CurrentInputState.DirectionRight))
                    gunDirection = GunDirection.Low;
                else
                    gunDirection = GunDirection.Neutral;
                #endregion

                

                #region Fire gun if button pressed

                // firing gun (note: player cannot fire gun while underwater, or aim down while wading)
                if (!(this._isInWater && this._isProne) &&
                    !(IsWading && gunDirection == GunDirection.Low))
                {
                    UpdateGun(Gun);
                }
                #endregion

            }  // !IsDying

            

        }

        

        public override void ApplyPhysics(CVGameTime gameTime)
        {
            ApplyRomPhysics(gameTime);
            
            // do not allow player to move off left side of camera view.
            if (_bossExitPhase == BossExitPhase.None)
            {
                float cameraX = CurrentStage.CameraPosition.X;
                this.WorldPosition.X = MathHelper.Clamp(this.WorldPosition.X, cameraX + RomMinScreenX - CenterOffsetX, cameraX + RomMaxScreenX - CenterOffsetX);

                if (!CurrentStage.AutoScroll && CanScrollStage())
                {
                    // Like the ROM, the player stays at the scroll point while the stage moves by however far he walks past it.
                    float overshoot = this.WorldPosition.X + CenterOffsetX - (cameraX + ScrollPointX());
                    if (overshoot > 0)
                        CurrentStage.CameraPosition.X += overshoot;

                    CurrentStage.BeginAutoScrollIfAtStageEnd();
                }
            }

            if (!IsDying || IsOnGround)
                this.CurrentInputState.Movement = 0.0f;
                        
        }

        private int RomOriginX() { return (int)WorldPosition.X + CenterOffsetX; }

        private int RomY() { return (int)WorldPosition.Y + OriginBelowPosition; }

        private int FeetY() { return RomY() + FeetBelowOrigin; }

        // Moves the way the ROM does: the speed is added to the position in 1/256 pixels, and the remainder carries over to the next frame.
        private void MoveY()
        {
            int total = (int)WorldPosition.Y * 256 + _yFraction + _yVelocity;
            WorldPosition.Y = total >> 8;
            _yFraction = total & 0xFF;
            Velocity.Y = _yVelocity / 256f;
        }

        private void StartJump()
        {
            _isProne = false;
            JumpInProgress = true;
            _edgeFall = false;
            _yVelocity = RomJumpVelocity;
            _airDirection = 0;
            _jumpStartedThisFrame = true;
            IsOnGround = false;
        }

        // Falls without a jump, like walking off a ledge or dropping through a floor: the fall can't land until it has gone the distance.
        private void StartFalling(int distance, int direction)
        {
            _isProne = false;
            _edgeFall = true;
            _edgeFallEndY = RomY() + distance;
            _airDirection = direction;
            _yVelocity = 0;
            IsOnGround = false;
        }

        private void SteerInAir()
        {
            if (CurrentInputState.DirectionRight)
                _airDirection = 1;
            else if (CurrentInputState.DirectionLeft)
                _airDirection = -1;
        }

        private void Land(int collisionCode)
        {
            int feetY = FeetY();
            WorldPosition.Y += (feetY / 16) * 16 + 4 - feetY;
            _yVelocity = 0;
            Velocity.Y = 0;
            JumpInProgress = false;
            _edgeFall = false;
            _spawnDrop = false;
            IsOnGround = true;
            _isInWater = collisionCode == Stage.RomWater;
            RomAudio.PlayEffect(GameSounds.PlayerLand);
        }

        private void ApplyRomPhysics(CVGameTime gameTime)
        {
            previousPosition = WorldPosition;

            if (IsDying)
                DeathPhysics();
            else if (_edgeFall)
                EdgeFallPhysics();
            else if (JumpInProgress || _spawnDrop)
                JumpPhysics();
            else
                GroundPhysics();

            WorldPosition.X += Velocity.X;
            HandleSolids(gameTime);
        }

        private void GroundPhysics()
        {
            int code = CurrentStage.GetRomCollisionCode(RomOriginX() + Velocity.X, FeetY());
            if (code == Stage.RomEmpty && _bossExitPhase == BossExitPhase.None)
            {
                // walked off the edge; the X movement of this frame still happens
                StartFalling(EdgeFallDistance, (int)playerDirection);
            }
            else if (code != Stage.RomEmpty)
            {
                _isInWater = code == Stage.RomWater;
            }
        }

        private void JumpPhysics()
        {
            Velocity.X = 0;
            if (_jumpStartedThisFrame)
            {
                _jumpStartedThisFrame = false;
                return;
            }

            if (_yVelocity >= 0)
            {
                // Falling fast enough to land, the ROM looks for the ground at its own pace: always when fast, and only near the top of a tile when slower.
                int fall = _yVelocity >> 8;
                bool check = fall >= 4 || (fall >= 1 && (RomY() & 15) < 8);
                if (check)
                {
                    int code = CurrentStage.GetRomCollisionCode(RomOriginX(), FeetY());
                    if (code != Stage.RomEmpty)
                    {
                        SteerInAir();
                        Land(code);
                        Velocity.X = _airDirection;
                        return;
                    }
                }
            }
            else if (_bossExitPhase == BossExitPhase.None &&
                CurrentStage.GetRomCollisionCode(RomOriginX(), RomY() - CeilingHeight) == Stage.RomSolid)
            {
                _yVelocity = 0;
            }

            _yVelocity += RomGravity;
            MoveY();
            SteerInAir();
            Velocity.X = _airDirection;
        }

        private void EdgeFallPhysics()
        {
            Velocity.X = 0;
            if (RomY() >= _edgeFallEndY)
            {
                int code = CurrentStage.GetRomCollisionCode(RomOriginX(), FeetY());
                if (code != Stage.RomEmpty)
                {
                    Land(code);
                    return;
                }
            }

            _yVelocity += RomGravity;
            MoveY();
            if (RomY() >= _edgeFallEndY)
                SteerInAir();
            Velocity.X = _airDirection;
        }

        // The ROM throws the player up and back when killed, and he lands once he is falling fast enough on anything that isn't water.
        private void DeathPhysics()
        {
            Velocity.X = 0;
            if (IsOnGround)
                return;

            if (_yVelocity >= 0x200)
            {
                int code = CurrentStage.GetRomCollisionCode(RomOriginX(), FeetY());
                if (code != Stage.RomEmpty && code != Stage.RomWater)
                {
                    int feetY = FeetY();
                    WorldPosition.Y += (feetY / 16) * 16 + 4 - feetY;
                    _yVelocity = 0;
                    Velocity.Y = 0;
                    JumpInProgress = false;
                    IsOnGround = true;
                    return;
                }
            }

            _yVelocity += RomGravity;
            MoveY();
            Velocity.X = -(int)playerDirection;
        }

        private void HandleSolids(CVGameTime gameTime)
        {

            if (this.WorldPosition.Y > Game.iScreenModelHeight && IsDying == false)
            {
                Die(gameTime);
            }
            Rectangle playerbounds;
            playerbounds = this.BoundingBox();            

            if (CurrentStage.BossBarrierX is float barrierX && _bossExitPhase == BossExitPhase.None && playerbounds.Right > barrierX)
            {
                WorldPosition = new Vector2(WorldPosition.X - (playerbounds.Right - barrierX), WorldPosition.Y);
                playerbounds = this.BoundingBox();
            }

            int leftTile = (int)Math.Floor((float)playerbounds.Left / CurrentStage.TileWidth);
            int rightTile = (int)Math.Ceiling(((float)playerbounds.Right / CurrentStage.TileWidth)) - 1;
            int topTile = (int)Math.Floor((float)playerbounds.Top / CurrentStage.TileHeight);
            int bottomTile = (int)Math.Ceiling(((float)playerbounds.Bottom / CurrentStage.TileHeight)) - 1;

            // walls keep the player from walking into them
            for (int y = topTile; y <= bottomTile; ++y)
            {
                for (int x = leftTile; x <= rightTile; ++x)
                {
                    StageTile stageTile = CurrentStage.getStageTileByGridPosition(x, y);

                    if (stageTile != null && stageTile.IsImpassable() && _bossExitPhase != BossExitPhase.Jump)
                    {
                        Rectangle tilebounds = CurrentStage.getTileBoundsByGridPosition(x, y);
                        Vector2 depth = RectangleExtensions.GetIntersectionDepth(playerbounds, tilebounds);

                        if (playerbounds.Intersects(tilebounds))
                        {
                            WorldPosition = new Vector2(WorldPosition.X + depth.X, WorldPosition.Y);
                            playerbounds = this.BoundingBox();
                        }
                    }
                }
            }
        }

        public override Rectangle BoundingBox()
        {
            //int iFootWidth = 8;
            //int iSpriteOffsetTop;
            //int iSpriteOffsetBottom;
            //if (IsProne)
            //{
            //    iSpriteOffsetTop = 27;
            //    iSpriteOffsetBottom = 35;
            //}
            //else
            //{
            //    iSpriteOffsetTop = 6;
            //    iSpriteOffsetBottom = 14;
            //}
            //int iSpriteOffsetX = 0;

            //if (playerDirection == PlayerDirection.Right)
            //    iSpriteOffsetX = 11;
            //else
            //    iSpriteOffsetX = 11;


            //return new Rectangle((int)WorldPosition.X + iSpriteOffsetX, (int)WorldPosition.Y + iSpriteOffsetTop, iFootWidth, idle.FrameHeight - iSpriteOffsetBottom);
            return BoundingBox(new Vector2(0, 0));

        }
        public Rectangle BoundingBox(Vector2 offset)
        {
            Vector2 position = this.WorldPosition + offset;

            int iFootWidth;
            int iSpriteOffsetTop;
            int iSpriteOffsetBottom;
            if (_isProne)
            {
                iFootWidth = 20;
                iSpriteOffsetTop = 27;
                iSpriteOffsetBottom = 35;
            }
            else
            {
                iFootWidth = 8;
                iSpriteOffsetTop = 6;
                iSpriteOffsetBottom = 14;
            }
            int iSpriteOffsetX = 0;

            
            if (playerDirection == PlayerDirection.Right)
                iSpriteOffsetX = 11;
            else
                iSpriteOffsetX = 11;


            return new Rectangle((int)position.X + iSpriteOffsetX, (int)position.Y + iSpriteOffsetTop, iFootWidth, SpriteHeight - iSpriteOffsetBottom);
        }
        public Rectangle HurtBox()
        {
            if (this.JumpInProgress)
            {
                int iSpriteOffsetTop = 6;
                int iSpriteOffsetBottom = 30;
                int iSpriteOffsetX = 8;                
                Vector2 position = this.WorldPosition;

                return new Rectangle((int)position.X + iSpriteOffsetX, (int)position.Y + iSpriteOffsetTop, this.Width - (iSpriteOffsetX * 2), SpriteHeight - iSpriteOffsetBottom);
            }
            else
            {
                return this.BoundingBox();
            }
        }
        public override void Die(CVGameTime gameTime)
        {
            RomAudio.PlayEffect(GameSounds.PlayerDeath);
            
            if (LifeCount > 0)
                LifeCount--;

            IsDying = true;

            // player is knocked up and back, whatever he was doing
            IsOnGround = false;
            JumpInProgress = true;
            _edgeFall = false;
            _isProne = false;
            _yVelocity = RomDeathVelocity;

            // player loses special gun if they die.
            if (Gun.GunType != GunType.Standard || Gun.Rapid)
            {
                var standard = new PlayerGun();
                standard.Initialize(_game.Content, GunType.Standard);
                standard.TakeOver(Gun);
                Gun = standard;
            }
        }

        // Runs once a frame, as the ROM's check_player_fire does.
        private void UpdateGun(PlayerGun gun)
        {
            bool buttonDown = CurrentInputState.WeaponButtonPressed;
            bool buttonPressed = buttonDown && !PreviousInputState.WeaponButtonPressed;

            int aim = RomPlayer.AimCode(JumpInProgress, playerDirection == PlayerDirection.Left, _isProne, CurrentAim());

            // Bullets start where the ROM puts them, which is their center.
            Point offset = RomPlayer.BulletOffset(JumpInProgress, aim);
            Vector2 origin = SpriteOrigin();
            Vector2 gunBarrelLocation = new Vector2(origin.X + offset.X, origin.Y + offset.Y);

            var projectiles = gun.Update(buttonDown, buttonPressed, gunBarrelLocation, aim, CurrentStage);
            if (projectiles.Count > 0)
            {
                _pose.StartRecoil();
                CurrentStage.Projectiles.AddRange(projectiles);
            }
        }

        public override void Draw(SpriteBatch spriteBatch)
        {
            RomPlayer.Draw(spriteBatch, _sheet, _pose.Frame, SpriteOrigin() - CurrentStage.CameraPosition, _pose.FlipHorizontally, _pose.CutBelowOrigin);

            base.Draw(spriteBatch);

        }

    }
}
