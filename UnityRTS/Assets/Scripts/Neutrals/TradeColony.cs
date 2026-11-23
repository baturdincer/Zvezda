using Fusion;
using UnityEngine;

namespace Zvezda
{
    /// <summary>
    /// A neutral trade colony: a harbour or railway halt at a fixed place from the map seed, equally far from every player. It does nothing yet:
    /// phase 10 makes it the partner of trade convoys. It can be seen, found, selected and named to the AI; it cannot be attacked or owned.
    /// </summary>
    public class TradeColony : Entity
    {
        public static ColonyDef Def => GameDatabase.Map.colony;
        public override string ArmorClass => "building";
        public override float Radius => Def.size * 0.5f + 0.5f;
        public override float Sight => 0f;
        public override string DisplayName => "Trade Colony";
        public override string TypeId => "trade_colony";
        public string Zone => GameDatabase.ZoneAt(transform.position).id;

        public void Init(int entityId, int spotIndex, Vector3 pos)
        {
            EntityId = entityId; TypeIndex = spotIndex; OwnerIndex = -1; NetPos = pos;
            MaxHp = Def.hp; Hp = Def.hp;
        }

        protected override void BuildVisual()
        {
            if (ModelLibrary.Spawn(visualRoot.transform, "trade_colony", TeamColor) != null) return;
            Visuals.Part(visualRoot.transform, PrimitiveType.Cube, new Vector3(0f, 0.6f, 0f), new Vector3(2.6f, 1.2f, 2.0f), new Color(0.75f, 0.75f, 0.72f));
            Visuals.Part(visualRoot.transform, PrimitiveType.Cube, new Vector3(0f, 1.3f, 0f), new Vector3(2.8f, 0.2f, 2.2f), new Color(0.2f, 0.35f, 0.6f));
        }

        public override void ApplyDamage(float amount, Entity attacker) { }
    }
}
