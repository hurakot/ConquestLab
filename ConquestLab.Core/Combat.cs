using System.Diagnostics;

namespace ConquestLab.Core;

public sealed record Question(string Text, int Answer);

public static class MathTasks
{
    public static List<Question> Generate(int level, int count, Random random)
    {
        _ = Rules.MaxHp(level);
        var list = new List<Question>();
        for (int i = 0; i < count; i++)
        {
            int operation = random.Next(level switch { 1 or 2 => 2, 3 => 3, _ => 4 });
            int low = level switch { 1 => 10, 2 or 3 => 100, _ => 1000 };
            int a, b;
            if (operation == 0 || operation == 1)
            {
                a = random.Next(low, 10 * low); b = random.Next(low, 10 * low);
                list.Add(operation == 0 ? new($"{a} + {b}", a + b) : new($"{a} − {b}", a - b));
            }
            else if (operation == 2)
            {
                a = random.Next(10, 100); b = random.Next(10, 100);
                list.Add(new($"{a} × {b}", a * b));
            }
            else
            {
                b = random.Next(10, 100);
                int quotient = random.Next((1000 + b - 1) / b, 9999 / b + 1);
                a = quotient * b;
                list.Add(new($"{a} ÷ {b}", quotient));
            }
        }
        return list;
    }
}

// Не зависит от GUI: та же сессия работает в консоли.
public sealed class AssaultSession
{
    readonly Stopwatch _clock = Stopwatch.StartNew();
    public Province Target { get; }
    public int InitialHp { get; }
    public List<Question> Questions { get; }
    public int Seconds { get; }
    public int Solved { get; private set; }
    public bool Closed { get; private set; }
    public int RemainingSeconds => Math.Max(0, Seconds - (int)_clock.Elapsed.TotalSeconds);
    public bool Expired => _clock.Elapsed.TotalSeconds >= Seconds;
    public bool Won => Solved == Questions.Count;
    internal AssaultSession(Province target, int seconds, Random rng)
    {
        Target = target; InitialHp = target.Hp; Seconds = seconds;
        Questions = MathTasks.Generate(target.Level, InitialHp, rng);
    }
    internal bool Answer(string value)
    {
        if (Closed || Expired || Won) return false;
        if (!int.TryParse(value, out int n) || n != Questions[Solved].Answer) return false;
        Solved++;
        Target.Hp--;
        return true;
    }
    internal void Close() { Closed = true; _clock.Stop(); }
}

public interface IAttackPolicy
{
    Province Choose(IReadOnlyList<Province> targets, GameDocument d, Random random);
}

public sealed class WeightedAttackPolicy : IAttackPolicy
{
    public Province Choose(IReadOnlyList<Province> targets, GameDocument d, Random random)
    {
        if (targets.Count == 0) throw new ArgumentException("Нет целей.");
        double Weight(Province p) => 1 + d.Balance.WoundedWeight * (1 - (double)p.Hp / p.MaxHp)
            + (d.Factions.Any(f => f.CapitalId == p.Id) ? d.Balance.CapitalWeight : 0);
        double draw = random.NextDouble() * targets.Sum(Weight);
        foreach (var p in targets)
        {
            draw -= Weight(p);
            if (draw < 0) return p;
        }
        return targets[^1];
    }
}