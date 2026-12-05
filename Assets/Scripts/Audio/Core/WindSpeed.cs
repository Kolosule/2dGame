using System;

namespace Game.Audio.Core
{
    public static class WindSpeed
    {
        public static float Intensity(float speed, float startSpeed, float fullSpeed)
        {
            if (float.IsNaN(speed) || float.IsInfinity(speed)) return 0f;
            if (fullSpeed <= startSpeed) return speed > startSpeed ? 1f : 0f;
            return Math.Max(0f, Math.Min(1f, (speed - startSpeed) / (fullSpeed - startSpeed)));
        }

        public static float Smooth(float current, float target, float deltaTime, float fadeSeconds)
        {
            if (fadeSeconds <= 0f) return target;
            float step = Math.Max(0f, deltaTime) / fadeSeconds;
            if (Math.Abs(target - current) <= step) return target;
            return current + Math.Sign(target - current) * step;
        }
    }
}
