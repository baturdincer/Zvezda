using Fusion;
using UnityEngine;

namespace Zvezda
{
    /// <summary>A finite steel, coal or oil deposit. Neutral; removed when exhausted.</summary>
    public class ResourceNode : Entity
    {
        [Networked] public int Amount { get; set; }

        public ResourceType ResourceType => (ResourceType)TypeIndex;
        public override string ArmorClass => "none";
        public override float Radius => 1.1f;
        public override float Sight => 0f;
        public override string DisplayName => ResourceType + " deposit";
        public override string TypeId => GameDatabase.ResourceIds[TypeIndex];

        public void Init(int entityId, ResourceType type, int amount, Vector3 pos)
        {
            EntityId = entityId; TypeIndex = (int)type; OwnerIndex = -1; NetPos = pos;
            Amount = amount; Hp = 1f; MaxHp = 1f;
        }

        protected override void BuildVisual() => Visuals.BuildResourceNode(visualRoot.transform, ResourceType);

        /// <summary>Host only: removes up to `wanted` units and returns how much was actually taken.</summary>
        public int Take(int wanted)
        {
            if (!HasStateAuthority || !Alive) return 0;
            int taken = Mathf.Min(wanted, Amount);
            Amount -= taken;
            if (Amount <= 0) Kill();
            return taken;
        }

        public override void ApplyDamage(float amount, Entity attacker) { }   // deposits cannot be attacked
    }
}
