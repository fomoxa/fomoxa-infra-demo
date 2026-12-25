using System;

namespace MyGame.Network.Models
{
    /// <summary>
    /// The jump course: platforms in a spiral, each one <see cref="StepHeight"/> higher than the one before.
    /// Shared by the Unity client and the console server, so it uses only float and System, with no Unity dependency.
    /// Platforms are one-way: you can jump through from below and land on top, but walking into the side is blocked.
    /// A player's score is the highest step (platform index) stood on.
    /// </summary>
    public static class Course
    {
        public const int Count = 18;
        public const float StepHeight = 1.4f;
        public const float PlatformHalf = 1.75f;
        public const float Thickness = 0.4f;
        public const float Radius = 7f;
        public const float AngleStepDegrees = 40f;

        public const float Speed = 6f;
        public const float Bounds = 23f;
        public const float Gravity = 25f;
        public const float JumpSpeed = 9.5f;
        public const float PlayerRadius = 0.5f;
        public const float PlayerHeight = 2f;

        /// <summary>The center of the capsule is half its height above the feet.</summary>
        public const float HalfHeight = PlayerHeight / 2f;

        private const float Epsilon = 0.05f;

        private static readonly float[] CenterX = new float[Count];
        private static readonly float[] CenterZ = new float[Count];

        static Course()
        {
            for (int i = 0; i < Count; i++)
            {
                double angle = i * AngleStepDegrees * Math.PI / 180.0;
                CenterX[i] = (float)(Math.Sin(angle) * Radius);
                CenterZ[i] = (float)(Math.Cos(angle) * Radius);
            }
        }

        /// <summary>Platform <paramref name="step"/> (1..Count): center X, Z and the height of the top.</summary>
        public static void Platform(int step, out float x, out float z, out float top)
        {
            x = CenterX[step - 1];
            z = CenterZ[step - 1];
            top = step * StepHeight;
        }

        /// <summary>Ground height under the feet: the highest platform top at or below the feet, or 0 (the floor) when there is none.</summary>
        public static float GroundHeight(float x, float z, float feetY)
        {
            float ground = 0f;
            for (int i = 0; i < Count; i++)
            {
                float top = (i + 1) * StepHeight;
                if (top <= feetY + Epsilon && top > ground && Inside(i, x, z, 0f))
                {
                    ground = top;
                }
            }

            return ground;
        }

        /// <summary>Index (1..Count) of the platform the player stands on; 0 on the floor.</summary>
        public static int StepAt(float x, float z, float feetY)
        {
            for (int i = Count - 1; i >= 0; i--)
            {
                float top = (i + 1) * StepHeight;
                if (Math.Abs(top - feetY) <= Epsilon && Inside(i, x, z, 0f))
                {
                    return i + 1;
                }
            }

            return 0;
        }

        /// <summary>Whether moving to (x, z) with the feet at this height runs into the side of a platform.</summary>
        public static bool Blocked(float x, float z, float feetY)
        {
            for (int i = 0; i < Count; i++)
            {
                float top = (i + 1) * StepHeight;
                float bottom = top - Thickness;
                bool overlapsVertically = feetY < top - Epsilon && feetY + PlayerHeight > bottom;
                if (overlapsVertically && Inside(i, x, z, PlayerRadius))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// One tick of movement and jumping: shared by Unity (host) and the console server, so both always give the same result.
        /// (dirX, dirZ) is already limited to length 1 or less.
        /// </summary>
        public static void Simulate(ref float x, ref float feet, ref float z, ref float vy, float dirX, float dirZ, bool jump, float dt)
        {
            float nx = Math.Min(Bounds, Math.Max(-Bounds, x + dirX * Speed * dt));
            float nz = Math.Min(Bounds, Math.Max(-Bounds, z + dirZ * Speed * dt));
            if (Blocked(nx, nz, feet))
            {
                // Slide along the platform edge when one axis is still free.
                if (!Blocked(nx, z, feet))
                {
                    nz = z;
                }
                else if (!Blocked(x, nz, feet))
                {
                    nx = x;
                }
                else
                {
                    nx = x;
                    nz = z;
                }
            }

            float ground = GroundHeight(nx, nz, feet);
            bool grounded = vy <= 0f && feet <= ground + 0.001f;
            if (jump && grounded)
            {
                vy = JumpSpeed;
                grounded = false;
            }

            if (grounded)
            {
                feet = ground;
                vy = 0f;
            }
            else
            {
                vy -= Gravity * dt;
                float next = feet + vy * dt;
                if (vy <= 0f && next <= ground)
                {
                    next = ground;
                    vy = 0f;
                }

                feet = next;
            }

            x = nx;
            z = nz;
        }

        private static bool Inside(int index, float x, float z, float margin) =>
            Math.Abs(x - CenterX[index]) <= PlatformHalf + margin && Math.Abs(z - CenterZ[index]) <= PlatformHalf + margin;
    }
}
