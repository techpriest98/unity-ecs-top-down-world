using Unity.Entities;

namespace Game.Items.Skills
{
    public sealed class DepositMaterialAction : ItemSkillAction
    {
        public bool Deposit(EntityManager manager, Entity player, EquipmentSlot hand, int item)
            => ConstructionSite.TryDeposit(manager, player, hand, item, true);

        public override void Execute(EntityManager manager, Entity player, EquipmentSlot hand, int item)
            => Deposit(manager, player, hand, item);
    }
}
