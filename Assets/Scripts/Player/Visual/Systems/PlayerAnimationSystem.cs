using Game.World.Rendering;
using Game.Items;
using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace Game.Player
{
    [BurstCompile]
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(PlayerBodyAnimationSelectionSystem))]
    [UpdateAfter(typeof(PlayerArmAnimationSelectionSystem))]
    [UpdateAfter(typeof(ViewDirectionInputSystem))]
    [UpdateBefore(typeof(TransformSystemGroup))]
    public partial struct PlayerAnimationSystem : ISystem
    {
        private const float LayerDepthStep = 0.001f;
        private const int LayerOrderCount = 5;

        private EntityQuery missingPostTransformQuery;

        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<ViewDirectionComponent>();
            state.RequireForUpdate<PlayerAnimationLibrary>();
            state.RequireForUpdate<ItemLibrary>();

            missingPostTransformQuery = SystemAPI.QueryBuilder()
                .WithAll<PlayerVisualBaseTransform, LocalTransform>()
                .WithNone<PostTransformMatrix>()
                .Build();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            if (!missingPostTransformQuery.IsEmptyIgnoreFilter)
            {
                state.EntityManager.AddComponent(
                    missingPostTransformQuery,
                    ComponentType.ReadWrite<PostTransformMatrix>());
            }

            state.Dependency.Complete();

            state.EntityManager.CompleteDependencyBeforeRW<LocalTransform>();
            state.EntityManager.CompleteDependencyBeforeRW<PostTransformMatrix>();
            state.EntityManager.CompleteDependencyBeforeRW<PlayerSpriteUv>();
            state.EntityManager.CompleteDependencyBeforeRW<PlayerSpriteIndex>();
            state.EntityManager.CompleteDependencyBeforeRO<PlayerVisualBaseTransform>();

            float deltaTime = SystemAPI.Time.DeltaTime;

            ViewDirection viewDirection =
                SystemAPI.GetSingleton<ViewDirectionComponent>().Value;

            var uvLookup =
                SystemAPI.GetComponentLookup<PlayerSpriteUv>();

            var spriteIndexLookup =
                SystemAPI.GetComponentLookup<PlayerSpriteIndex>();
            var normalUvLookup = SystemAPI.GetComponentLookup<PlayerBodyNormalUv>();
            var flameLookup = SystemAPI.GetComponentLookup<PlayerHeldFlame>();
            var collisionLookup = SystemAPI.GetComponentLookup<PlayerCollisionShape>(true);

            var transformLookup =
                SystemAPI.GetComponentLookup<LocalTransform>();

            var postTransformLookup =
                SystemAPI.GetComponentLookup<PostTransformMatrix>();

            var baseTransformLookup =
                SystemAPI.GetComponentLookup<PlayerVisualBaseTransform>(true);
            var equipmentLookup = SystemAPI.GetBufferLookup<PlayerEquipmentSlot>(true);
            var itemLibrary = SystemAPI.GetSingleton<ItemLibrary>();
            if (!itemLibrary.Value.IsCreated) return;
            ref ItemLibraryBlob items = ref itemLibrary.Value.Value;

            foreach (var (facing, animation, library, parts, player) in
                     SystemAPI.Query<
                             RefRO<PlayerFacing>,
                             RefRW<PlayerAnimationData>,
                             RefRO<PlayerAnimationLibrary>,
                             DynamicBuffer<PlayerVisualPart>>()
                         .WithAll<PlayerTag>().WithEntityAccess())
            {
                if (!library.ValueRO.Value.IsCreated)
                    continue;

                ref PlayerAnimationLibraryBlob database =
                    ref library.ValueRO.Value.Value;

                int bodyPartIndex = FindPart(parts, CharacterPart.Body);

                if (bodyPartIndex < 0)
                    continue;

                AnimationID bodyAnimationId =
                    parts[bodyPartIndex].AnimationId;

                int bodyClipIndex = FindClip(
                    ref database,
                    CharacterPart.Body,
                    bodyAnimationId);

                if (bodyClipIndex < 0)
                    continue;

                ref PlayerAnimationClipBlob bodyClip =
                    ref database.Clips[bodyClipIndex];

                AdvancePlayback(
                    ref animation.ValueRW,
                    ref bodyClip,
                    deltaTime);

                int direction = (int)
                    PlayerSpriteDirectionUtility.WorldToScreen(
                        facing.ValueRO.Value,
                        viewDirection);

                ItemHandAnimationData leftHand = default, rightHand = default;
                ItemInstance leftItem = default, rightItem = default;
                if (equipmentLookup.HasBuffer(player))
                {
                    var equipment = equipmentLookup[player];
                    leftItem = PlayerEquipmentUtility.GetInstance(equipment, EquipmentSlot.LeftHand);
                    rightItem = PlayerEquipmentUtility.GetInstance(equipment, EquipmentSlot.RightHand);
                    leftHand = FindHand(ref items, leftItem.DefinitionId, true);
                    rightHand = FindHand(ref items, rightItem.DefinitionId, false);
                }

                for (int i = 0; i < parts.Length; i++)
                {
                    PlayerVisualPart part = parts[i];
                    Entity visualEntity = part.VisualEntity;

                    if (!uvLookup.HasComponent(visualEntity) ||
                        !spriteIndexLookup.HasComponent(visualEntity) ||
                        !transformLookup.HasComponent(visualEntity) ||
                        !postTransformLookup.HasComponent(visualEntity) ||
                        !baseTransformLookup.HasComponent(visualEntity))
                    {
                        continue;
                    }

                    PlayerAnimationFrameBlob frameData =
                        new PlayerAnimationFrameBlob
                        {
                            PageIndex = -1
                        };

                    float4 normalUv = float4.zero;
                    float4 flame = float4.zero;
                    if (part.IsVisible)
                    {
                        int clipIndex = FindClip(
                            ref database,
                            part.Part,
                            part.AnimationId);

                        if (clipIndex >= 0)
                        {
                            ref PlayerAnimationClipBlob clip =
                                ref database.Clips[clipIndex];

                            int frame = clip.Loop
                                ? animation.ValueRO.Frame % clip.FrameCount
                                : math.min(
                                    animation.ValueRO.Frame,
                                    clip.FrameCount - 1);

                            frameData =
                                clip.Frames[
                                    direction * clip.FrameCount + frame];
                            bool leftTorch = part.Part is CharacterPart.LeftHandIgnitedTorch or CharacterPart.LeftHandIgnitedLargeTorch;
                            if ((leftTorch || part.Part is CharacterPart.RightHandIgnitedTorch or CharacterPart.RightHandIgnitedLargeTorch) &&
                                flameLookup.HasComponent(visualEntity))
                            {
                                var plainPart = part.Part switch
                                {
                                    CharacterPart.LeftHandIgnitedLargeTorch => CharacterPart.LeftHandLargeTorch,
                                    CharacterPart.RightHandIgnitedLargeTorch => CharacterPart.RightHandLargeTorch,
                                    _ => leftTorch ? CharacterPart.LeftHandTorch : CharacterPart.RightHandTorch
                                };
                                int plain = FindClip(ref database, plainPart, part.AnimationId);
                                if (plain >= 0)
                                {
                                    ref var stick = ref database.Clips[plain];
                                    if (frame < stick.FrameCount)
                                    {
                                        var sprite = stick.Frames[direction * stick.FrameCount + frame];
                                        if (sprite.PageIndex >= 0)
                                        {
                                            float2 anchor = frameData.LightPosition.xy;
                                            if (!frameData.OverrideLightPosition)
                                            {
                                                float height = collisionLookup.HasComponent(player) ? collisionLookup[player].Height : 2f;
                                                var auto = PlayerHeldLightPositionUtility.SpriteOffset((PlayerSpriteDirection)direction,
                                                    leftTorch ? EquipmentSlot.LeftHand : EquipmentSlot.RightHand, height);
                                                anchor = new float2(32, 25) + auto.xy * (98f / math.max(.001f, height));
                                            }
                                            flame = new float4(anchor + frameData.FlameOffset, leftTorch ? .17f : .73f,
                                                (leftTorch ? leftItem : rightItem).DurabilityFraction);
                                            sprite.ZIndex = frameData.ZIndex;
                                            frameData = sprite;
                                        }
                                    }
                                }
                            }
                            normalUv = new float4(frameData.Size, frameData.Offset);
                        }
                    }

                    bool visible =
                        part.IsVisible && frameData.PageIndex >= 0;
                    if (flameLookup.HasComponent(visualEntity))
                        flameLookup[visualEntity] = new PlayerHeldFlame { Value = visible ? flame : float4.zero };
                    if (normalUvLookup.HasComponent(visualEntity))
                        normalUvLookup[visualEntity] = new PlayerBodyNormalUv { Value = visible ? normalUv : float4.zero };

                    spriteIndexLookup[visualEntity] = new PlayerSpriteIndex
                    {
                        Value = visible ? frameData.PageIndex : 0
                    };

                    uvLookup[visualEntity] = new PlayerSpriteUv
                    {
                        Value = visible
                            ? frameData.UvScaleOffset
                            : float4.zero
                    };

                    PlayerVisualBaseTransform baseTransform =
                        baseTransformLookup[visualEntity];

                    float3 offset = visible
                        ? new float3(
                            frameData.Offset.x,
                            frameData.Offset.y,
                            0f)
                        : float3.zero;

                    float3 position = baseTransform.Position +
                        math.rotate(
                            baseTransform.Rotation,
                            offset * baseTransform.Scale);

                    // Match the preview's stable draw order when ZIndex is equal.
                    // Reserve five depth slots so ZIndex always takes priority.
                    position.z -=
                        ((float)frameData.ZIndex * LayerOrderCount +
                         GetLayerOrder(part.Part, leftHand, rightHand)) * LayerDepthStep;

                    transformLookup[visualEntity] = new LocalTransform
                    {
                        Position = position,
                        Rotation = baseTransform.Rotation,
                        Scale = 1f
                    };

                    float3 scale = visible
                        ? baseTransform.Scale * new float3(
                            frameData.Size.x,
                            frameData.Size.y,
                            1f)
                        : new float3(0f, 0f, baseTransform.Scale.z);

                    postTransformLookup[visualEntity] =
                        new PostTransformMatrix
                        {
                            Value = float4x4.Scale(scale)
                        };
                }
            }
        }

        private static ItemHandAnimationData FindHand(ref ItemLibraryBlob items, int id, bool left)
        {
            for (int i = 0; i < items.Items.Length; i++)
            {
                ref ItemData item = ref items.Items[i];
                if (item.Id == id && item.HasAnimation) return left ? item.LeftHand : item.RightHand;
            }
            return default;
        }

        private static int GetLayerOrder(CharacterPart part, ItemHandAnimationData left, ItemHandAnimationData right)
        {
            switch (part)
            {
                case CharacterPart.Body: return 0;
                case CharacterPart.LeftArm: return 1;
                case CharacterPart.RightArm: return 2;
            }
            // Same five layers as ResolveHand in the preview. New item parts
            // inherit their order from equipment configuration, not enum names.
            if (left.HasVisual && left.VisualPart == part) return 3;
            if (right.HasVisual && right.VisualPart == part) return 4;
            return 0;
        }

        private static void AdvancePlayback(
            ref PlayerAnimationData animation,
            ref PlayerAnimationClipBlob clip,
            float deltaTime)
        {
            if (animation.ClipId != clip.Id)
            {
                animation.ClipId = clip.Id;
                animation.Frame = 0;
                animation.ElapsedTime = 0f;
                return;
            }

            animation.Frame = math.clamp(
                animation.Frame,
                0,
                clip.FrameCount - 1);

            if (!clip.Loop && animation.Frame == clip.FrameCount - 1)
            {
                animation.ElapsedTime = 0f;
                return;
            }

            animation.ElapsedTime += deltaTime;

            while (animation.ElapsedTime >= clip.FrameDuration)
            {
                animation.ElapsedTime -= clip.FrameDuration;

                int nextFrame = animation.Frame + 1;

                if (nextFrame >= clip.FrameCount)
                {
                    if (clip.Loop)
                    {
                        nextFrame = 0;
                    }
                    else
                    {
                        animation.Frame = clip.FrameCount - 1;
                        animation.ElapsedTime = 0f;
                        break;
                    }
                }

                animation.Frame = nextFrame;
            }
        }

        private static int FindPart(
            DynamicBuffer<PlayerVisualPart> parts,
            CharacterPart characterPart)
        {
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i].Part == characterPart)
                    return i;
            }

            return -1;
        }

        private static int FindClip(
            ref PlayerAnimationLibraryBlob database,
            CharacterPart part,
            AnimationID id)
        {
            for (int i = 0; i < database.Clips.Length; i++)
            {
                ref PlayerAnimationClipBlob clip =
                    ref database.Clips[i];

                if (clip.Part == part && clip.Id == id)
                    return i;
            }

            return -1;
        }
    }
}
