using System;

namespace Kinfield.AI.Utility;

public sealed record UtilityOption<TContext, TDecision>(
    TDecision Decision,
    Func<TContext, double> Score);
