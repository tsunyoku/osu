// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Game.Rulesets.Difficulty.Preprocessing;
using osu.Game.Rulesets.Difficulty.Utils;
using osu.Game.Rulesets.Osu.Difficulty.Preprocessing;
using osu.Game.Rulesets.Osu.Difficulty.Utils;
using osu.Game.Rulesets.Osu.Objects;

namespace osu.Game.Rulesets.Osu.Difficulty.Evaluators.Aim
{
    public static class SnapAimEvaluator
    {
        /// <summary>
        /// Evaluates the difficulty of aiming the current object, based on:
        /// <list type="bullet">
        /// <item><description>cursor velocity to the current object,</description></item>
        /// <item><description>angle difficulty,</description></item>
        /// <item><description>sharp velocity increases,</description></item>
        /// <item><description>and slider difficulty.</description></item>
        /// </list>
        /// </summary>
        public static double EvaluateDifficultyOf(DifficultyHitObject current, Movement currentMovement)
        {
            var osuCurrObj = (OsuDifficultyHitObject)current;
            var osuLastObj = (OsuDifficultyHitObject?)current.Previous();

            if (current.BaseObject is Spinner || osuLastObj == null)
                return 0;

            var previousMovement = currentMovement.PreviousMovement!;
            var previousPreviousMovement = previousMovement.PreviousMovement;

            double currVelocity = currentMovement.Distance / currentMovement.Time;
            double prevVelocity = previousMovement.Distance / previousMovement.Time;

            double snapDifficulty = currVelocity; // Start difficulty with regular velocity.

            // Penalize angle repetition.
            snapDifficulty *= vectorAngleRepetition(currentMovement, previousMovement, previousPreviousMovement);
            snapDifficulty += calculateWideAngleBonus(osuCurrObj, osuLastObj, currentMovement, previousMovement, previousPreviousMovement);
            snapDifficulty += calculateVelocityChangeBonus(prevVelocity, currVelocity, currentMovement, previousMovement);

            if (!currentMovement.IsNested)
            {
                // Apply high circle size bonus
                snapDifficulty += osuCurrObj.SmallCircleBonus * 2.3;
            }

            snapDifficulty *= highBpmBonus(osuCurrObj.AdjustedDeltaTime);

            return snapDifficulty;
        }

        private static double calculateWideAngleBonus(DifficultyHitObject currentObj, DifficultyHitObject previousObj, Movement current, Movement previous, Movement? previousPrevious)
        {
            const double wide_angle_multiplier = 2.1;

            if (previousPrevious == null)
                return 0;

            double currAngle = current.Angle(previous);
            double prevAngle = previous.Angle(previousPrevious);

            double wideAngleBonus = AngleUtils.CalculateWideness(currAngle);

            // Penalize angle repetition. It is important to do it _before_ multiplying by velocity because we compare raw wideness here
            wideAngleBonus *= 0.25 + 0.75 * (1 - Math.Min(wideAngleBonus, DiffUtils.Pow(AngleUtils.CalculateWideness(prevAngle), 3)));

            // Rescaling velocity for the wide angle bonus
            const double wide_angle_time_scale = 1.2;

            double currRescaledVelocity = current.Distance / DiffUtils.Pow(current.Time, wide_angle_time_scale);
            double prevRescaledVelocity = previous.Distance / DiffUtils.Pow(previous.Time, wide_angle_time_scale);

            wideAngleBonus *= Math.Min(currRescaledVelocity, prevRescaledVelocity);

            var osuLast2Obj = (OsuDifficultyHitObject?)currentObj.Previous(2);

            if (osuLast2Obj != null)
            {
                // If objects just go back and forth through a middle point - don't give as much wide bonus
                // Use Previous(2) and Previous(0) because angles calculation is done prevprev-prev-curr, so any object's angle's center point is always the previous object
                var lastBaseObject = (OsuHitObject)previousObj.BaseObject;
                var last2BaseObject = (OsuHitObject)osuLast2Obj.BaseObject;

                float scalingFactor = OsuDifficultyHitObject.NORMALISED_RADIUS / (float)lastBaseObject.Radius;
                float distance = (last2BaseObject.StackedPosition - lastBaseObject.StackedPosition).Length * scalingFactor;

                if (distance < OsuDifficultyHitObject.NORMALISED_RADIUS)
                {
                    const double wide_angle_object_repetition_nerf = 0.55;

                    wideAngleBonus *= 1 - wide_angle_object_repetition_nerf
                        * DiffUtils.Smootherstep(distance, OsuDifficultyHitObject.NORMALISED_RADIUS, 0)
                        * DiffUtils.ReverseLerp(current.Distance, OsuDifficultyHitObject.NORMALISED_RADIUS, OsuDifficultyHitObject.NORMALISED_DIAMETER * 1.5);
                }
            }

            return wideAngleBonus * wide_angle_multiplier;
        }

        private static double calculateVelocityChangeBonus(double prevVelocity, double currVelocity, Movement current, Movement previous)
        {
            const double velocity_change_multiplier = 0.8;

            if (Math.Max(prevVelocity, currVelocity) == 0)
                return 0;

            // cap velocity to at least 1 radius distance to only award snap patterns
            currVelocity = Math.Max(currVelocity, OsuDifficultyHitObject.NORMALISED_DIAMETER / current.Time);
            prevVelocity = Math.Max(prevVelocity, OsuDifficultyHitObject.NORMALISED_DIAMETER / previous.Time);

            // Scale with ratio of difference compared to 0.5 * max dist.
            double distRatio = DiffUtils.Smoothstep(Math.Abs(prevVelocity - currVelocity) / Math.Max(prevVelocity, currVelocity), 0, 1);

            // Reward for % distance up to 125 / strainTime for overlaps where velocity is still changing.
            double overlapVelocityBuff = Math.Min(OsuDifficultyHitObject.NORMALISED_DIAMETER * 1.25 / Math.Min(current.Time, previous.Time), Math.Abs(prevVelocity - currVelocity));

            double velocityChangeBonus = overlapVelocityBuff * distRatio;

            // Penalize for rhythm changes.
            velocityChangeBonus *= DiffUtils.Pow(Math.Min(current.Time, previous.Time) / Math.Max(current.Time, previous.Time), 3);

            return velocityChangeBonus * velocity_change_multiplier;
        }

        private static double vectorAngleRepetition(Movement current, Movement previous, Movement? previousPrevious)
        {
            // TODO
            //if (previous.BaseObject is Spinner ||
                //previous.Previous()?.BaseObject is Spinner)
                //return 1;

            if (previousPrevious == null)
                return 1;

            const double note_limit = 6;
            const double maximum_repetition_nerf = 0.18;
            const double maximum_vector_influence = 0.5;

            double constantAngleCount = 0;

            var loopMovement = current;

            for (int index = 0; index < note_limit; index++)
            {
                loopMovement = loopMovement.PreviousMovement;

                if (loopMovement == null)
                    break;

                // TODO
                //if (prevObj.BaseObject is Spinner)
                    //break;

                // Only consider vectors in the same jump section, stopping to change rhythm ruins momentum
                if (Math.Max(current.Time, loopMovement.Time) > 1.1 * Math.Min(current.Time, loopMovement.Time))
                    break;

                if (loopMovement.PreviousMovement == null)
                    continue;

                double angleDifference = Math.Abs(current.NormalizedAngleVector() - loopMovement.NormalizedAngleVector());

                // Refer to this desmos for tuning, constants need to be precise so that values stay within the range of 0 and 1.
                // https://www.desmos.com/calculator/a8jesv5sv2
                constantAngleCount += Math.Cos(8 * Math.Min(double.DegreesToRadians(11.25), angleDifference));
            }

            double vectorRepetition = DiffUtils.Pow(Math.Min(0.5 / constantAngleCount, 1), 2);

            double stackFactor = DiffUtils.Smootherstep(current.Distance, 0, OsuDifficultyHitObject.NORMALISED_DIAMETER);

            double currAngle = current.Angle(previous);
            double lastAngle = previous.Angle(previousPrevious);

            double angleDifferenceAdjusted = Math.Cos(2 * Math.Min(double.DegreesToRadians(45), Math.Abs(currAngle - lastAngle) * stackFactor));

            double baseNerf = 1 - maximum_repetition_nerf * DiffUtils.ReverseLerp(lastAngle, double.DegreesToRadians(180), double.DegreesToRadians(0)) * angleDifferenceAdjusted;

            return DiffUtils.Pow(baseNerf + (1 - baseNerf) * vectorRepetition * maximum_vector_influence * stackFactor, 2);
        }

        private static double highBpmBonus(double ms) => 1 / (1 - DiffUtils.Pow(0.03, DiffUtils.Pow(ms / 1000, 0.6)));
    }
}
