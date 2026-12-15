using UnityEngine;

namespace AICompanion.RagdollDrop
{
    /// <summary>
    /// One manual Physics 2D step. Run is false when Unity is already stepping
    /// the world, or when the fixed timestep cannot be used.
    /// </summary>
    public readonly struct RagdollPhysicsStep
    {
        public readonly bool Run;
        public readonly float Seconds;

        public RagdollPhysicsStep(bool run, float seconds)
        {
            Run = run;
            Seconds = seconds;
        }
    }

    /// <summary>
    /// ProjectSettings keeps Physics 2D in SimulationMode2D.Script
    /// (m_SimulationMode 2). Play does not step that world, so a dynamic body
    /// with gravity stays where it was spawned until something calls
    /// Physics2D.Simulate. One plan is one fixed step. The stage's FixedUpdate
    /// already repeats the call when a frame falls behind, which matches the
    /// built-in FixedUpdate simulation. SimulationMode2D.FixedUpdate and
    /// SimulationMode2D.Update already step, so a second Simulate would move
    /// her twice per tick.
    /// </summary>
    public static class RagdollPhysicsStepper
    {
        public static RagdollPhysicsStep Plan(SimulationMode2D mode, float fixedDeltaTime)
        {
            if (mode != SimulationMode2D.Script || fixedDeltaTime <= 0f)
                return new RagdollPhysicsStep(false, 0f);

            return new RagdollPhysicsStep(true, fixedDeltaTime);
        }
    }
}
