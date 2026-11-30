using System.Collections.Generic;
using UnityEngine;

namespace Zvezda.AI
{
    /// <summary>
    /// The second step of a two-step plan ("build a Kolkhoz, then put the workers on grain"). When a plan is approved, an action that needs a building
    /// which an earlier action of the same plan builds is not refused: it is parked here and carried out when that building is finished.
    ///
    /// When the building is finished the action goes through exactly the same road as every other one: a fresh GameActionValidator against the state
    /// NOW, then a GameCommand, then the host's CommandProcessor. Nothing is executed ahead of its prerequisite, and a stale order can still be refused.
    /// </summary>
    public static class AiDeferredActions
    {
        public enum State { Waiting, Sent, Refused, Expired }

        public class Item
        {
            public int PlayerIndex;
            public AiAction Action;
            public string WaitsFor;                 // building id
            public int Index;                       // position in the plan
            public float AddedAt;
            public State Status = State.Waiting;
            public string Reason = "";
        }

        /// <summary>The order that builds it has a few seconds to put the construction site up before "nothing is being built" counts.</summary>
        const float Grace = 20f;
        /// <summary>A waiting order is dropped after this many seconds (the match goes on without it).</summary>
        const float MaxWait = 900f;

        public static readonly List<Item> Items = new List<Item>();

        public static Item Add(PlayerAgent player, AiAction action, string waitsFor, int index)
        {
            var item = new Item { PlayerIndex = player.PlayerIndex, Action = action, WaitsFor = waitsFor, Index = index, AddedAt = Time.time };
            Items.Add(item);
            return item;
        }

        public static void Clear() => Items.Clear();

        public static string BuildingName(string id)
        {
            var def = GameDatabase.Building(id);
            return def != null ? def.name : id;
        }

        /// <summary>Called every frame by the commander panel: runs the orders whose building is finished, drops the ones that can never run.</summary>
        public static void Tick(PlayerAgent player, FogOfWar fog)
        {
            if (Items.Count == 0 || player == null) return;
            if (!World.IsPlaying) { Items.Clear(); return; }
            foreach (var item in Items)
            {
                if (item.Status != State.Waiting || item.PlayerIndex != player.PlayerIndex) continue;
                float waited = Time.time - item.AddedAt;
                if (GameRules.HasCompletedBuilding(item.PlayerIndex, item.WaitsFor))
                {
                    var outcome = AiPlanExecutor.ExecuteOne(item.Action, player, fog);
                    item.Status = outcome.ok ? State.Sent : State.Refused;
                    item.Reason = outcome.reason;
                    if (!outcome.ok) GameEvents.Add("COMMAND_REJECTED", "", "AI action " + (item.Index + 1) + " (after the " + BuildingName(item.WaitsFor) + "): " + outcome.reason);
                }
                else if (waited > MaxWait || (waited > Grace && !AnyOwn(item.PlayerIndex, item.WaitsFor)))
                {
                    item.Status = State.Expired;
                    item.Reason = "the " + BuildingName(item.WaitsFor) + " was not finished (destroyed or never built)";
                    GameEvents.Add("COMMAND_REJECTED", "", "AI action " + (item.Index + 1) + " not sent: " + item.Reason);
                }
            }
            Items.RemoveAll(i => i.Status != State.Waiting && Time.time - i.AddedAt > 600f);
        }

        /// <summary>True while the player has such a building at all, finished or still under construction.</summary>
        static bool AnyOwn(int owner, string buildingId)
        {
            foreach (var b in World.Buildings)
                if (b.Alive && b.OwnerIndex == owner && b.Def.id == buildingId) return true;
            return false;
        }
    }
}
