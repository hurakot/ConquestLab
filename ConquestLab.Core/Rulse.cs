namespace ConquestLab.Core;

public static class Rules
{
    public static int MaxHp(int level) => level switch
    {
        1 => 5, 2 => 7, 3 => 9, 4 => 12,
        _ => throw new ArgumentOutOfRangeException(nameof(level))
    };
    public static int CapturedHp(int level) => (MaxHp(level) + 1) / 2;
    public static int AttackPoints(int n) => n <= 0 ? 0 : Math.Max(1, n / 3);
    public static int AssaultSeconds(int n) =>
        60 * Math.Clamp(n, 0, 5) + 30 * Math.Clamp(n - 5, 0, 15) + 20 * Math.Max(n - 20, 0);
    public static int Damage(int owned, int total)
    {
        if (owned <= 0 || total <= 0) return 0;
        int percent = 100 * owned / total;
        // Прототип: округление вниз после всех операций, минимум 1 HP.
        return Math.Max(1, (int)(percent / 5.0 * Math.Max(1, total / 10.0)));
    }
}