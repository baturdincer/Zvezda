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

        /// <summary>Shown to `done` when the player cancelled; not an error.</summary>
        public const string CancelledMessage = "cancelled";

        UnityWebRequest activeStream;
        bool cancelRequested;

        /// <summary>Stops the question that is being streamed: closing the connection makes the gateway cancel it.</summary>
        public void Cancel()
        {
            cancelRequested = true;
            if (activeStream != null && !activeStream.isDone) activeStream.Abort();
        }

        /// <summary>
        /// Like Ask, but the gateway reports progress while it works: `onEvent` gets started, step, tool_start, tool_end,
        /// answer_delta and answer_reset events as they arrive (on the main thread); `done` gets the final result.
        /// Against a gateway without the stream endpoint it falls back to the plain request.
        /// </summary>
        public void AskStream(string question, AiSafeSnapshot snapshot, Action<AiStreamEvent> onEvent, Action<AiResponse, string> done)
        {
            if (Busy) { done(null, "The commander is still thinking."); return; }
            StartCoroutine(AskStreamRoutine(question, snapshot, onEvent, done));
        }

        /// <summary>Opens the player's session on the gateway once per match (the gateway starts its tool server meanwhile).</summary>
        IEnumerator EnsureSession(AiSafeSnapshot snapshot, Action<string> fail)
        {
            string key = snapshot.match_id + "#" + snapshot.player_index;
            if (token.Length > 0 && key == sessionKey) yield break;
            var body = new SessionStartBody { match_id = snapshot.match_id, player_index = snapshot.player_index, player_name = Visuals.TeamName(snapshot.player_index) };
            using (var req = Post("/session/start", JsonUtility.ToJson(body), false))
            {
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success)
                {
                    if (GatewayLauncher.Instance != null) GatewayLauncher.Instance.Ensure();   // try to (re)start it
                    fail("AI gateway unreachable at " + BaseUrl + " (" + req.error + "). The game is trying to start it - ask again in a few seconds, or see the lobby status.");
                    yield break;
                }
                token = JsonUtility.FromJson<SessionStartReply>(req.downloadHandler.text).token;
                sessionKey = key;
            }
        }

        IEnumerator AskRoutine(string question, AiSafeSnapshot snapshot, Action<AiResponse, string> done)
        {
            Busy = true;
            string failure = null;
            yield return EnsureSession(snapshot, f => failure = f);
            if (failure != null) { Busy = false; done(null, failure); yield break; }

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

        IEnumerator AskStreamRoutine(string question, AiSafeSnapshot snapshot, Action<AiStreamEvent> onEvent, Action<AiResponse, string> done)
        {
            Busy = true;
            cancelRequested = false;
            string failure = null;
            yield return EnsureSession(snapshot, f => failure = f);
            if (failure != null) { Busy = false; done(null, failure); yield break; }

            var handler = new NdjsonHandler();
            var req = Post("/commander/ask/stream", JsonUtility.ToJson(new AskBody { question = question, snapshot = snapshot }), true, handler);
            req.timeout = 0;                                   // no overall limit: our own watchdog below ends a silent stream
            activeStream = req;
            req.SendWebRequest();

            AiResponse result = null; string error = null; bool ended = false;
            float lastData = Time.realtimeSinceStartup;
            while (!ended)
            {
                yield return null;
                string line;
                while (!ended && (line = handler.TakeLine()) != null)
                {
                    lastData = Time.realtimeSinceStartup;
                    AiStreamEvent ev = null;
                    try { ev = JsonUtility.FromJson<AiStreamEvent>(line); } catch (Exception) { /* a damaged line is skipped */ }
                    if (ev == null) continue;
                    if (ev.type == "done")
                    {
                        try { result = JsonUtility.FromJson<AiStreamDone>(line).result; }
                        catch (Exception e) { error = "Unreadable gateway response: " + e.Message; }
                        ended = true;
                    }
                    else if (ev.type == "error") { error = ev.message; ended = true; }
                    else if (onEvent != null) onEvent(ev);
                }
                if (cancelRequested) ended = true;
                else if (!ended && req.isDone && !handler.HasLines) ended = true;                  // closed without a final event
                else if (!ended && Time.realtimeSinceStartup - lastData > 100f) { error = "The commander stopped responding."; ended = true; }
            }

            bool cancelled = cancelRequested;
            if (!req.isDone) req.Abort();
            long code = req.responseCode;
            var outcome = req.result;
            string raw = handler.Text;
            activeStream = null;
            req.Dispose();
            Busy = false;

            if (cancelled) { done(null, CancelledMessage); yield break; }
            if (result == null && error == null)
            {
                if (code == 404 || code == 405) { Ask(question, snapshot, done); yield break; }   // an older gateway without the stream endpoint
                if (code == 401) token = "";
                error = code >= 400 ? "Gateway error " + code + ": " + Shorten(raw) : "The connection to the gateway closed early (" + outcome + ").";
            }
            done(result, error);
        }

        /// <summary>
        /// Splits the streamed response into lines as the bytes arrive (a line can end in the middle of a chunk, and a
        /// UTF-8 character can be split between two chunks). Everything received is also kept, for error bodies.
        /// </summary>
        class NdjsonHandler : DownloadHandlerScript
        {
            // Unity declares these two as protected; the local type-check reference assemblies declare them public.

            readonly System.Text.Decoder decoder = Encoding.UTF8.GetDecoder();
            readonly StringBuilder partial = new StringBuilder();
            readonly StringBuilder all = new StringBuilder();
            readonly Queue<string> lines = new Queue<string>();

            public NdjsonHandler() : base(new byte[4096]) { }

            public string Text { get { lock (lines) return all.ToString(); } }
            public bool HasLines { get { lock (lines) return lines.Count > 0; } }

            public string TakeLine() { lock (lines) return lines.Count > 0 ? lines.Dequeue() : null; }

#if ZVEZDA_TYPECHECK
            public override bool ReceiveData(byte[] data, int dataLength)
#else
            protected override bool ReceiveData(byte[] data, int dataLength)
#endif
            {
                if (data == null || dataLength <= 0) return true;
                var chars = new char[Encoding.UTF8.GetMaxCharCount(dataLength)];
                int n = decoder.GetChars(data, 0, dataLength, chars, 0);
                lock (lines)
                {
                    for (int i = 0; i < n; i++)
                    {
                        char c = chars[i];
                        if (all.Length < 20000) all.Append(c);
                        if (c == '\n') { if (partial.Length > 0) lines.Enqueue(partial.ToString()); partial.Length = 0; }
                        else partial.Append(c);
                    }
                }
                return true;
            }

#if ZVEZDA_TYPECHECK
            public override void CompleteContent()
#else
            protected override void CompleteContent()
#endif
            {
                lock (lines) { if (partial.Length > 0) { lines.Enqueue(partial.ToString()); partial.Length = 0; } }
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

        UnityWebRequest Post(string path, string json, bool authorised, DownloadHandler download = null)
        {
            var req = new UnityWebRequest(BaseUrl + path, "POST")
            {
                uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json)),
                downloadHandler = download ?? new DownloadHandlerBuffer(),
                timeout = 15
            };
            req.SetRequestHeader("Content-Type", "application/json");
            if (authorised) req.SetRequestHeader("Authorization", "Bearer " + token);
            return req;
        }

        static string Shorten(string s) => string.IsNullOrEmpty(s) ? "" : s.Length > 180 ? s.Substring(0, 180) : s;
    }
}
