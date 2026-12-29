namespace WinOrbit.Design;

/// <summary>
/// Whole notches of a mouse wheel. A touchpad and a wheel that spins freely send many small turns where a wheel with
/// notches sends one of 120, and each of them must not count as a step.
/// </summary>
internal struct WheelSteps
{
    private int _left;

    /// <summary>The steps this turn completes: above zero away from you, below zero towards you.</summary>
    internal int Take(int delta)
    {
        if (Math.Sign(delta) != Math.Sign(_left)) _left = 0;
        _left += delta;
        var steps = _left / 120;
        _left -= steps * 120;
        return steps;
    }
}
