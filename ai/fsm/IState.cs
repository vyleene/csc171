namespace Kinfield.AI.Fsm;

public interface IState<TContext>
{
    void Enter(TContext context);
    void Tick(TContext context, double delta);
    void Exit(TContext context);
}
