using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace Zvezda.AI
{
    /// <summary>
    /// HTTP client for the Python AI gateway (ai/gateway/app.py). Each game instance opens its own
    /// session and receives a bearer token; the gateway derives the player's identity from that
    /// token, never from anything the model says.
    /// </summary>
    public class AiGatewayClient : MonoBehaviour
    {
        public const string DefaultUrl = "http://127.0.0.1:8377";
        const string PrefKey = "zvezda.gateway.url";

        /// <summary>The URL saved by the player (or the default); used by GatewayLauncher before any client exists.</summary>
        public static string SavedUrl => PlayerPrefs.GetString(PrefKey, DefaultUrl);

        public string BaseUrl { get; private set; }
        public bool Busy { get; private set; }

        string token = "";
        string sessionKey = "";

        [Serializable] class SessionStartBody { public string match_id; public int player_index; public string player_name; }
        [Serializable] class SessionStartReply { public string token; public string session_id; }
        [Serializable] class AskBody { public string question; public AiSafeSnapshot snapshot; }
        [Serializable] class DecisionResult { public int index; public bool ok; public string reason; }
        [Serializable] class DecisionBody { public string request_id; public string decision; public List<DecisionResult> results = new List<DecisionResult>(); }

        void Awake() { BaseUrl = PlayerPrefs.GetString(PrefKey, DefaultUrl); }

        public void SetBaseUrl(string url)
        {
            url = (url ?? "").Trim().TrimEnd('/');
            if (url.Length == 0 || url == BaseUrl) return;
            BaseUrl = url; token = ""; sessionKey = "";
            PlayerPrefs.SetString(PrefKey, url);
        }

        /// <summary>Sends the question with a freshly built, fog-filtered snapshot. `done` gets (response, error).</summary>
        public void Ask(string question, AiSafeSnapshot snapshot, Action<AiResponse, string> done)
        {
            if (Busy) { done(null, "The commander is still thinking."); return; }
            StartCoroutine(AskRoutine(question, snapshot, done));
        }

        IEnumerator AskRoutine(string question, AiSafeSnapshot snapshot, Action<AiResponse, string> done)
        {
            Busy = true;
            string key = snapshot.match_id + "#" + snapshot.player_index;
            if (token.Length == 0 || key != sessionKey)
            {
                var body = new SessionStartBody { match_id = snapshot.match_id, player_index = snapshot.player_index, player_name = Visuals.TeamName(snapshot.player_index) };
                using (var req = Post("/session/start", JsonUtility.ToJson(body), false))
                {
                    yield return req.SendWebRequest();
                    if (req.result != UnityWebRequest.Result.Success)
                    {
                        Busy = false;
                        if (GatewayLauncher.Instance != null) GatewayLauncher.Instance.Ensure();   // try to (re)start it
                        done(null, "AI gateway unreachable at " + BaseUrl + " (" + req.error + "). The game is trying to start it - ask again in a few seconds, or see the lobby status.");
                        yield break;
                    }
                    token = JsonUtility.FromJson<SessionStartReply>(req.downloadHandler.text).token;
                    sessionKey = key;
                }
            }

            string json = JsonUtility.ToJson(new AskBody { question = question, snapshot = snapshot });
            using (var req = Post("/commander/ask", json, true))
            {
                req.timeout = 120;
                yield return req.SendWebRequest();
                Busy = false;
                if (req.result != UnityWebRequest.Result.Success)
                {
                    if (req.responseCode == 401) token = "";
                    done(null, "Gateway error " + req.responseCode + ": " + Shorten(req.downloadHandler != null ? req.downloadHandler.text : req.error));
                    yield break;
                }
                AiResponse response = null; string error = null;
                try { response = JsonUtility.FromJson<AiResponse>(req.downloadHandler.text); }
                catch (Exception e) { error = "Unreadable gateway response: " + e.Message; }
                done(response, error);
            }
        }

        /// <summary>Tells the gateway what the player decided (audit log only; it has no gameplay effect).</summary>
        public void ReportDecision(string requestId, bool approved, List<ActionOutcome> outcomes)
        {
            if (token.Length == 0 || string.IsNullOrEmpty(requestId)) return;
            var body = new DecisionBody { request_id = requestId, decision = approved ? "APPROVED" : "REJECTED" };
            if (outcomes != null)
                foreach (var o in outcomes)
                    body.results.Add(new DecisionResult { index = o.index, ok = o.ok, reason = Shorten(o.reason) });
            StartCoroutine(Fire(Post("/commander/decision", JsonUtility.ToJson(body), true)));
        }

        static IEnumerator Fire(UnityWebRequest req)
        {
            using (req) { yield return req.SendWebRequest(); }
        }

        UnityWebRequest Post(string path, string json, bool authorised)
        {
            var req = new UnityWebRequest(BaseUrl + path, "POST")
            {
                uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json)),
                downloadHandler = new DownloadHandlerBuffer(),
                timeout = 15
            };
            req.SetRequestHeader("Content-Type", "application/json");
            if (authorised) req.SetRequestHeader("Authorization", "Bearer " + token);
            return req;
        }

        static string Shorten(string s) => string.IsNullOrEmpty(s) ? "" : s.Length > 180 ? s.Substring(0, 180) : s;
    }
}
