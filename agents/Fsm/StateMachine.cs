namespace Kinfield.AI.Fsm;

public sealed class StateMachine<TContext>
{
    private readonly TContext _context;

    public IState<TContext> Current { get; private set; }

    public StateMachine(TContext context, IState<TContext> initialState)
    {
        _context = context;
        Current = initialState;
        Current.Enter(_context);
    }

    public void TransitionTo(IState<TContext> next)
    {
        if (ReferenceEquals(Current, next))
            return;

        Current.Exit(_context);
        Current = next;
        Current.Enter(_context);
    }

    public void Tick(double delta) => Current.Tick(_context, delta);
}
