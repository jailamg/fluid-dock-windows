namespace FluidDock;

/// <summary>A value on a spring. Bounce 0 stops softly; towards 1 it swings longer.</summary>
public struct Sprung(double value)
{
    public double Value = value, Speed, Target = value;

    public void Step(double seconds, double stiffness, double bounce)
    {
        var damping = 2 * Math.Sqrt(stiffness) * (1 - 0.62 * bounce);
        Speed += ((Target - Value) * stiffness - Speed * damping) * seconds;
        Value += Speed * seconds;
    }

    /// <param name="fine">The difference nobody can see: about 0.05 for pixels, 0.001 for a share.</param>
    public readonly bool Resting(double fine) => Math.Abs(Target - Value) < fine && Math.Abs(Speed) < fine * 20;

    public void Settle() => (Value, Speed) = (Target, 0);
}

/// <summary>
/// The upper edge of the dock as the surface of water: a row of points that pull on each other, so a push in one
/// place runs along the edge as a wave and dies out.
/// </summary>
public sealed class Water
{
    public const int Count = 65;
    private readonly double[] _height = new double[Count], _speed = new double[Count], _target = new double[Count];

    public double this[int i] => _height[i];

    /// <summary>The surface reaches up around one place, as it does towards the mouse. Places run from 0 to 1.</summary>
    public void Reach(double place, double width, double height)
    {
        for (var i = 1; i < Count - 1; i++)
        {
            var away = ((double)i / (Count - 1) - place) / width;
            _target[i] = height * Math.Exp(-away * away) * Ends(i);
        }
    }

    /// <summary>A push at one place; positive goes up.</summary>
    public void Push(double place, double width, double speed)
    {
        for (var i = 1; i < Count - 1; i++)
        {
            var away = ((double)i / (Count - 1) - place) / width;
            _speed[i] += speed * Math.Exp(-away * away) * Ends(i);
        }
    }

    /// <summary>The water is held at both ends.</summary>
    private static double Ends(int i) => Math.Min(1, Math.Min(i, Count - 1 - i) / 6.0);

    public void Step(double seconds)
    {
        const double pull = 9000, back = 130, damping = 7;
        for (var i = 1; i < Count - 1; i++)
            _speed[i] += (pull * (_height[i - 1] + _height[i + 1] - 2 * _height[i]) + back * (_target[i] - _height[i]) - damping * _speed[i]) * seconds;
        for (var i = 1; i < Count - 1; i++) _height[i] += _speed[i] * seconds;
    }

    public bool Resting
    {
        get
        {
            // Neighbours pull too, so rest is where nothing moves, not where the target is.
            for (var i = 1; i < Count - 1; i++) if (Math.Abs(_speed[i]) > 0.7) return false;
            return true;
        }
    }

    public void Settle()
    {
        Array.Copy(_target, _height, Count);
        Array.Clear(_speed);
    }
}
