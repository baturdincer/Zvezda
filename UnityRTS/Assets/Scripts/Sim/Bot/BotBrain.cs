using System;
using System.Collections.Generic;

namespace Zvezda.Bot
{
    /// <summary>
    /// The computer opponent's decision core. Pure C#: it reads an IWorldView (only what its own units see) and returns
    /// GameCommands - the same commands a player sends. It cannot act any other way; the game executes them through the
    /// host's CommandProcessor, so every rule applies to it exactly as to a human. No resource bonuses, no hidden knowledge.
    /// </summary>
    public sealed class BotBrain
    {
        public readonly BotPersonality Personality;
        public readonly BotMemory Memory = new BotMemory();
        public readonly MilitaryState Military = new MilitaryState();
        public int CommandsIssued { get; private set; }
        /// <summary>Match time at which the next decision is due: callers skip building a view before that.</summary>
        public float NextDecisionAt => nextDecision;

        readonly Random rng;
        readonly BotContext ctx = new BotContext();
        float nextDecision, lastTick = -1f, tokens;

        public BotBrain(BotPersonality personality, int seed)
        {
            Personality = personality;
            rng = new Random(seed);
            tokens = personality.commandBurst;
        }

        /// <summary>Thinks if it is time to (the personality's decision interval) and returns the commands to execute now; empty otherwise.</summary>
        public IReadOnlyList<GameCommand> Tick(IWorldView v)
        {
            ctx.Out.Clear();
            if (v.Time < nextDecision) return ctx.Out;
            float dt = lastTick < 0f ? Personality.decisionInterval : v.Time - lastTick;
            lastTick = v.Time;
            nextDecision = v.Time + Personality.decisionInterval;
            tokens = Math.Min(Personality.commandBurst, tokens + dt * Personality.commandsPerSecond);   // may start negative after an urgent order

            ctx.V = v; ctx.P = Personality; ctx.Memory = Memory; ctx.Rng = rng; ctx.Tokens = tokens;
            ctx.Budget = new Budget(v.Stock.Clone(), v.PopCap - v.Pop);
            ctx.PlannedQueue.Clear(); ctx.Claimed.Clear(); ctx.BuildsThisRound = 0;
            ctx.Partition();
            Memory.Update(v);

            ctx.ApplyReserve();                          // currency held back for the next structure step
            MilitaryManager.Run(ctx, Military);          // defending comes first
            EconomyManager.Run(ctx);
            ProductionManager.Run(ctx);
            ctx.ReleaseReserve();
            BuildManager.Run(ctx);                       // may build with the held-back money, and decides what to hold back next
            ctx.ApplyReserve();
            VillageManager.Run(ctx);                     // only with currency beyond what the structure steps hold back
            MissionManager.Run(ctx);                     // takes rewards, starts the next missions of its list
            TradeManager.Run(ctx);                       // sells a surplus, keeps one caravan on a road
            ResearchManager.Run(ctx);
            ScoutManager.Run(ctx);
            ctx.ReleaseReserve();

            tokens = ctx.Tokens;
            CommandsIssued += ctx.Out.Count;
            return ctx.Out;
        }
    }

    /// <summary>The difficulty levels, in menu order.</summary>
    public static class Difficulty
    {
        public static readonly string[] Ids = { "easy", "normal", "hard" };
        public static readonly string[] Names = { "Easy", "Normal", "Hard" };
        public static string PersonalityId(string factionId, string difficultyId) => factionId + "_" + difficultyId;
    }
}
