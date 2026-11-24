namespace Zvezda.Bot
{
    /// <summary>
    /// The computer opponent's missions (phase 11), with the same commands and the same rules (MissionEngine) a player has: it takes every reward that is waiting,
    /// then starts the missions of its personality's priority list (missionPriority, in order) while it has free slots. It never starts one the rules refuse
    /// (locked, closed by an earlier choice, the building that shows the tree missing) and does not try a failed mission again.
    /// </summary>
    public static class MissionManager
    {
        public static void Run(BotContext c)
        {
            var engine = c.V.MissionEngine; var state = c.V.MissionState;
            if (engine == null || state == null || c.P.missionPriority == null || c.P.missionPriority.Length == 0) return;
            bool ready = c.V.HasCompletedBuilding(c.V.Me, engine.Tree.Def.centerBuilding);
            if (!ready) return;
            foreach (var m in engine.Tree.Missions)
                if (state.Status[m.index] == MissionStatus.Completed)
                {
                    if (!c.Emit(new GameCommand { Kind = CommandKind.ClaimMission, A = m.index })) return;
                    return;                                               // one reward a round; the next round opens what it unlocked
                }
            int free = engine.Tree.Def.maxActive - state.CountIn(MissionStatus.Active);
            foreach (string id in c.P.missionPriority)
            {
                if (free <= 0) return;
                var m = engine.Tree.Get(id);
                if (m == null || state.Status[m.index] != MissionStatus.Available) continue;          // locked, closed, running, done - or failed: not again
                if (engine.CheckActivate(state, m.index, true) != null) continue;
                if (!c.Emit(new GameCommand { Kind = CommandKind.ActivateMission, A = m.index })) return;
                free--;
                return;                                                   // one start a round: the exclusions it causes show next round
            }
        }
    }
}
