#nullable enable

using System;
using System.Collections.Generic;

namespace Kinfield.AI.Utility;

public static class UtilitySelector
{
    // Non-positive and non-finite scores are ineligible. Equal scores favor the first option
    // unless the caller supplies an explicit tie order.
    public static TDecision Select<TContext, TDecision>(TContext context,
        IReadOnlyList<UtilityOption<TContext, TDecision>> options, TDecision fallback)
    {
        int best = FindBest(context, options, static (input, option) => option.Score(input), null);
        return best < 0 ? fallback : options[best].Decision;
    }

    public static TOption SelectBest<TOption>(IReadOnlyList<TOption> options, Func<TOption, double> scoreOf,
        TOption fallback, Comparison<TOption>? tieOrder = null)
    {
        int best = FindBest(scoreOf, options, static (score, option) => score(option), tieOrder);
        return best < 0 ? fallback : options[best];
    }

    private static int FindBest<TContext, TOption>(TContext context, IReadOnlyList<TOption> options,
        Func<TContext, TOption, double> scoreOf, Comparison<TOption>? tieOrder)
    {
        int best = -1;
        double bestScore = 0;
        for (int index = 0; index < options.Count; index++)
        {
            var option = options[index];
            double score = scoreOf(context, option);
            if (!double.IsFinite(score) || score <= 0)
                continue;
            if (score > bestScore || (score == bestScore && tieOrder?.Invoke(option, options[best]) < 0))
            {
                best = index;
                bestScore = score;
            }
        }
        return best;
    }
}
