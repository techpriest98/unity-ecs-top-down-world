using Unity.Entities;

namespace Game.Items.Skills
{
    public sealed class SiteNeedsItemCondition : ItemSkillCondition
    {
        public override bool Evaluate(EntityManager manager, Entity player, EquipmentSlot slot, int item)
            => ConstructionSite.TryDeposit(manager, player, slot, item, false);
    }
}
