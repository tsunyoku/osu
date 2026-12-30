// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Game.Rulesets.Difficulty.Preprocessing;
using osu.Game.Rulesets.Difficulty.Utils;
using osu.Game.Rulesets.Osu.Difficulty.Preprocessing;
using osu.Game.Rulesets.Osu.Difficulty.Utils;
using osu.Game.Rulesets.Osu.Objects;
using osuTK;

namespace osu.Game.Rulesets.Osu.Difficulty.Evaluators.Aim
{
    public static class FlowAimEvaluator
    {
        /// <summary>
        /// Evaluates difficulty of "flow aim" - aiming pattern where player doesn't stop their cursor on every object and instead "flows" through them.
        /// </summary>
        public static double EvaluateDifficultyOf(DifficultyHitObject current, Movement currentMovement)
        {
            var osuCurrObj = (OsuDifficultyHitObject)current;

            var nextMovement = currentMovement.NextMovement;
            var lastMovement = currentMovement.PreviousMovement;
            var lastLastMovement = lastMovement?.PreviousMovement;

            if (current.BaseObject is Spinner || lastMovement == null || lastLastMovement == null)
                return 0;

            double currVelocity = currentMovement.Distance / currentMovement.Time;
            double prevVelocity = lastMovement.Distance / lastMovement.Time;

            double flowDifficulty = currVelocity;

            if (!currentMovement.IsNested && !lastMovement.IsNested)
            {
                flowDifficulty *= calculateRhythmChangeBonus(currentMovement, lastMovement);
                flowDifficulty *= calculateAngularVelocityBonus(currentMovement, lastMovement, lastLastMovement);

                flowDifficulty += calculateAcuteAngleBonus(
                    currentMovement,
                    lastMovement,
                    lastLastMovement,
                    nextMovement,
                    currVelocity,
                    prevVelocity);

                flowDifficulty += calculateVelocityChangeBonus(
                    currentMovement,
                    lastMovement,
                    currVelocity,
                    prevVelocity,
                    calculateOverlapWeight(currentMovement, lastMovement, lastLastMovement));

                // Final velocity is being raised to a power because flow difficulty scales harder with both high distance and time, and we want to account for that
                flowDifficulty = DiffUtils.Pow(flowDifficulty, 1.32);

                flowDifficulty += osuCurrObj.SmallCircleBonus;
            }

            // Reduce difficulty for low spacing since spacing below radius is always to be flowed
            return flowDifficulty * DiffUtils.Smootherstep(currentMovement.Distance, 0, OsuDifficultyHitObject.NORMALISED_RADIUS);
        }

        private static double calculateRhythmChangeBonus(Movement current, Movement last)
        {
            const double maximum_rhythm_change_bonus = 0.1;

            double bonus = DiffUtils.Pow(
                (Math.Max(current.Time, last.Time) - Math.Min(current.Time, last.Time)) / 50,
                4);

            return 1 + Math.Min(maximum_rhythm_change_bonus, bonus);
        }

        /// <summary>
        /// Scales flow difficulty by angular velocity.
        /// This nerfs consistent angles whilst buffing "erratic" flow.
        /// </summary>
        private static double calculateAngularVelocityBonus(Movement current, Movement last, Movement lastLast)
        {
            double currAngle = current.Angle(last);
            double lastAngle = last.Angle(lastLast);

            double angleDifference = Math.Abs(currAngle - lastAngle);
            double angleDifferenceAdjusted = Math.Sin(angleDifference / 2) * 180.0;
            double angularVelocity = angleDifferenceAdjusted / (current.Time * 0.1);

            return 0.75 + 0.3 * Math.Log10(1 + angularVelocity / 2.0);
        }

        private static double calculateAcuteAngleBonus(
            Movement current,
            Movement last,
            Movement lastLast,
            Movement? next,
            double currVelocity,
            double prevVelocity)
        {
            const double acute_angle_multiplier = 0.78;

            if (next == null)
                return 0;

            double nextAngle = next.Angle(current);
            double currAngle = current.Angle(last);

            double nextVelocity = next.Distance / next.Time;

            double currAcuteness = AngleUtils.CalculateAcuteness(currAngle);
            double nextAcuteness = AngleUtils.CalculateAcuteness(nextAngle);

            double acuteness;
            double overlapWeight;
            double velocity;

            // We want to evaluate flow turns at the center point of the actual turn, but curr.Angle is a prev2-prev-curr angle.
            // The issue with changing that to prev-curr-next is that we might evaluate the second note of a flow pattern as snap if prev is acute.
            // With min(curr,next) the evaluation (assuming acute affects snap/flow probability enough) behaves roughly like this:
            //
            //    flow (prev-curr-next and prev2-prev-curr evaluates as wide)
            //     🡓🡓
            //     ooo 🡐 flow (prev2-prev-curr evaluates as wide)
            //      /
            //   ooo 🡐 snap (prev2-prev-curr evaluates as acute)
            //   🡑🡑
            //  flow (prev-curr-next evaluates as wide)
            //
            //
            //  flow (prev-curr-next and prev2-prev-curr evaluates as wide)
            //   🡓🡓
            //   ooo 🡐 flow (prev-curr-next and prev2-prev-curr evaluates as wide)
            //      \
            //     ooo 🡐 snap (prev-curr-next evaluates as acute as the center point of the turn)
            //     🡑🡑
            //    flow (prev-curr-next evaluates as wide)
            //
            // In both examples the first object in a flow pattern is evaluated as acute (likely snap) and the rest are wide (likely flow).
            if (currAcuteness < nextAcuteness)
            {
                acuteness = currAcuteness;
                overlapWeight = calculateOverlapWeight(current, last, lastLast);
                velocity = Math.Min(prevVelocity, currVelocity);
            }
            else
            {
                acuteness = nextAcuteness;
                overlapWeight = calculateOverlapWeight(next, current, last);
                velocity = Math.Min(nextVelocity, currVelocity);
            }

            return velocity * acuteness * overlapWeight * acute_angle_multiplier;
        }

        private static double calculateVelocityChangeBonus(
            Movement current,
            Movement previous,
            double currVelocity,
            double prevVelocity,
            double overlappedNotesWeight)
        {
            const double velocity_change_multiplier = 2.0;

            if (Math.Max(prevVelocity, currVelocity) == 0)
                return 0;

            const double velocity_distance_cap = OsuDifficultyHitObject.NORMALISED_DIAMETER * 1.1;

            currVelocity = Math.Min(currVelocity, velocity_distance_cap / current.Time);
            prevVelocity = Math.Min(prevVelocity, velocity_distance_cap / previous.Time);

            // Scale with ratio of difference compared to 0.5 * max dist.
            double distRatio = DiffUtils.Smoothstep(Math.Abs(prevVelocity - currVelocity) / Math.Max(prevVelocity, currVelocity), 0, 1);

            double velocityChangeBonus = Math.Abs(prevVelocity - currVelocity) * distRatio;

            velocityChangeBonus *= DiffUtils.Pow(Math.Min(current.Time, previous.Time) / Math.Max(current.Time, previous.Time), 3);

            return velocityChangeBonus *
                   overlappedNotesWeight *
                   velocity_change_multiplier;
        }

        private static double calculateOverlapWeight(Movement current, Movement previous, Movement lastLast)
        {
            double o1 = calculateOverlapFactor(current, previous);
            double o2 = calculateOverlapFactor(current, lastLast);
            double o3 = calculateOverlapFactor(previous, lastLast);

            return 1 - DiffUtils.Pow((o1 + o2 + o3) / 3, 2);
        }

        private static double calculateOverlapFactor(Movement first, Movement second)
        {
            double objectRadius = first.StartRadius;

            double distance = Vector2.Distance(first.StartPosition, second.StartPosition);
            return Math.Clamp(1 - DiffUtils.Pow(Math.Max(distance - objectRadius, 0) / objectRadius, 2), 0, 1);
        }
    }
}
