using X5DsMapf.Shared.Dto.Simulation;

namespace X5DsMapf.Services.Simulation;

/// <summary>
/// A* по сетке даркстора: четыре стороны, без диагоналей — тележка так не едет
/// (спец. simulation, 4.2). Для объезда пикеров — штрафная функция на клетку:
/// занятые соседями клетки дорожают, и маршрут уходит через кросс-проход
/// </summary>
public static class PathFinder
{
    private static readonly (int Dx, int Dy)[] Directions =
    [
        (1, 0), (-1, 0), (0, 1), (0, -1)
    ];

    /// <summary>
    /// Маршрут из <paramref name="from"/> в <paramref name="to"/> — список клеток,
    /// включая обе конечные; пути нет (цель недостижима) — <c>null</c>
    /// </summary>
    public static List<CellDto>? Find(
        StoreGrid grid, CellDto from, CellDto to, Func<CellDto, int>? penalty = null)
    {
        if (!grid.Walkable(from.X, from.Y) || !grid.Walkable(to.X, to.Y)) return null;
        if (from.X == to.X && from.Y == to.Y) return [new CellDto { X = from.X, Y = from.Y }];

        var width = grid.Width;
        var start = grid.Index(from.X, from.Y);
        var goal = grid.Index(to.X, to.Y);

        var cameFrom = new Dictionary<int, int>();
        var gScore = new Dictionary<int, int> { [start] = 0 };
        var open = new PriorityQueue<int, int>();
        open.Enqueue(start, Heuristic(from.X, from.Y, to.X, to.Y));
        var closed = new HashSet<int>();

        while (open.Count > 0)
        {
            var current = open.Dequeue();
            if (current == goal) return Rebuild(cameFrom, current, start, width);
            if (!closed.Add(current)) continue;

            var cx = current % width;
            var cy = current / width;

            foreach (var (dx, dy) in Directions)
            {
                var nx = cx + dx;
                var ny = cy + dy;
                if (!grid.Walkable(nx, ny)) continue;

                var next = ny * width + nx;
                if (closed.Contains(next)) continue;

                var cell = new CellDto { X = nx, Y = ny };
                var tentative = gScore[current] + 1 + (penalty?.Invoke(cell) ?? 0);
                if (tentative >= gScore.GetValueOrDefault(next, int.MaxValue)) continue;

                cameFrom[next] = current;
                gScore[next] = tentative;
                open.Enqueue(next, tentative + Heuristic(nx, ny, to.X, to.Y));
            }
        }

        return null;
    }

    private static int Heuristic(int x1, int y1, int x2, int y2) =>
        Math.Abs(x1 - x2) + Math.Abs(y1 - y2);

    private static List<CellDto> Rebuild(Dictionary<int, int> cameFrom, int current, int start, int width)
    {
        var path = new List<CellDto>();
        while (current != start)
        {
            path.Add(new CellDto { X = current % width, Y = current / width });
            current = cameFrom[current];
        }

        path.Add(new CellDto { X = start % width, Y = start / width });
        path.Reverse();
        return path;
    }
}