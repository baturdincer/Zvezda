using Fusion;
using UnityEngine;

namespace Zvezda
{
    /// <summary>
    /// One per player. Holds that player's replicated economy and is the ONLY entry point for
    /// gameplay commands: UI clicks and approved AI directives both end up in RPC_Command, which
    /// runs on the host and goes through CommandProcessor.
    ///
    /// The RPC source is restricted to the object's input authority, so the host derives the
    /// sender's identity from the network object itself - a client cannot issue commands for
    /// another player by editing a payload.
    /// </summary>
    public class PlayerAgent : NetworkBehaviour
    {
        public static PlayerAgent Local;

        [Networked] public int PlayerIndex { get; set; }
        [Networked] public int Pop { get; set; }
        [Networked] public int PopCap { get; set; }
        [Networked] public int Defeated { get; set; }
        /// <summary>Index of the player's bloc in factions.json; chosen before the match starts (RPC_ChooseFaction).</summary>
        [Networked] public int FactionIndex { get; set; }
        /// <summary>1 once the player has confirmed the bloc and is ready for the match to start.</summary>
        [Networked] public int Ready { get; set; }
        /// <summary>1 for the computer opponent: it has no input authority and its commands come from the BotController on the host.</summary>
        [Networked] public int IsBot { get; set; }

        // Stockpile per resource (index = position in resources.json) and researched-technology bits (32 per word).
        // Fixed-capacity Fusion arrays: the capacities are GameLimits, checked against the data when it loads.
        [Networked, Capacity(GameLimits.MaxResources)] public NetworkArray<int> Stocks => default;
        [Networked, Capacity(GameLimits.TechWords)] public NetworkArray<int> TechBits => default;
        // Mission tree of the player's bloc (phase 11): status (MissionStatus), progress and activation time (whole seconds of match time) per mission index.
        // Only the owner's screen and the owner's AI snapshot ever read them.
        [Networked, Capacity(GameLimits.MaxMissions)] public NetworkArray<int> MissionStatus => default;
        [Networked, Capacity(GameLimits.MaxMissions)] public NetworkArray<int> MissionProgress => default;
        [Networked, Capacity(GameLimits.MaxMissions)] public NetworkArray<int> MissionStarted => default;

        public bool IsSpawned { get; private set; }
        bool choiceSent;

        public FactionDef Faction => GameDatabase.FactionAt(FactionIndex);

        public override void Spawned()
        {
            GameDatabase.EnsureLoaded();
            IsSpawned = true;
            World.Players.Add(this);
            if (HasInputAuthority) Local = this;
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            IsSpawned = false;
            World.Players.Remove(this);
            if (Local == this) Local = null;
        }

        // ---- economy (host only) --------------------------------------------------------------
        public void Spend(ResourceSet c)
        {
            for (int i = 0; i < c.Count; i++) Stocks.Set(i, Stocks.Get(i) - c[i]);
        }

        public void AddResource(int resource, int amount) => Stocks.Set(resource, Stocks.Get(resource) + amount);

        public int Stock(int resource) => Stocks.Get(resource);

        /// <summary>Host only: gives the player the starting stockpile.</summary>
        public void SetStock(ResourceSet set)
        {
            for (int i = 0; i < set.Count; i++) Stocks.Set(i, set[i]);
        }

        /// <summary>A copy of the stockpile as a ResourceSet.</summary>
        public ResourceSet StockSet()
        {
            var set = GameDatabase.Catalog.NewResourceSet();
            for (int i = 0; i < set.Count; i++) set[i] = Stocks.Get(i);
            return set;
        }

        public bool HasTech(int techIndex) => TechFlags.Has(new NetSlots(TechBits), techIndex);

        public void CompleteTech(TechDef tech)
        {
            TechFlags.Set(new NetSlots(TechBits), tech.index);
            if (tech.effectType == "hp_bonus")
            {
                foreach (var u in World.Units)
                {
                    if (!u.Alive || u.OwnerIndex != PlayerIndex) continue;
                    if (!tech.Targets(u.Def.id, u.Def.armorClass)) continue;
                    float ratio = u.Hp / u.MaxHp;
                    u.MaxHp = u.Def.hp * GameRules.HpMultiplier(this, u.Def);
                    u.Hp = u.MaxHp * ratio;
                }
            }
            RPC_Notify("RESEARCH_COMPLETED|" + tech.name);
        }

        // ---- bloc selection (before the match) --------------------------------------------------------
        // The choice travels as an RPC after the player object exists, not as a connection token: it needs nothing from
        // the Fusion connection handshake. The player object is born with the default bloc (index 0); the bloc picked in
        // the menu is sent once the object is ready, and can be changed until both players are ready.
        void Update()
        {
            if (choiceSent || !IsSpawned || !HasInputAuthority) return;
            choiceSent = true;
            var net = ZvezdaNetwork.Instance;
            RPC_ChooseFaction(net != null ? net.PreferredFaction : 0);
            if (net != null && net.IsSingle) RPC_SetReady(1);          // against the computer there is nobody to wait for
        }

        /// <summary>Local player only: picks a bloc (and un-readies, so the other side sees the change before the match starts).</summary>
        public void ChooseFaction(int index) { if (HasInputAuthority) RPC_ChooseFaction(index); }

        public void SetReady(bool ready) { if (HasInputAuthority) RPC_SetReady(ready ? 1 : 0); }

        /// <summary>Gives up the match. Where this machine is the authority (single player, host) it acts at once; otherwise it asks the host.</summary>
        public void Surrender()
        {
            if (!HasInputAuthority) return;
            if (HasStateAuthority) { if (World.Match != null) World.Match.OnSurrender(PlayerIndex); }
            else RPC_Surrender();
        }

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        public void RPC_Surrender()
        {
            if (World.Match != null) World.Match.OnSurrender(PlayerIndex);
        }

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        public void RPC_ChooseFaction(int index)
        {
            // Host: only before the match starts, and only a bloc that exists.
            if (World.Match == null || World.Match.Phase != MatchState.PhaseWaiting) return;
            if (!FactionRules.IsValidChoice(index, GameDatabase.Factions.Length)) { RPC_Notify("COMMAND_REJECTED|Unknown bloc"); return; }
            FactionIndex = index;
            Ready = 0;
        }

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        public void RPC_SetReady(int ready)
        {
            if (World.Match == null || World.Match.Phase != MatchState.PhaseWaiting) return;
            Ready = ready != 0 ? 1 : 0;
        }

        // ---- commands -------------------------------------------------------------------------
        /// <summary>Local player only: sends a command to the host.</summary>
        public void Send(GameCommand command)
        {
            if (!HasInputAuthority) return;
            RPC_Command(command.Encode());
        }

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        public void RPC_Command(string payload)
        {
            // Runs on the host. `this` is the sender's own PlayerAgent, enforced by RpcSources.InputAuthority.
            if (!GameCommand.TryDecode(payload, out var command)) { RPC_Notify("COMMAND_REJECTED|Malformed command"); return; }
            string error = CommandProcessor.Execute(Runner, this, command);
            if (error != null) RPC_Notify("COMMAND_REJECTED|" + command.Kind + ": " + error);
        }

        /// <summary>Host: tells the player about a trade (market, finished route, lost caravan). The computer opponent has nobody to tell.</summary>
        public void NotifyTrade(string type, string text)
        {
            if (IsBot != 0 || !HasStateAuthority) return;
            RPC_Notify(type + "|" + text);
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.InputAuthority)]
        public void RPC_Notify(string message)
        {
            int bar = message.IndexOf('|');
            string type = bar > 0 ? message.Substring(0, bar) : "INFO";
            string detail = bar > 0 ? message.Substring(bar + 1) : message;
            if (type == "ENEMY_DESTROYED") { GameEvents.RecordKill(); return; }          // counted for the AI's picture of the situation; no toast, no list entry
            GameEvents.Add(type, "", detail);
            GameEvents.Toast(type == "COMMAND_REJECTED" ? "Rejected: " + detail : detail);
        }
    }
}
