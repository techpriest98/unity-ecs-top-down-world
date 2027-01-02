using Unity.Entities;

namespace Game.Items.Skills
{
    public sealed class PlanningAvailableCondition : ItemSkillCondition
    {
        // Keep the bindings visible until the construction system can handle them.
        public override bool Evaluate(EntityManager manager, Entity player, EquipmentSlot slot, int item)
            => false;
    }
}