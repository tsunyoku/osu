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
    public static class AgilityEvaluator
    {
        /// <summary>
        /// Evaluates the difficulty of fast aiming
        /// </summary>
        public static double EvaluateDifficultyOf(DifficultyHitObject current, Movement currentMovement)
        {
            const double previous_delta_influence = 0.5;

            if (current.BaseObject is Spinner)
                return 0;

            var osuCurrObj = (OsuDifficultyHitObject)current;
            var previousMovement = currentMovement.PreviousMovement;
            var previousPreviousMovement = previousMovement?.PreviousMovement;

            // Assume that the player always uses at least the full great hitwindow for the movement
            double currentDelta = Math.Max(currentMovement.Time, osuCurrObj.HitWindowGreat);

            // For objects that are stacked we want to reduce the agility difficulty slightly by combining delta times of both objects together
            // Because we can assume that they likely would be done in one movement.
            double previousDelta = 0;

            if (previousMovement != null)
            {
                previousDelta = previousMovement.Time *
                                DiffUtils.ReverseLerp(previousMovement.Distance, OsuDifficultyHitObject.NORMALISED_RADIUS, 0);
            }

            double combinedDelta = currentDelta + previousDelta * previous_delta_influence;

            double angleSwitchingBonus = calculateAngleSwitchingBonus(currentMovement, previousMovement, previousPreviousMovement);

            double agilityDifficulty = (1 + angleSwitchingBonus) * 20_000_000 / DiffUtils.Pow(combinedDelta, 3.3);

            if (!currentMovement.IsNested)
                agilityDifficulty += osuCurrObj.SmallCircleBonus * 5.0;

            return agilityDifficulty;
        }

        private static double calculateAngleSwitchingBonus(Movement currentMovement, Movement? previousMovement, Movement? previousPreviousMovement)
        {
            const double angle_switching_bonus = 0.8;

            if (previousMovement == null || previousPreviousMovement == null)
                return 0;

            double currAngle = currentMovement.Angle(previousMovement);
            double prevAngle = previousMovement.Angle(previousPreviousMovement);

            double acutenessDifference = 1 - Math.Min(AngleUtils.CalculateAcuteness(currAngle), DiffUtils.Pow(AngleUtils.CalculateAcuteness(prevAngle), 3));

            double rhythmDifferencePenalty = DiffUtils.Pow(Math.Min(currentMovement.Time, previousMovement.Time) / Math.Max(currentMovement.Time, previousMovement.Time),
                3);

            return acutenessDifference *
                   rhythmDifferencePenalty *
                   DiffUtils.ReverseLerp(previousMovement.Distance, OsuDifficultyHitObject.NORMALISED_RADIUS, OsuDifficultyHitObject.NORMALISED_DIAMETER) *
                   angle_switching_bonus;
        }
    }
}
