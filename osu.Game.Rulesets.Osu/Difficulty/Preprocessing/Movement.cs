// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osuTK;

namespace osu.Game.Rulesets.Osu.Difficulty.Preprocessing
{
    public class Movement
    {
        public Vector2 StartPosition { get; set; }
        public Vector2 EndPosition { get; set; }

        public double StartTime { get; set; }
        public double EndTime { get; set; }

        public double StartRadius { get; set; }
        public double EndRadius { get; set; }

        public bool IsNested { get; set; }

        public Movement? PreviousMovement { get; set; }
        public Movement? NextMovement { get; set; }

        public double Time => Math.Max(EndTime - StartTime, OsuDifficultyHitObject.MIN_DELTA_TIME);
        public double Distance => (EndPosition * (OsuDifficultyHitObject.NORMALISED_RADIUS / (float)Math.Max(StartRadius, EndRadius)) - StartPosition * (OsuDifficultyHitObject.NORMALISED_RADIUS / (float)Math.Max(EndRadius, StartRadius))).Length;

        public double Angle(Movement other, bool signed = false)
        {
            Vector2 v1 = other.StartPosition - other.EndPosition;
            Vector2 v2 = EndPosition - StartPosition;

            float dot = Vector2.Dot(v1, v2);
            float det = v1.X * v2.Y - v1.Y * v2.X;

            double angle = Math.Atan2(det, dot);
            return signed ? angle : Math.Abs(angle);
        }

        public double NormalizedAngleVector()
        {
            Vector2 v = EndPosition - StartPosition;

            return Math.Atan2(Math.Abs(v.Y), Math.Abs(v.X));
        }
    }
}
