using Fusion;
using UnityEngine;

namespace Zvezda
{
    /// <summary>
    /// A neutral trade colony: a harbour or railway halt at a fixed place from the map seed, equally far from every player. Since phase 10 it is the partner of
    /// trade caravans: it buys the goods its kind wants (trade.json) at a multiple of the base price that falls as it fills up with them and recovers with time.
    /// It cannot be attacked or owned. The host keeps the room it has left for each good and replicates it; the host also remembers which players have found it.
    /// </summary>
    public class TradeColony : Entity
    {
        [Networked, Capacity(TradeBook.MaxDemand)] public NetworkArray<int> Room => default;

        public static ColonyDef Def => GameDatabase.Map.colony;
        public override string ArmorClass => "building";
        public override float Radius => Def.size * 0.5f + 0.5f;
        public override float Sight => 0f;
        public override string DisplayName => Kind != null ? Kind.name : "Trade Colony";
        public override string TypeId => "trade_colony";
        public string Zone => GameDatabase.ZoneAt(transform.position).id;

        /// <summary>The kind from trade.json: colonies of one orbit (one per player) are alike, so every player has one of each kind at the same distance.</summary>
        public int KindIndex
        {
            get
            {
                var g = GameDatabase.Catalog.Generated;
                return g != null && TypeIndex >= 0 && TypeIndex < g.Colonies.Length ? g.Colonies[TypeIndex].Orbit : TypeIndex;
            }
        }
        public ColonyKindDef Kind => GameDatabase.Catalog.Trade?.Kind(KindIndex);

        float[] room;
        float seenTimer;
        int discovered;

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

        // ---- room for goods ---------------------------------------------------------------------------------------------------
        /// <summary>How many more units of a good (trade index) the colony will take at a good price; 0 for a good it does not buy.</summary>
        public float DemandLeft(int tradable)
        {
            var kind = Kind;
            int slot = kind != null ? TradeBook.DemandSlot(kind, tradable) : -1;
            return slot < 0 ? 0f : Room.Get(slot);
        }

        /// <summary>Host: a delivery fills part of the room.</summary>
        public void Deliver(int tradable, int units)
        {
            var kind = Kind;
            int slot = kind != null ? TradeBook.DemandSlot(kind, tradable) : -1;
            if (slot < 0 || !HasStateAuthority) return;
            EnsureRoom(kind);
            room[slot] = Mathf.Max(0f, room[slot] - units);
            Room.Set(slot, Mathf.RoundToInt(room[slot]));
        }

        void EnsureRoom(ColonyKindDef kind)
        {
            if (room != null) return;
            room = new float[TradeBook.MaxDemand];
            for (int i = 0; i < kind.demand.Length; i++) { room[i] = kind.stockCap; Room.Set(i, Mathf.RoundToInt(kind.stockCap)); }
        }

        /// <summary>Host: has this player found the colony (one of their units or buildings has been near enough to see it)?</summary>
        public bool DiscoveredBy(int player) => player >= 0 && player < 31 && (discovered & (1 << player)) != 0;

        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority || !Alive || !World.IsPlaying) return;
            var kind = Kind;
            if (kind == null) return;
            EnsureRoom(kind);
            float dt = Runner.DeltaTime;
            for (int i = 0; i < kind.demand.Length; i++)
            {
                float before = room[i];
                room[i] = MarketSim.Regen(kind, room[i], dt);
                int whole = Mathf.RoundToInt(room[i]);
                if (whole != Room.Get(i) && Mathf.Abs(room[i] - before) > 0f) Room.Set(i, whole);
            }
            seenTimer -= dt;
            if (seenTimer > 0f) return;
            seenTimer = 0.5f;
            foreach (var p in World.Players)
            {
                if (p == null || !p.IsSpawned || p.PlayerIndex < 0 || p.PlayerIndex > 30 || DiscoveredBy(p.PlayerIndex)) continue;
                if (World.IsVisibleTo(p.PlayerIndex, transform.position)) discovered |= 1 << p.PlayerIndex;
            }
        }
    }
}
