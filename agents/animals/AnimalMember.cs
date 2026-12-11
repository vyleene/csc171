namespace Kinfield.Simulation;

internal sealed record AnimalMember<TAgent>(TAgent Agent, bool IsFemale, bool BornInWorld);
