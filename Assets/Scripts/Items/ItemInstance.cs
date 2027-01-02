namespace Game.Items
{
    // Mutable state of ONE item. Copy/move this value when transferring the item,
    // never reconstruct it from ItemDefinition unless spawning a new instance.
    [System.Serializable]
    public struct ItemInstance
    {
        public int DefinitionId;
        public float Durability;
        public float MaxDurability;
        public float DurabilityFraction => MaxDurability > 0f
            ? Unity.Mathematics.math.saturate(Durability / MaxDurability) : 0f;
        public float DurabilityElapsed;
        public ItemPlacementSelection PlacementSelection;
        public BlockPlacementMode PlacementMode;
    }

    public enum PlacementSelectionKind : byte
    {
        None,
        Block,
        Decoration,
        Item,
        Structure
    }

    [System.Serializable]
    public struct ItemPlacementSelection
    {
        public PlacementSelectionKind Kind;
        public int Id;
    }
}
