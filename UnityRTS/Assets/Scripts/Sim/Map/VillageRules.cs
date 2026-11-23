using System;

namespace Zvezda
{
    /// <summary>
    /// Pure rules of the neutral villages (map.json "village"): who may take one by paying the tribute. The host's CommandProcessor, the UI (to grey the
    /// button out) and the tests all go through here; a null result means "legal", otherwise the string says why not (the usual convention).
    /// </summary>
    public static class VillageRules
    {
        /// <param name="payer">the player who pays</param>
        /// <param name="owner">who owns the village now (-1 = nobody)</param>
        /// <param name="payerUnitInRange">one of the payer's units is within the tribute range of the village</param>
        /// <param name="ownersUnitNear">a unit of the CURRENT owner is within the hold range (a defended village cannot be bought away from him)</param>
        public static string CheckTribute(int payer, int owner, bool payerUnitInRange, bool ownersUnitNear, ResourceSet cost, Budget budget)
        {
            if (payer < 0) return "No player";
            if (owner == payer) return "That village is already yours";
            if (!payerUnitInRange) return "Bring one of your units next to the village first";
            if (owner >= 0 && ownersUnitNear) return "The village is defended: its owner has units next to it";
            if (!budget.CanAfford(cost)) return "Insufficient resources";
            return null;
        }

        /// <summary>The amounts a village gives its owner every interval, as a resource set.</summary>
        public static ResourceSet Yield(VillageDef def, GameCatalog catalog) => ResourceSet.From(def.yield, catalog.ResourceCount, catalog.ResourceIndex, "village yield");

        public static ResourceSet TributeCost(VillageDef def, GameCatalog catalog) => ResourceSet.From(def.tributeCost, catalog.ResourceCount, catalog.ResourceIndex, "village tribute");
    }
}
