using Fusion;
using UnityEngine;
using Zvezda.Bot;

namespace Zvezda
{
    /// <summary>
    /// Runs the computer opponent on the machine that is the authority (single player: this machine). Every decision interval
    /// it builds the bot's view, asks the decision core for commands and executes each through CommandProcessor.Execute - the
    /// very function a human's RPC ends in. There is no other way for the bot to change the match, and it gets no bonuses.
    /// It never talks to the AI gateway or any language model.
    /// </summary>
    public class BotController : MonoBehaviour
    {
        BotBrain brain;
        UnityBotView view;
        PlayerAgent agent;
        NetworkRunner runner;
        int slot = -1;                    // the player index this controller plays; -1 = the computer opponent of a single-player match (the first player with IsBot)

        public string PersonalityId { get; private set; } = "";
        public int Rejected { get; private set; }
        public int Executed { get; private set; }
        public string LastRejection { get; private set; } = "";

        /// <summary>Loads the personality for a bloc and difficulty from Resources/GameData/bots. False (with a log line) when it is missing.</summary>
        public bool Init(NetworkRunner runner, string factionId, string difficultyId, int seed, int playerIndex = -1)
        {
            this.runner = runner; slot = playerIndex;
            PersonalityId = Difficulty.PersonalityId(factionId, difficultyId);
            var asset = Resources.Load<TextAsset>("GameData/bots/" + PersonalityId);
            if (asset == null) { Debug.LogError("Zvezda: missing bot personality Resources/GameData/bots/" + PersonalityId + ".json"); return false; }
            var personality = JsonUtility.FromJson<BotPersonality>(asset.text);
            brain = new BotBrain(personality, seed);
            view = new UnityBotView();
            return true;
        }

        void Update()
        {
            if (brain == null || runner == null || !World.IsPlaying) return;
            if (agent == null || !agent.IsSpawned)
            {
                agent = null;
                foreach (var p in World.Players) if (p != null && p.IsSpawned && (slot >= 0 ? p.PlayerIndex == slot : p.IsBot != 0)) { agent = p; break; }
                if (agent == null) return;
            }
            if (agent.Defeated != 0) return;
            if (World.Match.GameTime < brain.NextDecisionAt) return;     // not time to think yet: do not even build the view

            view.Refresh(agent);
            foreach (var cmd in brain.Tick(view))
            {
                string error = CommandProcessor.Execute(runner, agent, cmd);
                if (error == null) { Executed++; continue; }
                Rejected++; LastRejection = cmd.Kind + ": " + error;
                if (Rejected <= 5 || Rejected % 50 == 0) Debug.LogWarning("Zvezda bot command rejected (" + Rejected + " so far): " + LastRejection);
            }
        }
    }
}
