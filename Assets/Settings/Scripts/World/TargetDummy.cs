using FogWorld.Enemies;

namespace FogWorld.World
{
    /// <summary>
    /// Stationary practice enemy: takes hits and disappears when its health runs out. Does nothing else.
    /// The simplest Enemy, so it shares their death, reset and group rules.
    /// </summary>
    public class TargetDummy : Enemy
    {
        protected override bool ReactsToPlayer => false;
        protected override void Tick(float dt) { }
    }
}
