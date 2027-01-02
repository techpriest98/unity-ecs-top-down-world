using Game.World.Blocks;
using Unity.Entities;
using Unity.Mathematics;

namespace Game.World.Chunks
{
    public static class PlateauLake
    {
        // Keep the entire basin and a dry rim inside the generated chunk.
        public static void Carve(DynamicBuffer<BlockData> blocks, DynamicBuffer<SplitCellData> splits,
            DynamicBuffer<ChunkColumnData> columns, int2 chunk, uint seed, int sea, BlockData water, BlockData turf)
        {
            var rng = Unity.Mathematics.Random.CreateFromIndex(math.hash(new uint3((uint)chunk.x, (uint)chunk.y, seed ^ 0x4C414B45u)) >> 1);
            if (rng.NextFloat() >= .44f) return;
            for (int attempt = 0; attempt < 4; attempt++)
            {
                int2 radius = rng.NextInt2(new int2(3), new int2(6));
                int2 center = rng.NextInt2(radius + 1, new int2(ChunkSettings.SizeX, ChunkSettings.SizeZ) - radius - 1);
                int level = columns[center.y * ChunkSettings.SizeX + center.x].SurfaceHeight;
                if (level < sea + 3 || level < 5) continue;
                bool flat = true;
                int half = -1;
                for (int z = -radius.y-1; z <= radius.y+1 && flat; z++)
                for (int x = -radius.x-1; x <= radius.x+1; x++)
                {
                    if (math.lengthsq(math.max(math.abs(new float2(x,z))-1f,0f) / (float2)radius) > 1f) continue;
                    int2 p = center + new int2(x,z);
                    if (columns[p.y * ChunkSettings.SizeX + p.x].SurfaceHeight != level) { flat = false; break; }
                    var top = SplitCellUtility.Get(blocks, splits, ChunkUtility.ToIndex(p.x, level-1, p.y));
                    int current = top.Upper.Id == BlockId.Air ? 1 : 0;
                    BlockId id = current == 1 ? top.Lower.Id : top.Upper.Id;
                    if ((half >= 0 && current != half) || (id != BlockId.Turf && id != BlockId.PlainsGrass &&
                        id != BlockId.DarkForestGrass)) { flat = false; break; }
                    half = current;
                }
                if (!flat) continue;

                float2 offset = rng.NextFloat2() * 100f;
                int surface = level - 1;
                for (int z = -radius.y; z <= radius.y; z++)
                for (int x = -radius.x; x <= radius.x; x++)
                {
                    float2 delta = new float2(x,z);
                    float d = math.length(delta / (float2)radius);
                    if (d > 1f) continue;
                    int2 p = center + new int2(x,z);
                    d += noise.snoise(delta * .31f + offset) * .15f;
                    int index = ChunkUtility.ToIndex(p.x, surface, p.y);
                    if (d > .92f)
                    {
                        var bank = SplitCellUtility.Get(blocks, splits, index);
                        var grass = new BlockPart(turf.BlockId, turf.Durability);
                        SplitCellUtility.Set(blocks, splits, index, new CellContents(grass, half == 1 ? bank.Upper : grass));
                        continue;
                    }
                    // Keep the bed fixed and fill up to the plateau's exact half-cell height.
                    int bed = surface - (d < .48f ? 2 : 1);
                    var block = new BlockPart(water.BlockId, water.Durability);
                    for (int y = surface; y >= bed; y--)
                    {
                        var upper = y == surface && half == 1 ? default : block;
                        SplitCellUtility.Set(blocks, splits, ChunkUtility.ToIndex(p.x,y,p.y), new CellContents(block,upper));
                    }
                    int i = p.y * ChunkSettings.SizeX + p.x;
                    var column = columns[i];
                    column.SurfaceHeight = bed;
                    columns[i] = column;
                }
                return;
            }
        }
    }
}
