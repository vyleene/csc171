using System.Collections.Generic;

namespace Kinfield.AI.Utility;

public static class UtilitySelector
{
    // Non-positive and non-finite scores are ineligible. Equal scores favor the first option.
    public static TDecision Select<TContext, TDecision>(
        TContext context,
        IReadOnlyList<UtilityOption<TContext, TDecision>> options,
        TDecision fallback)
    {
        var bestDecision = fallback;
        var bestScore = 0.0;

        foreach (var option in options)
        {
            var score = option.Score(context);
            if (!double.IsFinite(score) || score <= bestScore)
                continue;

            bestScore = score;
            bestDecision = option.Decision;
        }

        return bestDecision;
    }
}
