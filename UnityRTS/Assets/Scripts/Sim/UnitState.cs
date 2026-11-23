namespace Zvezda
{
    /// <summary>What a unit is doing (replicated as an int). Pure so that the bot logic can read it without Unity.</summary>
    public enum UnitState { Idle = 0, Moving = 1, Attacking = 2, Gathering = 3, Returning = 4, Building = 5 }
}
