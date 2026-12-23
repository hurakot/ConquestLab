namespace ConquestLab.Core;

public static class MapEditor
{
    public const int ManualMin = 40;
    public const int AutoMin = 120;
    public const int AutoMax = 6000;

    // Четыре соседа по стороне (не по диагонали).
    public static IEnumerable<int> AdjacentCells(MapData m, int i)
    {
        int x = i % m.Width, y = i / m.Width;
        if (x > 0) yield return i - 1;
        if (x + 1 < m.Width) yield return i + 1;
        if (y > 0) yield return i - m.Width;
        if (y + 1 < m.Height) yield return i + m.Width;
    }

    public static bool Inside(IReadOnlyList<Cell> polygon, double x, double y)
    {
        bool inside = false;
        for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
        {
            var a = polygon[i]; var b = polygon[j];
            if ((a.Y > y) != (b.Y > y) &&
                x < (double)(b.X - a.X) * (y - a.Y) / (b.Y - a.Y) + a.X)
                inside = !inside;
        }
        return inside;
    }

    static List<int> Selection(MapData m, IReadOnlyList<Cell> polygon, int wanted)
    {
        if (polygon.Count < 3 || polygon.Distinct().Count() < 3)
            throw new ArgumentException("Нужны три различные точки.");
        if (polygon.Any(p => p.X < 0 || p.Y < 0 || p.X > m.Width || p.Y > m.Height))
            throw new ArgumentException("Точки должны быть на карте.");
        var indices = new List<int>();
        for (int i = 0; i < m.Cells.Length; i++)
            if (m.Cells[i] == wanted &&
                Inside(polygon, i % m.Width + .5, i / m.Width + .5))
                indices.Add(i);
        return indices;
    }

    public static bool Connected(MapData m, IEnumerable<int> indices)
    {
        var unseen = indices.ToHashSet();
        if (unseen.Count == 0) return false;
        var queue = new Queue<int>();
        int first = unseen.First(); unseen.Remove(first); queue.Enqueue(first);
        while (queue.TryDequeue(out int i))
            foreach (int n in AdjacentCells(m, i))
                if (unseen.Remove(n)) queue.Enqueue(n);
        return unseen.Count == 0;
    }

    public static void AddArea(MapData m, IReadOnlyList<Cell> polygon)
    {
        var selected = Selection(m, polygon, 0);
        if (selected.Count < ManualMin) throw new InvalidOperationException("Область слишком мала.");
        foreach (int i in selected) m.Cells[i] = -1;
    }

    public static int RemoveArea(MapData m, IReadOnlyList<Cell> polygon)
    {
        var selected = Selection(m, polygon, -1);
        foreach (int i in selected) m.Cells[i] = 0;
        return selected.Count;
    }

    static Province NewProvince(MapData m)
    {
        int id = m.Provinces.Count == 0 ? 1 : m.Provinces.Max(p => p.Id) + 1;
        var p = new Province { Id = id, Name = $"Провинция {id}" };
        m.Provinces.Add(p);
        return p;
    }

    public static Province AddProvince(MapData m, IReadOnlyList<Cell> polygon)
    {
        var selected = Selection(m, polygon, -1);
        if (selected.Count < ManualMin || !Connected(m, selected))
            throw new InvalidOperationException("Провинция мала либо распадается на части.");
        var p = NewProvince(m);
        foreach (int i in selected) m.Cells[i] = p.Id;
        return p;
    }

    public static void DeleteProvince(MapData m, int id)
    {
        if (m.Provinces.RemoveAll(p => p.Id == id) == 0) return;
        for (int i = 0; i < m.Cells.Length; i++)
            if (m.Cells[i] == id) m.Cells[i] = -1;
    }

    // Вороной + релаксация Ллойда. Модель не меняется, пока не найден допустимый результат.
    public static void Generate(MapData m, int count, Random random)
    {
        var free = Enumerable.Range(0, m.Cells.Length).Where(i => m.Cells[i] == -1).ToArray();
        if (count is < 1 or > 200 || free.Length < count * AutoMin || free.Length > count * AutoMax)
            throw new ArgumentException($"Свободно {free.Length} ячеек. Нужны 1–200 провинций, площадь каждой {AutoMin}–{AutoMax}.");
        for (int attempt = 0; attempt < 5; attempt++)
        {
            var starts = free.OrderBy(_ => random.Next()).Take(count).ToArray();
            var cx = starts.Select(i => (double)(i % m.Width)).ToArray();
            var cy = starts.Select(i => (double)(i / m.Width)).ToArray();
            var groups = Enumerable.Range(0, count).Select(_ => new List<int>()).ToArray();
            for (int iteration = 0; iteration < 5; iteration++)
            {
                foreach (var group in groups) group.Clear();
                foreach (int i in free)
                {
                    int x = i % m.Width, y = i / m.Width, best = 0;
                    double bestDistance = double.PositiveInfinity;
                    for (int k = 0; k < count; k++)
                    {
                        double dx = x - cx[k], dy = y - cy[k];
                        double distance = dx * dx + dy * dy;
                        if (distance < bestDistance) { best = k; bestDistance = distance; }
                    }
                    groups[best].Add(i);
                }
                if (iteration == 4) break;
                for (int k = 0; k < count; k++)
                    if (groups[k].Count > 0)
                    {
                        cx[k] = groups[k].Average(i => (double)(i % m.Width));
                        cy[k] = groups[k].Average(i => (double)(i / m.Width));
                    }
            }
            if (groups.Any(g => g.Count < AutoMin || g.Count > AutoMax || !Connected(m, g)))
                continue;
            if (groups.Sum(g => g.Count) != free.Length || groups.SelectMany(g => g).Distinct().Count() != free.Length)
                throw new InvalidOperationException("Ошибка авторазбиения: не все свободные клетки распределены. Карта не изменена.");
            foreach (var group in groups)
            {
                var p = NewProvince(m);
                foreach (int i in group) m.Cells[i] = p.Id;
            }
            return;
        }
        throw new InvalidOperationException("Не найдено корректное разбиение. Измените количество; сложные острова разделите вручную.");
    }

    public static Dictionary<int, HashSet<int>> Graph(MapData m)
    {
        var graph = m.Provinces.ToDictionary(p => p.Id, _ => new HashSet<int>());
        for (int i = 0; i < m.Cells.Length; i++)
        {
            int a = m.Cells[i];
            if (a <= 0) continue;
            foreach (int j in AdjacentCells(m, i))
            {
                int b = m.Cells[j];
                if (b > 0 && b != a) graph[a].Add(b);
            }
        }
        return graph;
    }

    public static void Validate(MapData m, bool complete)
    {
        if (m.Width is < 1 or > 320 || m.Height is < 1 or > 320 ||
            m.Cells.Length != m.Width * m.Height)
            throw new InvalidDataException("Некорректная маска карты.");
        if (m.Provinces.Any(p => p.Id <= 0) ||
            m.Provinces.Select(p => p.Id).Distinct().Count() != m.Provinces.Count)
            throw new InvalidDataException("Некорректные ID провинций.");
        var known = m.Provinces.Select(p => p.Id).ToHashSet();
        if (m.Cells.Any(x => x < -1 || (x > 0 && !known.Contains(x))))
            throw new InvalidDataException("Некорректные метки маски.");
        var byId = m.Provinces.ToDictionary(p => p.Id);
        foreach (var group in m.Cells.Select((id, i) => (id, i)).Where(x => x.id > 0).GroupBy(x => x.id))
        {
            if ((!byId[group.Key].Blocked && group.Count() < ManualMin) || !Connected(m, group.Select(x => x.i)))
                throw new InvalidDataException($"Провинция {group.Key} мала или несвязна.");
            known.Remove(group.Key);
        }
        if (known.Count > 0) throw new InvalidDataException("Пустая провинция.");
        if (complete && (m.Cells.Contains(-1) || m.Provinces.All(p => p.Blocked)))
            throw new InvalidOperationException("Разделите всю игровую область и оставьте доступные провинции.");
    }
}
