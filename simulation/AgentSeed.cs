namespace Kinfield.Simulation;

public enum AgentKind
{
    Animal,
    Human,
}

public readonly record struct AgentSeed(AgentKind Kind, double Energy);
