using RunAndGun.GameObjects;

namespace RunAndGun.Animations
{
    /// <summary>A spread bullet, which grows through the frames of its sheet and then stays at its largest.</summary>
    public class SpreadBulletAnimation : Animation
    {
        public override void Update(CVGameTime gameTime)
        {
            if (currentFrame == frameCount - 1)
                elapsedTime = 0;
            base.Update(gameTime);
        }
    }
}
