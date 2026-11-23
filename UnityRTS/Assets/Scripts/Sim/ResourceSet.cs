using System;
using System.Collections.Generic;

namespace Zvezda
{
    /// <summary>
    /// An amount of every resource, indexed by the resource's position in resources.json. Replaces the old
    /// three-field Cost: a fourth resource needs no new field, only a new line in the JSON file.
    /// </summary>
    public sealed class ResourceSet
    {
        readonly int[] amounts;

        public ResourceSet(int count) { amounts = new int[count]; }

        public int Count => amounts.Length;
        public int this[int resource] { get => amounts[resource]; set => amounts[resource] = value; }

        public bool IsFree { get { foreach (int a in amounts) if (a != 0) return false; return true; } }

        public ResourceSet Clone() { var c = new ResourceSet(amounts.Length); Array.Copy(amounts, c.amounts, amounts.Length); return c; }

        public ResourceSet Times(int n)
        {
            var r = new ResourceSet(amounts.Length);
            for (int i = 0; i < amounts.Length; i++) r.amounts[i] = amounts[i] * n;
            return r;
        }

        /// <summary>True when this stock covers `cost` in every resource.</summary>
        public bool CanAfford(ResourceSet cost)
        {
            for (int i = 0; i < amounts.Length; i++) if (cost.amounts[i] > amounts[i]) return false;
            return true;
        }

        public void Spend(ResourceSet cost) { for (int i = 0; i < amounts.Length; i++) amounts[i] -= cost.amounts[i]; }
        public void Add(ResourceSet other) { for (int i = 0; i < amounts.Length; i++) amounts[i] += other.amounts[i]; }

        public bool SameAs(ResourceSet other)
        {
            if (other == null || other.amounts.Length != amounts.Length) return false;
            for (int i = 0; i < amounts.Length; i++) if (amounts[i] != other.amounts[i]) return false;
            return true;
        }

        /// <summary>A sparse JSON cost as a set. Unknown resource ids are an error, not silently free.</summary>
        public static ResourceSet From(ResourceAmount[] list, int count, Func<string, int> indexOf, string owner)
        {
            var set = new ResourceSet(count);
            if (list == null) return set;
            foreach (var e in list)
            {
                int i = indexOf(e.id);
                if (i < 0) throw new InvalidOperationException(owner + ": cost names unknown resource '" + e.id + "'");
                set.amounts[i] += e.amount;
            }
            return set;
        }

        /// <summary>"120 steel, 80 coal" in resource order, or "free".</summary>
        public string Describe(IList<string> resourceIds)
        {
            var parts = new List<string>();
            for (int i = 0; i < amounts.Length; i++) if (amounts[i] > 0) parts.Add(amounts[i] + " " + resourceIds[i]);
            return parts.Count == 0 ? "free" : string.Join(", ", parts);
        }

        public override string ToString() => string.Join("/", amounts);
    }

    /// <summary>Running stockpile used while checking one or several purchases in sequence.</summary>
    public sealed class Budget
    {
        public readonly ResourceSet stock;
        public int popFree;

        public Budget(ResourceSet stock, int popFree) { this.stock = stock; this.popFree = popFree; }

        public bool CanAfford(ResourceSet cost) => stock.CanAfford(cost);
        public void Spend(ResourceSet cost) => stock.Spend(cost);
    }
}
