using Game.World.Blocks;
using Game.World.Generation.Biomes.Ocean;
using Game.World.Generation.Biomes.RockyShore;
using Unity.Entities;

namespace Game.World.Generation.Biomes
{
    public struct BiomeTerrainResolver : IComponentData
    {
        private OceanTerrain ocean;
        private RockyShoreTerrain rockyShore;

        public BiomeTerrainResolver(
            in OceanSettingsComponent oceanSettings,
            in RockyShoreSettingsComponent rockyShoreSettings)
        {
            ocean = new OceanTerrain(oceanSettings);
            rockyShore = new RockyShoreTerrain(
                rockyShoreSettings);
        }

        public BiomeTerrainSample Sample(
            WorldBiome biome,
            int worldX,
            int worldZ,
            float baseHeight,
            float shoreDistance,
            float biomeInfluence,
            uint worldSeed,
            in WorldGenerationSettingsComponent worldSettings)
        {
            return biome switch
            {
                WorldBiome.Ocean =>
                    ocean.Sample(baseHeight),

                WorldBiome.RockyShore =>
                    rockyShore.Sample(
                        worldX,
                        worldZ,
                        baseHeight,
                        shoreDistance,
                        biomeInfluence,
                        worldSeed,
                        worldSettings),

                _ =>
                    new BiomeTerrainSample(
                        biome,
                        (int)Unity.Mathematics.math.round(baseHeight))
            };
        }

        // ================================================================
        // Rocky shore
        // ================================================================

        public int GetRockyShoreSearchDistance()
        {
            return rockyShore.GetShoreSearchDistance();
        }

        public BiomeTerrainSample ApplyCoastalRocks(int x, int z, float distance, uint seed,
            in WorldGenerationSettingsComponent world, in BiomeTerrainSample terrain) =>
            rockyShore.ApplyCoastalRocks(x, z, distance, seed, world, terrain);

        public BlockId GetBlock(
            int y,
            int waterLevel,
            in BiomeTerrainSample terrainSample)
        {
            if (terrainSample.HasRockCover)
                return RockyShoreTerrain.GetCoveredBlock(y * 2, waterLevel, terrainSample);
            if (y >= terrainSample.Height && terrainSample.Biome != WorldBiome.Ocean &&
                terrainSample.Biome != WorldBiome.RockyShore) return BlockId.Air;
            int depth =
                terrainSample.Height - 1 - y;

            return terrainSample.Biome switch
            {
                WorldBiome.RockyShore =>
                    y >= terrainSample.Height && y < waterLevel ? BlockId.OceanWater : rockyShore.GetBlock(
                        y,
                        terrainSample.Zone,
                        terrainSample.Height),

                WorldBiome.Plains =>
                    depth == 0
                        ? BlockId.PlainsGrass
                        : depth <= 3
                            ? BlockId.Dirt
                            : BlockId.Stone,

                WorldBiome.Meadows =>
                    depth == 0
                        ? BlockId.Turf
                        : depth <= 3
                            ? BlockId.Dirt
                            : BlockId.Stone,

                WorldBiome.DarkForest =>
                    depth == 0
                        ? BlockId.DarkForestGrass
                        : depth <= 4
                            ? BlockId.Dirt
                            : BlockId.Stone,

                WorldBiome.Highlands =>
                    BlockId.Stone,

                WorldBiome.Mountains =>
                    depth == 0
                        ? BlockId.Snow
                        : BlockId.Stone,

                WorldBiome.Swamp =>
                    depth == 0
                        ? BlockId.Turf
                        : depth <= 4
                            ? BlockId.Dirt
                            : BlockId.Stone,

                WorldBiome.BurntForest =>
                    depth == 0
                        ? BlockId.PlainsGrass
                        : depth <= 3
                            ? BlockId.Dirt
                            : BlockId.Stone,

                WorldBiome.Ocean =>
                    ocean.GetBlock(
                        y,
                        terrainSample.Zone,
                        terrainSample.Height,
                        waterLevel),

                _ =>
                    depth == 0
                        ? BlockId.Sand
                        : BlockId.Stone
            };
        }
    }
}
