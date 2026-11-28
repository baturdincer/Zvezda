namespace Zvezda
{
    /// <summary>A player's mission state as this machine can read it (the networked arrays), as a pure <see cref="MissionState"/> for the engine's checks.</summary>
    public static class MissionView
    {
        public static MissionTree TreeOf(PlayerAgent p) => p != null && p.Faction != null ? GameDatabase.Catalog.MissionTreeOf(p.Faction.id) : null;

        public static MissionState StateOf(PlayerAgent p, MissionTree tree)
        {
            var s = new MissionState(tree.Count);
            for (int i = 0; i < tree.Count; i++) { s.Status[i] = p.MissionStatus.Get(i); s.Progress[i] = p.MissionProgress.Get(i); s.StartedAt[i] = p.MissionStarted.Get(i); }
            return s;
        }
    }
}
