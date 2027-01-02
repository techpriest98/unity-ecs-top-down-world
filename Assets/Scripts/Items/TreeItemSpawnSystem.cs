using System.Collections.Generic;
using Game.World.Blocks;
using Game.World.Chunks;
using Game.World.Generation;
using Game.World.Generation.Spawning;
using Game.World.Trees;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Game.Items
{
    [InternalBufferCapacity(0)]
    public struct TreeItemSpawnedChunk : IBufferElementData { public int2 Coordinate; }

    public static class TreeItemPlacement
    {
        public const int BranchId = 8, LargeBranchId = 9;
        public const int TallGrassId = 15;
        public const int GrassBundleId = 16;
        public static float3 HarvestPosition(int sourceId, int resultId, float3 position)
        {
            if (sourceId == TallGrassId && resultId == GrassBundleId)
                position.xz = math.floor(position.xz) + .5f;
            return position;
        }
        public const int WillowBushId = 19;

        public static float2 RestingRoot(int id, int2 cell, float2 position, uint seed, bool hasSeed)
        {
            float2 center = (float2)cell + .5f;
            if (id != TallGrassId && id != WillowBushId) return center;
            // Older saves snapped every plant to its cell center.
            if (!hasSeed || !math.all(position == center)) return position;
            return id == TallGrassId ? GrassRoot(cell, seed) : WillowRoot(cell, seed);
        }

        public static bool HasWillow(int2 cell, uint seed, int index, DynamicBuffer<ChunkSurfaceSample> surfaces)
        {
            if (GrassRoll(cell, seed ^ 0x57494C4Cu) % 100 >= 36u) return false;
            int x = index % ChunkSettings.SizeX, z = index / ChunkSettings.SizeX;
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                if ((uint)(x+dx) >= ChunkSettings.SizeX || (uint)(z+dz) >= ChunkSettings.SizeZ) continue;
                var near = surfaces[index + dx + dz * ChunkSettings.SizeX];
                int rise = surfaces[index].HeightHalf - near.HeightHalf;
                if (near.Material == BlockId.RiverWater && rise >= 0 && rise <= 2) return true;
            }
            return false;
        }
        private static uint GrassRoll(int2 cell, uint seed)
        {
            // Mix the coordinate hash before splitting it into independent pixel offsets.
            unchecked
            {
                uint h = math.hash(new uint3((uint)cell.x, (uint)cell.y, seed));
                h = (h ^ (h >> 16)) * 0x7feb352du;
                h = (h ^ (h >> 15)) * 0x846ca68bu;
                return h ^ (h >> 16);
            }
        }

        public static float2 GrassRoot(int2 cell, uint seed)
        {
            uint h = GrassRoll(cell, seed ^ 0x524F4F54u);
            float2 offset = new float2(h & 65535u, h >> 16) / 65535f - .5f;
            return (float2)cell + .5f + offset * .82f;
        }

        public static float2 WillowRoot(int2 cell, uint seed)
        {
            // Independent of the density roll. Keep the root in its harvest cell.
            uint hash = math.hash(new uint3((uint)cell.x, (uint)cell.y, seed ^ 0x524F4F54u));
            float2 jitter = new float2(hash & 65535u, hash >> 16) / 65535f - .5f;
            return (float2)cell + .5f + jitter * .6f;
        }

        private static float GrassDensity(int2 cell, uint seed)
        {
            // World-space meadows, broken edges and small bare gaps within fields.
            float2 p = (float2)cell + new float2(seed & 1023u, (seed >> 10) & 1023u);
            float field = noise.snoise(p * .045f) + .32f * noise.snoise(p * .17f)
                + .13f * noise.snoise(p * .39f);
            return .84f * math.smoothstep(.14f, .62f, field);
        }

        public static int GrassVariant(int2 cell, uint seed)
        {
            uint h = GrassRoll(cell, seed ^ 0x424C4144u);
            float growth = GrassDensity(cell, seed) * .65f + (h >> 16) / 65535f * .72f - .18f;
            return math.clamp((int)(growth * 4f), 0, 3) * 4 + (int)(h & 3u);
        }

        public static bool HasGrass(int2 cell, uint seed)
        {
            float density = GrassDensity(cell, seed);
            uint hash = GrassRoll(cell, seed ^ 0x47524153u);
            return (hash & 65535u) < density * 65536f;
        }
        public static uint Hash(int2 chunk, int treeId, uint seed) =>
            math.hash(new uint4((uint)chunk.x, (uint)chunk.y, (uint)treeId, seed ^ 0x4252414eu));
        public static int SmallCount(uint hash) => 1 + (int)(hash & 1);
        public static bool HasLarge(uint hash) => (hash >> 8) % 3 == 0;
        public static int2 Candidate(float3 tree, uint hash, int item, int attempt)
        {
            uint h = math.hash(new uint3(hash, (uint)item, (uint)attempt));
            float angle = (h & 65535u) / 65536f * math.PI * 2;
            float distance = math.lerp(1.4f, 3f, (h >> 16) / 65535f);
            return (int2)math.floor(tree.xz + new float2(math.cos(angle), math.sin(angle)) * distance);
        }
        public static bool DrySurface(BlockId material) => material == BlockId.Turf || material == BlockId.Sand || material == BlockId.Stone;
        public static bool ValidSurface(float3 tree, float radius, float3 position, BlockId material) =>
            DrySurface(material) && math.abs(position.y - .08f - tree.y) <= 2 &&
            math.distancesq(position.xz, tree.xz) >= math.pow(radius + .4f, 2);
    }

    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(TreePopulationSystem))]
    [UpdateAfter(typeof(WorldItemStreamingSystem))]
    [UpdateBefore(typeof(WorldItemMotionSystem))]
    public partial class TreeItemSpawnSystem : SystemBase
    {
        private EntityQuery chunks, library;
        private readonly HashSet<int2> visited = new();
        private readonly List<WorldItem> pending = new();
        private readonly HashSet<int2> occupied = new();
        private bool restored, warned;
        private static readonly Unity.Profiling.ProfilerMarker SpawnMarker = new("TreeItems.SpawnChunk");
        protected override void OnCreate()
        {
            chunks = GetEntityQuery(ComponentType.ReadOnly<ChunkComponent>(), ComponentType.ReadOnly<ChunkGenerated>(),
                ComponentType.ReadOnly<ChunkTreesGenerated>(), ComponentType.ReadOnly<ChunkSurfaceSample>());
            library = GetEntityQuery(ComponentType.ReadOnly<ItemDefinitionReference>());
            RequireForUpdate<WorldStartupState>(); RequireForUpdate<WorldSeedComponent>();
        }
        protected override void OnUpdate()
        {
            if (SystemAPI.GetSingleton<WorldStartupState>().Phase != WorldStartupPhase.Ready || library.CalculateEntityCount() != 1) return;
            Entity owner = library.GetSingletonEntity();
            var definitions = EntityManager.GetBuffer<ItemDefinitionReference>(owner, true);
            if (!ItemDefinitionReference.TryGet(definitions, TreeItemPlacement.BranchId, out var branch) ||
                !ItemDefinitionReference.TryGet(definitions, TreeItemPlacement.LargeBranchId, out var large) ||
                !ItemDefinitionReference.TryGet(definitions, TreeItemPlacement.TallGrassId, out var grass) ||
                branch.WorldSprite == null || large.WorldSprite == null || grass.WorldSprite == null)
            {
                if (!warned) Debug.LogWarning("[TreeItems] Branch (8), Large Branch (9) and Tall Grass (15) need definitions and world sprites.");
                warned = true; return;
            }
            bool hasWillow = ItemDefinitionReference.TryGet(definitions, TreeItemPlacement.WillowBushId, out var willow)
                && willow.WorldSprite != null;
            if (!EntityManager.HasBuffer<TreeItemSpawnedChunk>(owner)) EntityManager.AddBuffer<TreeItemSpawnedChunk>(owner);
            if (!restored)
            {
                foreach (var entry in EntityManager.GetBuffer<TreeItemSpawnedChunk>(owner, true)) visited.Add(entry.Coordinate);
                restored = true;
            }
            uint seed = SystemAPI.GetSingleton<WorldSeedComponent>().Value;
            using var entities = chunks.ToEntityArray(Allocator.Temp);
            foreach (var entity in entities)
            {
                int2 coordinate = EntityManager.GetComponentData<ChunkComponent>(entity).Coordinate;
                if (visited.Contains(coordinate)) continue;
                var surfaces = EntityManager.GetBuffer<ChunkSurfaceSample>(entity, true);
                if (surfaces.Length != ChunkSettings.SizeX * ChunkSettings.SizeZ) continue;
                using var marker = SpawnMarker.Auto();
                pending.Clear(); occupied.Clear();
                var trees = EntityManager.HasBuffer<ChunkTree>(entity)
                    ? EntityManager.GetBuffer<ChunkTree>(entity, true) : default;
                if (trees.IsCreated)
                {
                    foreach (var tree in trees)
                    {
                        // Natural ground litter, not an exploitable drop from Rubedo trees.
                        if (tree.PlacedByPlayer || tree.Id <= 0) continue;
                        uint hash = TreeItemPlacement.Hash(coordinate, tree.Id, seed);
                        int small = TreeItemPlacement.SmallCount(hash);
                        int count = small + (TreeItemPlacement.HasLarge(hash) ? 1 : 0);
                        for (int item = 0; item < count; item++)
                        for (int attempt = 0; attempt < 12; attempt++)
                        {
                            int2 cell = TreeItemPlacement.Candidate(tree.Position, hash, item, attempt);
                            int2 local = cell - coordinate * new int2(ChunkSettings.SizeX, ChunkSettings.SizeZ);
                            if (math.any(local < 0) || local.x >= ChunkSettings.SizeX || local.y >= ChunkSettings.SizeZ || occupied.Contains(cell)) continue;
                            var surface = surfaces[local.y * ChunkSettings.SizeX + local.x];
                            var position = new float3(cell.x + .5f, surface.HeightHalf * .5f + .08f, cell.y + .5f);
                            if (!TreeItemPlacement.ValidSurface(tree.Position, tree.TrunkRadius, position, surface.Material)) continue;
                            bool obstructed = false;
                            foreach (var other in trees)
                                if (math.distancesq(position.xz, other.Position.xz) < math.pow(other.TrunkRadius + .4f, 2)) { obstructed = true; break; }
                            if (obstructed) continue;
                            var definition = item < small ? branch : large;
                            pending.Add(new WorldItem
                            {
                                Instance = new ItemInstance { DefinitionId = definition.Id, Durability = definition.MaxDurability, MaxDurability = definition.MaxDurability },
                                Position = position, Gravity = 9.81f, CollisionRadius = .08f, Grounded = true
                            });
                            occupied.Add(cell); break;
                        }
                    }
                }
                // Share the saved population marker so harvesting survives chunk reloads.
                for (int i = 0; i < surfaces.Length; i++)
                {
                    var surface = surfaces[i];
                    if (surface.Material != BlockId.Turf && surface.Material != BlockId.PlainsGrass &&
                        surface.Material != BlockId.DarkForestGrass) continue;
                    int2 cell = coordinate * new int2(ChunkSettings.SizeX, ChunkSettings.SizeZ)
                        + new int2(i % ChunkSettings.SizeX, i / ChunkSettings.SizeX);
                    if (occupied.Contains(cell)) continue;
                    bool growWillow = hasWillow && TreeItemPlacement.HasWillow(cell, seed, i, surfaces);
                    if (!growWillow && (surface.Material != BlockId.Turf || !TreeItemPlacement.HasGrass(cell, seed))) continue;
                    var plant = growWillow ? willow : grass;
                    float2 root = growWillow ? TreeItemPlacement.WillowRoot(cell, seed) : TreeItemPlacement.GrassRoot(cell, seed);
                    var position = new float3(root.x, surface.HeightHalf * .5f + .08f, root.y);
                    bool blocked = false;
                    if (trees.IsCreated)
                    {
                        foreach (var tree in trees)
                            if (math.distancesq(position.xz, tree.Position.xz) < math.pow(tree.TrunkRadius + .4f, 2))
                            { blocked = true; break; }
                    }
                    if (blocked) continue;
                    pending.Add(new WorldItem
                    {
                        Instance = new ItemInstance { DefinitionId = plant.Id, Durability = plant.MaxDurability, MaxDurability = plant.MaxDurability },
                        Position = position, Gravity = 9.81f, CollisionRadius = .08f, Grounded = true
                    });
                }
                // Structural changes only after all tree/surface buffer reads.
                foreach (var item in pending) WorldItemEntityUtility.Create(EntityManager, item);
                visited.Add(coordinate);
                EntityManager.GetBuffer<TreeItemSpawnedChunk>(owner).Add(new TreeItemSpawnedChunk { Coordinate = coordinate });
                break; // At most one newly populated chunk per frame.
            }
        }
    }
}
