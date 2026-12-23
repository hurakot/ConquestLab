namespace ConquestLab.Core;

public readonly record struct CleanupSummary(int GapCells, int RemainingCells)
{
    public int FreeCells => GapCells + RemainingCells;
}

public readonly record struct FreeAreaSummary(int ReachableCells, int IsolatedCells, int IsolatedRegions)
{
    public int FreeCells => ReachableCells + IsolatedCells;
}

public static class MapCleanup
{
    // Радиус в клетках рабочей маски, а не в пикселях картинки.
    public const int GapRadius = 3;

    sealed record Plan(int[] Owners, List<int> Remaining, int GapCount);

    static Plan BuildPlan(MapData m)
    {
        // Допустимо, что часть области ещё не разбита.
        MapEditor.Validate(m, complete: false);
        int n = m.Cells.Length;
        var depth = new int[n];
        var queue = new Queue<int>();

        // 1. Расстояние от края каждой свободной зоны.
        for (int i = 0; i < n; i++)
        {
            if (m.Cells[i] != -1) continue;
            int x = i % m.Width, y = i / m.Width;
            if (x == 0 || y == 0 || x == m.Width - 1 || y == m.Height - 1 ||
                MapEditor.AdjacentCells(m, i).Any(j => m.Cells[j] != -1))
            {
                depth[i] = 1;
                queue.Enqueue(i);
            }
        }
        while (queue.TryDequeue(out int cell))
        {
            foreach (int j in MapEditor.AdjacentCells(m, cell))
            {
                if (m.Cells[j] != -1 || depth[j] != 0) continue;
                depth[j] = depth[cell] + 1;
                queue.Enqueue(j);
            }
        }

        // 2. Широкая часть: внутреннее ядро + восстановление радиуса.
        // wideDistance == -1 означает, что ядро досюда не дошло.
        var wideDistance = new int[n];
        Array.Fill(wideDistance, -1);
        for (int i = 0; i < n; i++)
        {
            if (m.Cells[i] == -1 && depth[i] > GapRadius)
            {
                wideDistance[i] = 0;
                queue.Enqueue(i);
            }
        }
        while (queue.TryDequeue(out int wideCell))
        {
            if (wideDistance[wideCell] >= GapRadius) continue;
            foreach (int j in MapEditor.AdjacentCells(m, wideCell))
            {
                if (m.Cells[j] != -1 || wideDistance[j] >= 0) continue;
                wideDistance[j] = wideDistance[wideCell] + 1;
                queue.Enqueue(j);
            }
        }

        // 3. Кандидаты на зазоры: узкая часть, доступная от существующих
        // провинций по четырём сторонам, без прохода через широкую часть.
        var owners = new int[n];
        var seeds = new List<int>();
        for (int i = 0; i < n; i++)
        {
            if (m.Cells[i] != -1 || wideDistance[i] >= 0) continue;
            int owner = MapEditor.AdjacentCells(m, i)
                .Select(j => m.Cells[j]).Where(id => id > 0)
                .DefaultIfEmpty(0).Min();
            if (owner == 0) continue;
            owners[i] = owner;
            seeds.Add(i);
        }

        // При равном расстоянии выигрывает меньший ID.
        // Все источники в очереди ДО начала расширения.
        foreach (int seed in seeds.OrderBy(i => owners[i]).ThenBy(i => i))
            queue.Enqueue(seed);
        while (queue.TryDequeue(out int gapCell))
        {
            foreach (int j in MapEditor.AdjacentCells(m, gapCell))
            {
                if (m.Cells[j] != -1 || wideDistance[j] >= 0 || owners[j] != 0)
                    continue;
                owners[j] = owners[gapCell];
                queue.Enqueue(j);
            }
        }

        var remaining = new List<int>();
        int gaps = 0;
        for (int i = 0; i < n; i++)
        {
            if (m.Cells[i] != -1) continue;
            if (owners[i] > 0) gaps++;
            else remaining.Add(i);
        }
        return new Plan(owners, remaining, gaps);
    }

    // Анализ не меняет документ.
    public static CleanupSummary Analyze(MapData m)
    {
        var plan = BuildPlan(m);
        return new CleanupSummary(plan.GapCount, plan.Remaining.Count);
    }

    public static int ExpandGaps(MapData m)
    {
        var plan = BuildPlan(m);
        for (int i = 0; i < plan.Owners.Length; i++)
            if (m.Cells[i] == -1 && plan.Owners[i] > 0) m.Cells[i] = plan.Owners[i];
        return plan.GapCount;
    }

    sealed record FullPlan(int[] Owners, FreeAreaSummary Summary);

    static FullPlan BuildFullPlan(MapData m)
    {
        MapEditor.Validate(m, complete: false);
        var owners = new int[m.Cells.Length];
        var seeds = new List<int>();
        for (int i = 0; i < m.Cells.Length; i++)
        {
            if (m.Cells[i] != -1) continue;
            int owner = MapEditor.AdjacentCells(m, i).Select(j => m.Cells[j])
                .Where(id => id > 0).DefaultIfEmpty(0).Min();
            if (owner == 0) continue;
            owners[i] = owner;
            seeds.Add(i);
        }

        // Все источники запускаются одновременно, меньший ID первым на каждом расстоянии.
        var queue = new Queue<int>(seeds.OrderBy(i => owners[i]).ThenBy(i => i));
        while (queue.TryDequeue(out int cell))
            foreach (int j in MapEditor.AdjacentCells(m, cell))
            {
                if (m.Cells[j] != -1 || owners[j] != 0) continue;
                owners[j] = owners[cell];
                queue.Enqueue(j);
            }

        int reachable = 0, isolated = 0, regions = 0;
        var visited = new bool[m.Cells.Length];
        for (int i = 0; i < m.Cells.Length; i++)
        {
            if (m.Cells[i] != -1) continue;
            if (owners[i] > 0) { reachable++; continue; }
            isolated++;
            if (visited[i]) continue;
            regions++; visited[i] = true; queue.Enqueue(i);
            while (queue.TryDequeue(out int cell))
                foreach (int j in MapEditor.AdjacentCells(m, cell))
                    if (m.Cells[j] == -1 && owners[j] == 0 && !visited[j])
                    {
                        visited[j] = true;
                        queue.Enqueue(j);
                    }
        }
        return new FullPlan(owners, new FreeAreaSummary(reachable, isolated, regions));
    }

    // Без ограничения толщины; анализ не изменяет карту.
    public static FreeAreaSummary AnalyzeFreeArea(MapData m) => BuildFullPlan(m).Summary;

    public static FreeAreaSummary FillFreeArea(MapData m)
    {
        var plan = BuildFullPlan(m);
        for (int i = 0; i < plan.Owners.Length; i++)
            if (m.Cells[i] == -1 && plan.Owners[i] > 0) m.Cells[i] = plan.Owners[i];
        return plan.Summary;
    }

    public static int RemoveRemaining(MapData m)
    {
        var plan = BuildPlan(m);
        foreach (int i in plan.Remaining) m.Cells[i] = 0;
        return plan.Remaining.Count;
    }

    public static (int Cells, int Provinces) BlockRemaining(
        MapData m, string color = "#383838")
    {
        if (color == null || !ScenarioEditor.ValidColor(color))
            throw new ArgumentException("Цвет должен иметь формат #RRGGBB.");
        var plan = BuildPlan(m);
        if (plan.Remaining.Count == 0) return (0, 0);

        // Каждый связный кусок получает собственный ID.
        // Создаём план полностью до изменения m.
        var unseen = plan.Remaining.ToHashSet();
        var additions = new List<(Province Province, List<int> Cells)>();
        int lastId = m.Provinces.Count == 0 ? 0 : m.Provinces.Max(p => p.Id);
        var queue = new Queue<int>();
        foreach (int first in plan.Remaining)
        {
            if (!unseen.Remove(first)) continue;
            var cells = new List<int>();
            queue.Enqueue(first);
            while (queue.TryDequeue(out int componentCell))
            {
                cells.Add(componentCell);
                foreach (int j in MapEditor.AdjacentCells(m, componentCell))
                    if (unseen.Remove(j)) queue.Enqueue(j);
            }
            lastId = checked(lastId + 1);
            additions.Add((new Province
            {
                Id = lastId, Name = $"Недоступная область {lastId}",
                OwnerId = null, Blocked = true, BlockedColor = color,
                Level = 1, Hp = Rules.MaxHp(1)
            }, cells));
        }
        foreach (var item in additions)
        {
            m.Provinces.Add(item.Province);
            foreach (int i in item.Cells) m.Cells[i] = item.Province.Id;
        }
        return (plan.Remaining.Count, additions.Count);
    }

    // Приоритет подсказок при переходе к сценарию.
    public static string? NextStepHint(MapData m)
    {
        var summary = AnalyzeFreeArea(m);
        if (summary.ReachableCells > 0)
            return $"Осталось свободных ячеек: {summary.FreeCells}. " +
                "Нажмите «Заполнить всю свободную область» (полное автоматическое расширение). " +
                "Для обработки только узких участков используйте «Заполнить узкие зазоры». " +
                "Свободные клетки подсвечены жёлтым.";
        if (!m.Provinces.Any(p => !p.Blocked))
            return "Создайте хотя бы одну доступную провинцию.";
        if (summary.IsolatedCells > 0)
            return $"Осталось изолированных свободных ячеек: {summary.IsolatedCells}; участков: {summary.IsolatedRegions}. " +
                "Создайте в них провинции, сделайте остаток недоступным или удалите его. Свободные клетки подсвечены жёлтым.";
        return null;
    }
}
