using X5DsMapf.Shared.Dto.Simulation;

namespace X5DsMapf.Services.Simulation;

/// <summary>
/// Точные расстояния между клетками проходов (спец. simulation, 4.2): BFS по решётке —
/// на невзвешенной сетке он даёт длину кратчайшего пути, которую и проходит A* пикера.
/// Манхэттен в зале с комнатами, колоннами и дверями врёт на десятки процентов,
/// и оптимизатор, верящий ему, выбирает раскладку, которой в симуляции не сбываться.
/// Матрица строится один раз на топологию: позиции слотов при оптимизации не меняются,
/// меняются только SKU между ними
/// </summary>
public static class GridDistances
{
    /// <summary>Расстояние до недостижимой клетки (закрытая комната без двери)</summary>
    public const int Unreachable = 100_000;

    private static readonly (int Dx, int Dy)[] Neighbors = [(1, 0), (-1, 0), (0, 1), (0, -1)];

    /// <summary>
    /// Матрица кратчайших путей между <paramref name="cells"/>:
    /// <c>Between[i, j]</c> — путь из клетки <c>i</c> в клетку <c>j</c> в шагах
    /// </summary>
    public static int[,] Between(StoreGrid grid, IReadOnlyList<CellDto> cells)
    {
        var count = cells.Count;
        var result = new int[count, count];
        var dist = new int[grid.Width * grid.Height];

        for (var i = 0; i < count; i++)
        {
            Bfs(grid, cells[i], dist);
            for (var j = 0; j < count; j++)
            {
                var d = dist[grid.Index(cells[j].X, cells[j].Y)];
                result[i, j] = d >= 0 ? d : Unreachable;
            }
        }

        return result;
    }

    /// <summary>Индекс клетки в матрице или <c>-1</c>, если клетки среди данных нет</summary>
    public static int IndexOf(IReadOnlyList<CellDto> cells, CellDto cell)
    {
        for (var i = 0; i < cells.Count; i++)
        {
            if (cells[i].X == cell.X && cells[i].Y == cell.Y) return i;
        }

        return -1;
    }

    private static void Bfs(StoreGrid grid, CellDto source, int[] dist)
    {
        Array.Fill(dist, -1);

        var start = grid.Index(source.X, source.Y);
        dist[start] = 0;

        var queue = new Queue<int>();
        queue.Enqueue(start);

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            var x = current % grid.Width;
            var y = current / grid.Width;

            foreach (var (dx, dy) in Neighbors)
            {
                var nx = x + dx;
                var ny = y + dy;
                if (!grid.Walkable(nx, ny)) continue;

                var next = grid.Index(nx, ny);
                if (dist[next] >= 0) continue;

                dist[next] = dist[current] + 1;
                queue.Enqueue(next);
            }
        }
    }
}