namespace Project.Core
{
    public enum Stance { Stand, Crouch, Crawl }

    public readonly struct StanceProfile
    {
        public readonly float Height;
        public readonly float EyeHeight;
        public readonly float WalkSpeed;
        public readonly float RunSpeed;

        public StanceProfile(float height, float eyeHeight, float walkSpeed, float runSpeed)
        {
            Height = height;
            EyeHeight = eyeHeight;
            WalkSpeed = walkSpeed;
            RunSpeed = runSpeed;
        }
    }

    /// <summary>
    /// Body stances. Crouch/crawl matter for smoke: the smoke layer fills from the ceiling down and
    /// the eye height decides exposure (see Project.Fire smoke model).
    /// </summary>
    public static class StanceRules
    {
        static readonly StanceProfile s_Stand = new StanceProfile(1.80f, 1.65f, 1.6f, 4.0f);
        static readonly StanceProfile s_Crouch = new StanceProfile(1.20f, 1.05f, 1.0f, 1.0f);
        static readonly StanceProfile s_Crawl = new StanceProfile(0.60f, 0.45f, 0.55f, 0.55f);

        public static StanceProfile Get(Stance stance)
        {
            switch (stance)
            {
                case Stance.Crouch: return s_Crouch;
                case Stance.Crawl: return s_Crawl;
                default: return s_Stand;
            }
        }

        public static Stance ToggleCrouch(Stance s) => s == Stance.Crouch ? Stance.Stand : Stance.Crouch;

        /// <summary>Leaving crawl goes back to crouch (you do not jump up into the smoke).</summary>
        public static Stance ToggleCrawl(Stance s) => s == Stance.Crawl ? Stance.Crouch : Stance.Crawl;

        public static bool CanSprint(Stance s) => s == Stance.Stand;

        public static float Speed(Stance s, bool sprint)
        {
            var p = Get(s);
            return sprint && CanSprint(s) ? p.RunSpeed : p.WalkSpeed;
        }
    }
}
