namespace Zvezda
{
    /// <summary>Reads an entity into the plain struct the pure support rules (SupportRules in Sim) work on.</summary>
    public static class SupportAdapter
    {
        public static SupportTarget Of(Entity e)
        {
            if (e == null || !e.Alive || e is ResourceNode) return default;
            var t = new SupportTarget { exists = true, owner = e.OwnerIndex, armorClass = e.ArmorClass, hp = e.Hp, maxHp = e.MaxHp };
            if (e is BuildingEntity b)
            {
                t.isBuilding = true; t.completed = b.Completed; t.cost = b.Def.CostSet;
                t.isHq = b.Def.IsHeadquarters && !b.Def.buildable;
            }
            else if (e is UnitEntity u) t.cost = u.Def.CostSet;
            return t;
        }
    }
}
