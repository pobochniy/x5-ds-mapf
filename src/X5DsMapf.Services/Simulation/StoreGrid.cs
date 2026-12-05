using X5DsMapf.Shared.Dto.Simulation;

namespace X5DsMapf.Services.Simulation;

/// <summary>
/// Проходимость сетки даркстора: клетка свободна, если в неё не входит ни один
/// стеллаж (спец. simulation, 2). Занятость строится один раз на топологию —
/// планировщик зовёт её тысячи раз за прогон
/// </summary>
public sealed class StoreGrid
{
    private readonly bool[] _walkable;

    public int Width { get; }

    public int Height { get; }

    private StoreGrid(int width, int height, bool[] walkable)
    {
        Width = width;
        Height = height;
        _walkable = walkable;
    }

    public bool InBounds(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;

    public bool Walkable(int x, int y) => InBounds(x, y) && _walkable[y * Width + x];

    public int Index(int x, int y) => y * Width + x;

    public static StoreGrid From(TopologyDto topology)
    {
        var walkable = new bool[topology.Width * topology.Height];
        Array.Fill(walkable, true);

        foreach (var block in topology.Blocks)
        {
            if (block.X >= 0 && block.Y >= 0 && block.X < topology.Width && block.Y < topology.Height)
            {
                walkable[block.Y * topology.Width + block.X] = false;
            }
        }

        foreach (var shelf in topology.Shelves)
        {
            for (var y = shelf.Y; y < shelf.Y + shelf.HeightCells; y++)
            {
                for (var x = shelf.X; x < shelf.X + shelf.WidthCells; x++)
                {
                    if (x >= 0 && y >= 0 && x < topology.Width && y < topology.Height)
                    {
                        walkable[y * topology.Width + x] = false;
                    }
                }
            }
        }

        return new StoreGrid(topology.Width, topology.Height, walkable);
    }
}