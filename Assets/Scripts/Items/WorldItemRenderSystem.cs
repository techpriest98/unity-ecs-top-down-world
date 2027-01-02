using Game.World.Rendering;
using Game.World.Chunks;
using Game.World.Blocks;
using Game.World.Lighting;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Game.Items
{
    [UpdateInGroup(typeof(PresentationSystemGroup), OrderLast = true)]
    [UpdateAfter(typeof(LocalProjectionRenderSystem))]
    [UpdateAfter(typeof(WorldProjectionDrawSystem))]
    public partial class WorldItemRenderSystem : SystemBase
    {
        private Material material;
        private Material aboveFogMaterial;
        private Texture2D grassColors, grassNormals;
        private Texture2D willowColors, willowNormals;
        private bool grassLoaded;
        private readonly List<WorldItemDrawBatch> batches = new();
        private Game.World.Time.WorldWind grassWind;
        private readonly WorldItemSpriteAtlas spriteAtlas = new();
        public int LastVisibleItemCount { get; private set; }
        public int LastDrawCallCount { get; private set; }
        private static readonly Unity.Profiling.ProfilerMarker SubmitMarker = new("WorldItems.SubmitBatches");
        private EntityQuery library;
        private EntityQuery chunks;
        private sealed class ChunkLightingIndex
        {
            public Entity Entity;
            public bool Dirty = true;
            public readonly Dictionary<int3, ProjectedCellData> Tiles = new();
        }
        private readonly Dictionary<int2, ChunkLightingIndex> lightingChunks = new();
        private readonly HashSet<int2> seenChunks = new();
        private readonly List<int2> removedChunks = new();
        private Camera[] cameras = new Camera[4];
        private readonly List<Plane[]> cameraPlanes = new();
        private int activePlaneCount;
        private static readonly Unity.Profiling.ProfilerMarker RenderMarker = new("WorldItems.Render");
        private static readonly Unity.Profiling.ProfilerMarker LightIndexMarker = new("WorldItems.BuildLightIndex");
        protected override void OnCreate()
        {
            library = GetEntityQuery(ComponentType.ReadOnly<ItemDefinitionReference>());
            RequireForUpdate(library);
            RequireForUpdate<WorldItem>();
            RequireForUpdate<ViewDirectionComponent>();
            chunks = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<ChunkComponent>(), ComponentType.ReadOnly<ChunkGenerated>(),
                    ComponentType.ReadOnly<ProjectedCellData>() },
                Options = EntityQueryOptions.IgnoreComponentEnabledState
            });
        }

        protected override void OnDestroy() => ClearCaches();
        protected override void OnStopRunning() => ClearCaches();

        private void ClearCaches()
        {
            if (aboveFogMaterial != null) Object.Destroy(aboveFogMaterial);
            aboveFogMaterial = null;
            grassLoaded = false;
            grassColors = grassNormals = null;
            willowColors = willowNormals = null;
            foreach (var batch in batches) batch.Dispose();
            batches.Clear(); LastVisibleItemCount = LastDrawCallCount = 0;
            spriteAtlas.Dispose();
            lightingChunks.Clear(); seenChunks.Clear(); removedChunks.Clear();
        }

        protected override void OnUpdate()
        {
            var localProjection = LocalProjectionRenderer.Instance;
            bool hasLocal = localProjection != null && localProjection.IsReady;
            bool worldVisible = WorldRenderDebug.Enabled;
            if (!worldVisible && !hasLocal) { LastVisibleItemCount = LastDrawCallCount = 0; return; }
            using var renderMarker = RenderMarker.Auto();
            if (material == null) material = Resources.Load<Material>("WorldItemSprite");
            if (material == null) return;
            var references = EntityManager.GetBuffer<ItemDefinitionReference>(library.GetSingletonEntity(), true);
            var libraryEntity = library.GetSingletonEntity();
            var savedAtlas = EntityManager.HasComponent<WorldItemAtlasReference>(libraryEntity)
                ? EntityManager.GetComponentData<WorldItemAtlasReference>(libraryEntity).Atlas.Value : null;
            spriteAtlas.Ensure(references, savedAtlas);
            var direction = SystemAPI.GetSingleton<ViewDirectionComponent>().Value;
            if (!grassLoaded)
            {
                grassColors = Resources.Load<Texture2D>("GrassVariantsColor");
                grassNormals = Resources.Load<Texture2D>("GrassVariantsNormal");
                willowColors = Resources.Load<Texture2D>("WillowVariantsColor");
                willowNormals = Resources.Load<Texture2D>("WillowVariantsNormal");
                grassLoaded = true;
            }
            bool variants = grassColors != null && grassNormals != null;
            bool willowVariants = willowColors != null && willowNormals != null;
            if (willowVariants)
            {
                Shader.SetGlobalTexture("_WillowColors", willowColors);
                Shader.SetGlobalTexture("_WillowNormals", willowNormals);
            }
            if (variants)
            {
                Shader.SetGlobalTexture("_GrassColors", grassColors);
                Shader.SetGlobalTexture("_GrassNormals", grassNormals);
            }
            SystemAPI.TryGetSingleton<Game.World.Generation.WorldSeedComponent>(out var worldSeed);
            // Read the same simulation clock and integrated wind as ocean waves.
            SystemAPI.TryGetSingleton<Game.World.Time.WorldWind>(out var currentWind);
            // Hold a complete pose for at least .2 simulation seconds even at
            // maximum wind speed (WaveTime advances at up to 1.35x).
            if (!grassWind.Initialized || !currentWind.Initialized || grassWind.Seed != currentWind.Seed ||
                currentWind.WaveTime < grassWind.WaveTime || currentWind.WaveTime - grassWind.WaveTime >= .27f ||
                (currentWind.Strength == 0f && grassWind.Strength != 0f))
                grassWind = currentWind;
            var wind = grassWind;
            float2 right = ViewDirectionUtility.Right(direction);
            Shader.SetGlobalVector("_GrassWind", new Vector4(wind.Drift.x, wind.Drift.y,
                wind.WaveTime, wind.Initialized ? wind.Strength : 0f));
            Shader.SetGlobalVector("_GrassWindView", new Vector4(math.dot(wind.Direction, right),
                math.dot(wind.Direction, new float2(right.y, -right.x)), 0f, 0f));
            bool hasLighting = SystemAPI.TryGetSingleton<SunShadowState>(out var shadow);
            float3 sun = math.normalizesafe(shadow.ActiveLight.DirectionToLight);
            Shader.SetGlobalVector("_GrassSun", new Vector4(math.dot(sun.xz, right), sun.y,
                math.dot(sun.xz, (float2)ViewDirectionUtility.Forward(direction)), 0));
            UpdateCameraPlanes();
            bool hasGrounded = false;
            foreach (var item in SystemAPI.Query<RefRO<WorldItem>>())
                if (item.ValueRO.Grounded) { hasGrounded = true; break; }
            seenChunks.Clear();
            if (hasGrounded)
            {
                var cellsLookup = SystemAPI.GetBufferLookup<ProjectedCellData>(true);
                var chunkLookup = SystemAPI.GetComponentLookup<ChunkComponent>(true);
                using var entities = chunks.ToEntityArray(Allocator.Temp);
                foreach (var entity in entities)
                {
                    var coordinate = chunkLookup[entity].Coordinate;
                    seenChunks.Add(coordinate);
                    if (!lightingChunks.TryGetValue(coordinate, out var index))
                        lightingChunks.Add(coordinate, index = new ChunkLightingIndex());
                    if (index.Entity != entity)
                    {
                        index.Entity = entity; index.Tiles.Clear(); index.Dirty = true;
                    }
                    // Both lighting and geometry live in this buffer. Keep the
                    // dirty bit until a visible item actually requests the index.
                    index.Dirty |= cellsLookup.DidChange(entity, LastSystemVersion) || chunkLookup.DidChange(entity, LastSystemVersion);
                }
            }
            removedChunks.Clear();
            foreach (var entry in lightingChunks)
                if (!seenChunks.Contains(entry.Key)) removedChunks.Add(entry.Key);
            foreach (var coordinate in removedChunks) lightingChunks.Remove(coordinate);
            var surfaceLookup = SystemAPI.GetBufferLookup<ChunkSurfaceSample>(true);
            int usedBatches = 0;
            var fogRenderer = ChunkProceduralRenderer.Instance;
            WorldItemDrawBatch currentBatch = null;
            LastVisibleItemCount = LastDrawCallCount = 0;
            foreach (var (item, entity) in SystemAPI.Query<RefRO<WorldItem>>().WithEntityAccess())
            {
                if (!spriteAtlas.TryGetSprite(item.ValueRO.Instance.DefinitionId, out var sprite)) continue;
                // Physics stores the centre of the collision sphere, not the floor contact.
                var surfacePosition = item.ValueRO.Position;
                surfacePosition.y -= item.ValueRO.CollisionRadius;
                var projected = WorldPositionProjectionUtility.Project(surfacePosition, direction);
                // Project() maps a floor-cell centre to the bottom of its Top quad.
                // The world sprite belongs at the centre of that quad.
                projected.y += 0.25f;
                if (!worldVisible && !localProjection.CoversTile(new int2(
                    (int)math.floor(projected.x), (int)math.floor(projected.y * 2f)))) continue;
                bool upright = spriteAtlas.IsUpright(item.ValueRO.Instance.DefinitionId);
                var visibleRect = sprite.textureRect;
                var trimOffset = sprite.textureRectOffset;
                var rect = GetSpriteRect(projected, new float2(sprite.rect.width, sprite.rect.height),
                    new float2(visibleRect.width, visibleRect.height), new float2(trimOffset.x, trimOffset.y), upright,
                    spriteAtlas.GetScale(item.ValueRO.Instance.DefinitionId));
                float left = rect.x, bottom = rect.y, width = rect.z, height = rect.w;
                bool grass = item.ValueRO.Grounded && item.ValueRO.Instance.DefinitionId == TreeItemPlacement.TallGrassId;
                bool willow = item.ValueRO.Grounded && item.ValueRO.Instance.DefinitionId == TreeItemPlacement.WillowBushId;
                bool windExposed = (grass || willow) && HasOpenSky(surfacePosition, surfaceLookup);
                bool useVariants = (grass && variants) || (willow && willowVariants);
                int plantWidth = willow ? 40 : 32, plantHeight = willow ? 64 : 40;
                if (useVariants)
                {
                    width = plantWidth / BlockAtlasSettings.WorldItemPixelsPerUnit;
                    height = plantHeight / BlockAtlasSettings.WorldItemPixelsPerUnit;
                    left = projected.x - width * .5f;
                    bottom = projected.y;
                    rect = new Vector4(left, bottom, width, height);
                }
                const int ignitedTorchId = 2;
                const int ignitedLargeTorchId = 14;
                bool largeFlame = item.ValueRO.Instance.DefinitionId == ignitedLargeTorchId;
                bool flame = largeFlame || item.ValueRO.Instance.DefinitionId == ignitedTorchId;
                const float pixel = 1f / BlockAtlasSettings.WorldItemPixelsPerUnit;
                // Center of the wrapped head at (25, 9), measured from bottom left.
                float wickX = projected.x + (largeFlame ? -.5f : 9f) * pixel;
                float wickY = projected.y + (largeFlame ? 46.5f : 1f) * pixel;
                const float swayMargin = 3f / BlockAtlasSettings.WorldItemPixelsPerUnit;
                const float depth = -0.9f;
                var bounds = new Bounds(new Vector3(left + width * .5f, bottom + height * .5f, depth),
                    new Vector3(width + (windExposed ? 2f * swayMargin : 0f), height, .1f));
                if (flame) bounds.Encapsulate(new Bounds(new Vector3(wickX, wickY + 7 * pixel, depth),
                    new Vector3(18 * pixel, 18 * pixel, .1f)));
                if (fogRenderer != null) bounds = fogRenderer.SurfaceDepthBounds(bounds);
                // Reject before ground-light lookup and batching.
                // Use the full sprite bounds, not its anchor, at screen edges.
                if (!IsVisible(bounds)) continue;
                if (item.ValueRO.Grounded && hasLocal)
                {
                    int3 support = new int3((int)math.floor(surfacePosition.x), (int)math.round(surfacePosition.y * 2f), (int)math.floor(surfacePosition.z));
                    float2 supportProjection = WorldPositionProjectionUtility.Project(new float3(support.x + .5f, support.y * .5f, support.z + .5f), direction) + new float2(0, .25f);
                    if (localProjection.CoversTile(new int2((int)math.floor(supportProjection.x), (int)math.floor(supportProjection.y * 2f))) &&
                        !localProjection.TryGetGroundTile(support, out _)) continue;
                }
                bool aboveFog = fogRenderer != null && fogRenderer.IsAboveFogPlane(surfacePosition.y);
                Texture texture = spriteAtlas.Texture;
                if (!spriteAtlas.TryGet(sprite, out var atlasUv))
                {
                    // Unsupported atlas platforms/imports retain the old renderer.
                    texture = sprite.texture;
                    var uv = visibleRect;
                    atlasUv = new Vector4(uv.x / texture.width, uv.y / texture.height,
                        uv.width / texture.width, uv.height / texture.height);
                }
                var data = new WorldItemDrawData
                {
                    Rect = rect,
                    Uv = atlasUv,
                    Reserved = grass || willow ? new Vector4(surfacePosition.x, surfacePosition.z,
                        visibleRect.width, visibleRect.height) : default,
                    // W is physical render depth at the sprite centre. Grounded
                    // sprites slope with Top; airborne sprites stay upright.
                    Flags = new Vector4(windExposed ? 1f : 0f, 0, item.ValueRO.Grounded && !upright ? 1 : 0,
                        2f * (projected.y - surfacePosition.y - 9f) +
                        TrimDepthOffset(rect, projected.y, item.ValueRO.Grounded && !upright))
                };
                if (hasLighting && item.ValueRO.Grounded)
                    ApplyGroundLighting(ref data, surfacePosition, direction, shadow);
                if (useVariants)
                {
                    int2 cell = (int2)math.floor(surfacePosition.xz);
                    int variant = willow
                        ? 16 + (int)(math.hash(new uint3((uint)cell.x, (uint)cell.y, worldSeed.Value ^ 0x524F4453u)) & 15u)
                        : TreeItemPlacement.GrassVariant(cell, worldSeed.Value);
                    data.Reserved.z = plantWidth;
                    data.Reserved.w = plantHeight;
                    data.Ambient.w = variant + 1;
                }
                if (currentBatch == null || !currentBatch.CanAppend(texture, aboveFog))
                {
                    if (usedBatches == batches.Count) batches.Add(new WorldItemDrawBatch());
                    currentBatch = batches[usedBatches++];
                    currentBatch.Begin(texture, aboveFog);
                }
                currentBatch.Add(data, bounds);
                if (flame)
                {
                    if (!currentBatch.CanAppend(texture, aboveFog))
                    {
                        if (usedBatches == batches.Count) batches.Add(new WorldItemDrawBatch());
                        currentBatch = batches[usedBatches++];
                        currentBatch.Begin(texture, aboveFog);
                    }
                    // Upright emitter shares the wick's depth, even when the stick lies flat.
                    float wickDepth = data.Flags.w + 2f * (wickY - rect.y - rect.w * .5f) * data.Flags.z;
                    currentBatch.Add(new WorldItemDrawData
                    {
                        Rect = new Vector4(wickX - 9 * pixel, wickY - 2 * pixel, 18 * pixel, 18 * pixel),
                        Reserved = new Vector4(UnityEngine.Time.time, (entity.Index & 1023) * .618034f, largeFlame ? -2f : -1f,
                            item.ValueRO.Instance.DurabilityFraction),
                        Flags = new Vector4(depth, 0, 0, wickDepth - 6 * pixel - .001f)
                    }, bounds);
                }
                LastVisibleItemCount++;
            }
            using (SubmitMarker.Auto())
                for (int i = 0; i < usedBatches; i++)
                {
                    if (batches[i].AboveFog && aboveFogMaterial == null)
                    {
                        // Stencil is render state: use one reusable material
                        // variant rather than trying to set it through an MPB.
                        aboveFogMaterial = new Material(material) { name = "World items above fog" };
                        aboveFogMaterial.SetInt("_FogStencilRef", 8);
                    }
                    batches[i].Draw(batches[i].AboveFog ? aboveFogMaterial : material);
                }
            LastDrawCallCount = usedBatches;
            // Do not retain historical peak buffers/textures after items unload.
            for (int i = batches.Count - 1; i >= usedBatches; i--)
            { batches[i].Dispose(); batches.RemoveAt(i); }
        }

        // Atlas UVs contain textureRect, which may be smaller than sprite.rect.
        // Draw that crop at its original offset, not stretched across the canvas.
        private bool HasOpenSky(float3 surface, BufferLookup<ChunkSurfaceSample> lookup)
        {
            int2 cell = (int2)math.floor(surface.xz);
            var chunkSize = new int2(ChunkSettings.SizeX, ChunkSettings.SizeZ);
            int2 coordinate = (int2)math.floor((float2)cell / (float2)chunkSize);
            if (!lightingChunks.TryGetValue(coordinate, out var chunk) || !lookup.HasBuffer(chunk.Entity))
                return false;
            int2 local = cell - coordinate * chunkSize;
            var samples = lookup[chunk.Entity];
            int index = local.y * chunkSize.x + local.x;
            // Water uses the same topmost half-cell height to detect shelter.
            return index < samples.Length && samples[index].HeightHalf == (int)math.round(surface.y * 2f);
        }

        internal static Vector4 GetSpriteRect(float2 anchor, float2 canvasPixels, float2 visiblePixels, float2 offsetPixels, bool upright, float scale = 1f)
        {
            float ppu = BlockAtlasSettings.WorldItemPixelsPerUnit / (scale > 0f ? scale : 1f);
            float2 size = visiblePixels / ppu;
            float2 bottomLeft = anchor - new float2(canvasPixels.x, upright ? 0f : canvasPixels.y) * (.5f / ppu) + offsetPixels / ppu;
            return new Vector4(bottomLeft.x, bottomLeft.y, size.x, size.y);
        }

        internal static float TrimDepthOffset(Vector4 rect, float anchorY, bool sloped)
            => sloped ? 2f * (rect.y + rect.w * .5f - anchorY) : 0f;

        private void ApplyGroundLighting(ref WorldItemDrawData data, float3 surface, ViewDirection direction, in SunShadowState shadow)
        {
            // A projected top can be missing behind other geometry. Keep ambient
            // lighting in that case instead of drawing the raw sprite at full brightness.
            var light = shadow.ActiveLight;
            data.Flags.y = 1;
            data.Ambient = new Vector4(light.AmbientColor.x, light.AmbientColor.y, light.AmbientColor.z, 0);
            data.BottomLeft = data.BottomRight = data.TopLeft = data.TopRight = new Vector4(0, 0, 0, 1);
            int3 key = new int3((int)math.floor(surface.x), (int)math.round(surface.y * 2f), (int)math.floor(surface.z));
            int2 coordinate = (int2)math.floor(new float2(key.x, key.z) /
                new float2(ChunkSettings.SizeX, ChunkSettings.SizeZ));
            ProjectedCellData tile;
            var local = LocalProjectionRenderer.Instance;
            float2 projected = WorldPositionProjectionUtility.Project(new float3(key.x + .5f, key.y * .5f, key.z + .5f), direction);
            if (local != null && local.CoversTile(new int2((int)math.floor(projected.x), (int)math.floor((projected.y + .25f) * 2f))))
            {
                if (!local.TryGetGroundTile(key, out tile)) return;
            }
            else
            {
                if (!lightingChunks.TryGetValue(coordinate, out var index)) return;
                if (index.Dirty)
                {
                    using var marker = LightIndexMarker.Auto();
                    BuildLightingIndex(index.Tiles, EntityManager.GetBuffer<ProjectedCellData>(index.Entity, true));
                    index.Dirty = false;
                }
                var localKey = new int3(key.x - coordinate.x * ChunkSettings.SizeX, key.y,
                    key.z - coordinate.y * ChunkSettings.SizeZ);
                if (!index.Tiles.TryGetValue(localKey, out tile)) return;
            }
            data.LightRect = new Vector4(projected.x - 0.5f, projected.y, 1f, 0.5f);
            data.BottomLeft = UnpackCorner(tile.LocalLightBottomLeft);
            data.BottomRight = UnpackCorner(tile.LocalLightBottomRight);
            data.TopLeft = UnpackCorner(tile.LocalLightTopLeft);
            data.TopRight = UnpackCorner(tile.LocalLightTopRight);
            float sunlight = light.Intensity * math.saturate(math.normalizesafe(light.DirectionToLight).y) *
                LightDataUtility.UnpackSunVisibility(tile.LightData, shadow.ActiveMaskIndex);
            data.Sunlight = new Vector4(light.Color.x * sunlight, light.Color.y * sunlight, light.Color.z * sunlight, 0);
        }

        private static Vector4 UnpackCorner(uint packed) => new Vector4(
            packed & 255u, (packed >> 8) & 255u, (packed >> 16) & 255u, (packed >> 24) & 255u) / 255f;

        private static void BuildLightingIndex(Dictionary<int3, ProjectedCellData> tiles, DynamicBuffer<ProjectedCellData> cells)
        {
            tiles.Clear();
            foreach (var cell in cells)
            {
                if (cell.FaceType != ProjectedFaceType.Top || cell.IsCutTop) continue;
                int3 local = ChunkUtility.ToLocalPosition(cell.SourceAirIndex);
                var key = new int3(local.x, local.y * 2 - (cell.IsLowerHalf ? 1 : 0), local.z);
                // Preserve the old first-match rule for duplicate records.
                tiles.TryAdd(key, cell);
            }
        }

        private void AddCamera(Camera camera)
        {
            if (camera == null || !camera.isActiveAndEnabled) return;
            if (cameraPlanes.Count <= activePlaneCount) cameraPlanes.Add(new Plane[6]);
            GeometryUtility.CalculateFrustumPlanes(camera, cameraPlanes[activePlaneCount++]);
        }

        private void UpdateCameraPlanes()
        {
            activePlaneCount = 0;
            int count = Camera.allCamerasCount;
            if (cameras.Length < count) System.Array.Resize(ref cameras, math.ceilpow2(count));
            count = Camera.GetAllCameras(cameras);
            for (int i = 0; i < count; i++) AddCamera(cameras[i]);
#if UNITY_EDITOR
            // RenderPrimitives also appears in Scene views. Do not cull objects
            // needed there just because they are outside the game camera.
            foreach (UnityEditor.SceneView view in UnityEditor.SceneView.sceneViews)
                if (view != null) AddCamera(view.camera);
#endif
        }

        private bool IsVisible(Bounds bounds)
        {
            if (activePlaneCount == 0) return true; // Preserve no-camera behaviour.
            for (int i = 0; i < activePlaneCount; i++)
                if (GeometryUtility.TestPlanesAABB(cameraPlanes[i], bounds)) return true;
            return false;
        }
    }
}
