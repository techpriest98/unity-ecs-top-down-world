using Game.Player;
using Game.World.Blocks;
using Game.World.Chunks;
using Game.World.Trees;
using Game.World.Interaction;
using Game.World.Rendering;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Game.Items.Skills
{
    public struct ConstructionSite : IBufferElementData
    {
        public float3 Surface;
        public int BlueprintId;
        public int DeliveredMask;

        // Large Torch requires one of each, in the order shown in the panel.
        public static readonly int[] TorchIngredients = { 12, 10, 16 };
        public bool Delivered(int row) => (DeliveredMask & (1 << row)) != 0;

        public static int FindHovered(EntityManager manager, Entity player)
        {
            if (!manager.HasBuffer<ConstructionSite>(player) || !manager.HasComponent<SelectedProjectedCell>(player)) return -1;
            var cell = manager.GetComponentData<SelectedProjectedCell>(player);
            if (!cell.IsValid || cell.IsCutSurface || cell.FaceType != ProjectedFaceType.Top ||
                !ProjectedCellInteractionUtility.TryGetPlacementPosition(cell, out var before)) return -1;
            var top = ProjectedCellInteractionUtility.GetTopSurfacePosition(cell, before);
            var sites = manager.GetBuffer<ConstructionSite>(player, true);
            for (int i = 0; i < sites.Length; i++)
                if (sites[i].BlueprintId == 13 && WorldObjectTargetUtility.Matches(sites[i].Surface, before, top.y)) return i;
            return -1;
        }

        public static bool TryDeposit(EntityManager manager, Entity player, EquipmentSlot slot, int item, bool commit)
        {
            int row = System.Array.IndexOf(TorchIngredients, item);
            int index = FindHovered(manager, player);
            if (row < 0 || index < 0 || !manager.HasBuffer<PlayerEquipmentSlot>(player)) return false;
            var sites = manager.GetBuffer<ConstructionSite>(player);
            var site = sites[index];
            if (site.Delivered(row)) return false;
            var slots = manager.GetBuffer<PlayerEquipmentSlot>(player);
            for (int i = 0; i < slots.Length; i++)
            {
                var hand = slots[i];
                if (hand.Slot != slot || hand.Instance.DefinitionId != item) continue;
                if (!commit) return true;
                site.DeliveredMask |= 1 << row;
                bool complete = site.DeliveredMask == (1 << TorchIngredients.Length) - 1;
                if (complete)
                {
                    using var library = manager.CreateEntityQuery(ComponentType.ReadOnly<ItemDefinitionReference>());
                    if (!manager.HasBuffer<WorldItemThrowRequest>(player) || library.CalculateEntityCount() != 1 ||
                        !ItemDefinitionReference.TryGet(manager.GetBuffer<ItemDefinitionReference>(library.GetSingletonEntity(), true),
                            site.BlueprintId, out var definition)) return false;
                    const float radius = .08f;
                    manager.GetBuffer<WorldItemThrowRequest>(player).Add(new WorldItemThrowRequest { Item = new WorldItem {
                        Instance = new ItemInstance { DefinitionId = definition.Id, Durability = definition.MaxDurability, MaxDurability = definition.MaxDurability },
                        Grounded = true, Gravity = 9.81f, CollisionRadius = radius, Position = site.Surface + new float3(0, radius, 0) } });
                    sites.RemoveAtSwapBack(index);
                    if (definition.Id == 13)
                        manager.World.GetExistingSystemManaged<Game.World.Saving.WorldStateSystem>()?.RecordDiscovery(13);
                }
                else sites[index] = site;
                hand.Instance = default;
                slots[i] = hand;
                return true;
            }
            return false;
        }
    }

    [CreateAssetMenu(menuName = "Game/Items/Skills/Actions/Construction Site")]
    public sealed class ConstructionSiteAction : ItemSkillAction
    {
        public bool Clear;
        public ItemDefinition Blueprint;

        public bool TryApply(EntityManager manager, Entity player, EquipmentSlot slot, int item)
        {
            if (!manager.HasBuffer<ConstructionSite>(player) ||
                !manager.HasComponent<SelectedProjectedCell>(player) ||
                PlayerEquipmentUtility.GetItem(manager.GetBuffer<PlayerEquipmentSlot>(player, true), slot) != item)
                return false;

            var cell = manager.GetComponentData<SelectedProjectedCell>(player);
            if (!cell.IsValid || cell.IsCutSurface || cell.FaceType != ProjectedFaceType.Top ||
                cell.BlockId == BlockId.OceanWater || cell.BlockId == BlockId.RiverWater ||
                !ProjectedCellInteractionUtility.TryGetPlacementPosition(cell, out var before)) return false;

            var surface = ProjectedCellInteractionUtility.GetTopSurfacePosition(cell, before);
            var sites = manager.GetBuffer<ConstructionSite>(player);
            for (int i = 0; i < sites.Length; i++)
            {
                if (!WorldObjectTargetUtility.Matches(sites[i].Surface, before, surface.y)) continue;
                if (!Clear) return false;
                sites.RemoveAtSwapBack(i);
                return true;
            }

            var selection = PlayerEquipmentUtility.GetInstance(manager.GetBuffer<PlayerEquipmentSlot>(player, true), slot).PlacementSelection;
            if (selection.Kind == PlacementSelectionKind.Structure && (Blueprint == null || selection.Id != Blueprint.Id))
                return false;
            if (Clear || Blueprint == null || !Blueprint.IsStructure ||
                !RubedoPlacementUtility.CanSpawn(manager, player,
                    new ItemPlacementSelection { Kind = PlacementSelectionKind.Structure, Id = Blueprint.Id }, before))
                return false;

            using var query = manager.CreateEntityQuery(ComponentType.ReadOnly<WorldItem>());
            using var items = query.ToComponentDataArray<WorldItem>(Allocator.Temp);
            foreach (var other in items)
                if (other.Grounded && WorldObjectTargetUtility.Matches(other.Position - new float3(0, other.CollisionRadius, 0), before, surface.y))
                    return false;

            using var treeQuery = manager.CreateEntityQuery(ComponentType.ReadOnly<ChunkComponent>(), ComponentType.ReadOnly<ChunkTree>());
            using var chunks = treeQuery.ToEntityArray(Allocator.Temp);
            foreach (var chunk in chunks)
            {
                if (math.any(manager.GetComponentData<ChunkComponent>(chunk).Coordinate != cell.ChunkCoordinate)) continue;
                foreach (var tree in manager.GetBuffer<ChunkTree>(chunk, true))
                    if (tree.Id != 0 && WorldObjectTargetUtility.Matches(tree.Position, before, surface.y))
                        return false;
            }

            sites.Add(new ConstructionSite { Surface = surface, BlueprintId = Blueprint.Id });
            return true;
        }

        public override void Execute(EntityManager manager, Entity player, EquipmentSlot slot, int item)
            => TryApply(manager, player, slot, item);
    }
}
