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
        [Networked] public int Steel { get; set; }
        [Networked] public int Coal { get; set; }
        [Networked] public int Oil { get; set; }
        [Networked] public int Pop { get; set; }
        [Networked] public int PopCap { get; set; }
        [Networked] public int TechMask { get; set; }
        [Networked] public int Defeated { get; set; }

        public bool IsSpawned { get; private set; }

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
        public void Spend(Cost c) { Steel -= c.steel; Coal -= c.coal; Oil -= c.oil; }

        public void AddResource(ResourceType type, int amount)
        {
            if (type == ResourceType.Steel) Steel += amount;
            else if (type == ResourceType.Coal) Coal += amount;
            else Oil += amount;
        }

        public int Stock(ResourceType type) => type == ResourceType.Steel ? Steel : type == ResourceType.Coal ? Coal : Oil;

        public void CompleteTech(TechDef tech)
        {
            TechMask |= 1 << tech.index;
            if (tech.effectType == "hp_bonus")
            {
                foreach (var u in World.Units)
                {
                    if (!u.Alive || u.OwnerIndex != PlayerIndex) continue;
                    if (tech.effectTarget != u.Def.id && tech.effectTarget != u.Def.armorClass) continue;
                    float ratio = u.Hp / u.MaxHp;
                    u.MaxHp = u.Def.hp * GameRules.HpMultiplier(this, u.Def);
                    u.Hp = u.MaxHp * ratio;
                }
            }
            RPC_Notify("RESEARCH_COMPLETED|" + tech.name);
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

        [Rpc(RpcSources.StateAuthority, RpcTargets.InputAuthority)]
        public void RPC_Notify(string message)
        {
            int bar = message.IndexOf('|');
            string type = bar > 0 ? message.Substring(0, bar) : "INFO";
            string detail = bar > 0 ? message.Substring(bar + 1) : message;
            GameEvents.Add(type, "", detail);
            GameEvents.Toast(type == "COMMAND_REJECTED" ? "Rejected: " + detail : detail);
        }
    }
}
