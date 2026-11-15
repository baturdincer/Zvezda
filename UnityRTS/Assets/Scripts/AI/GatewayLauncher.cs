using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using Debug = UnityEngine.Debug;

namespace Zvezda.AI
{
    /// <summary>
    /// Starts the Python AI gateway (ai/gateway/app.py) when the game starts and stops it when the game
    /// quits, so the player only has to open the game.
    ///
    ///  - If a gateway already answers on the configured URL (for example the other game instance on
    ///    the same PC started it) nothing is launched, and nothing is killed on quit.
    ///  - Only a local URL is ever launched; a remote gateway must be started by whoever runs it.
    ///  - The gateway reads its own configuration (ai/.env), so keys are never handled by the game.
    ///  - Its output is written to ai/data/gateway.log; the last lines are shown in the lobby on failure.
    /// </summary>
    public class GatewayLauncher : MonoBehaviour
    {
        public enum State { Idle, Checking, Starting, Ready, Failed, Disabled }

        public static GatewayLauncher Instance { get; private set; }

        public State Status { get; private set; } = State.Idle;
        public string Message { get; private set; } = "Not checked yet";
        public string AiDir { get; private set; } = "";
        public bool AutoStart { get; private set; } = true;
        public bool StartedByGame => weStartedIt;

        const string PrefAuto = "zvezda.gateway.autostart", PrefDir = "zvezda.ai.dir";
        const float StartTimeoutSeconds = 45f;

        Process process;
        bool weStartedIt;
        Coroutine routine;
        StreamWriter logWriter;
        readonly object gate = new object();
        readonly Queue<string> tail = new Queue<string>();

        void Awake()
        {
            Instance = this;
            AutoStart = PlayerPrefs.GetInt(PrefAuto, 1) == 1;
            AiDir = Locate();
        }

        void Start() { Ensure(); }

        void OnApplicationQuit() { Stop(); }
        void OnDestroy() { Stop(); }

        // ---------------------------------------------------------------- public ---------------
        /// <summary>Makes sure a gateway answers: checks, and starts one if allowed. Safe to call repeatedly.</summary>
        public void Ensure()
        {
            if (routine == null) routine = StartCoroutine(EnsureRoutine());
        }

        public void Restart()
        {
            if (routine != null) { StopCoroutine(routine); routine = null; }
            Stop();
            Ensure();
        }

        public void SetAutoStart(bool value)
        {
            if (value == AutoStart) return;
            AutoStart = value;
            PlayerPrefs.SetInt(PrefAuto, value ? 1 : 0);
        }

        public void SetAiDir(string dir)
        {
            dir = (dir ?? "").Trim().Trim('"');
            if (dir == AiDir) return;
            AiDir = dir;
            PlayerPrefs.SetString(PrefDir, dir);
        }

        public bool AiDirValid => IsAiDir(AiDir);

        public string LastLines(int count)
        {
            lock (gate)
            {
                var all = tail.ToArray();
                int from = Math.Max(0, all.Length - count);
                return string.Join("\n", all, from, all.Length - from);
            }
        }

        // ---------------------------------------------------------------- routine --------------
        IEnumerator EnsureRoutine()
        {
            string url = AiGatewayClient.SavedUrl;
            Status = State.Checking; Message = "Checking the AI gateway at " + url + "...";
            bool up = false;
            yield return Probe(url, ok => up = ok);
            if (up)
            {
                Status = State.Ready;
                Message = "AI gateway running at " + url + (weStartedIt ? " (started by the game)" : " (already running)");
                routine = null; yield break;
            }
            if (!IsLocal(url))
            {
                Status = State.Failed; Message = "No gateway answers at " + url + ". It is a remote address, so the game will not start it.";
                routine = null; yield break;
            }
            if (!AutoStart)
            {
                Status = State.Disabled; Message = "AI gateway is not running (auto-start is off). Start it with: python -m gateway.app";
                routine = null; yield break;
            }
            if (!IsAiDir(AiDir)) AiDir = Locate();
            if (!IsAiDir(AiDir))
            {
                Status = State.Failed; Message = "AI folder not found. Enter the path of the 'ai' folder below (it contains gateway/app.py).";
                routine = null; yield break;
            }

            string error = TryStart(url);
            if (error != null) { Status = State.Failed; Message = error; routine = null; yield break; }

            Status = State.Starting; Message = "Starting the AI gateway...";
            float waited = 0f;
            while (waited < StartTimeoutSeconds)
            {
                yield return new WaitForSecondsRealtime(0.6f);
                waited += 0.6f;
                if (process == null || process.HasExited)
                {
                    int code = process != null ? process.ExitCode : -1;
                    // Two game instances opened at the same moment: the other one's gateway may already own the port.
                    yield return Probe(url, ok => up = ok);
                    if (up)
                    {
                        weStartedIt = false; process = null;
                        Status = State.Ready; Message = "AI gateway running at " + url + " (started by the other game instance)";
                        routine = null; yield break;
                    }
                    Status = State.Failed;
                    Message = "The gateway stopped right after starting (exit code " + code + "). " + Hint(LastLines(6));
                    weStartedIt = false; process = null; routine = null; yield break;
                }
                yield return Probe(url, ok => up = ok);
                if (up)
                {
                    Status = State.Ready; Message = "AI gateway running at " + url + " (started by the game)";
                    routine = null; yield break;
                }
            }
            Status = State.Failed;
            Message = "The gateway did not answer within " + (int)StartTimeoutSeconds + " seconds. " + Hint(LastLines(6));
            routine = null;
        }

        static IEnumerator Probe(string baseUrl, Action<bool> result)
        {
            using (var req = UnityWebRequest.Get(baseUrl + "/health"))
            {
                req.timeout = 2;
                yield return req.SendWebRequest();
                result(req.result == UnityWebRequest.Result.Success && req.downloadHandler.text.Contains("\"status\""));
            }
        }

        static string Hint(string logTail)
        {
            if (logTail.Contains("No module named")) return "Python packages are missing - in the ai folder run: pip install -r requirements.txt";
            if (logTail.Contains("address already in use") || logTail.Contains("10048")) return "Port 8377 is used by another program.";
            return string.IsNullOrEmpty(logTail) ? "See ai/data/gateway.log." : "Last output: " + logTail.Replace("\n", " | ");
        }

        // ---------------------------------------------------------------- process --------------
        string TryStart(string url)
        {
            try
            {
                var uri = new Uri(url);
                var info = new ProcessStartInfo
                {
                    FileName = PythonPath(AiDir),
                    Arguments = "-m gateway.app",
                    WorkingDirectory = AiDir,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8
                };
                info.EnvironmentVariables["PYTHONUNBUFFERED"] = "1";
                info.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
                info.EnvironmentVariables["ZVEZDA_PORT"] = uri.Port.ToString();
                info.EnvironmentVariables["ZVEZDA_HOST"] = "127.0.0.1";

                OpenLog();
                Append("--- starting: " + info.FileName + " " + info.Arguments + "  (cwd " + AiDir + ")");
                process = new Process { StartInfo = info, EnableRaisingEvents = true };
                process.OutputDataReceived += (s, e) => Append(e.Data);
                process.ErrorDataReceived += (s, e) => Append(e.Data);
                process.Start();
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                weStartedIt = true;
                return null;
            }
            catch (System.ComponentModel.Win32Exception)
            {
                process = null;
                return "Python was not found. Install Python 3.10+ (tick 'Add to PATH') or create the virtual environment in ai/.venv.";
            }
            catch (Exception e)
            {
                process = null;
                return "Could not start the gateway: " + e.Message;
            }
        }

        /// <summary>Stops the gateway - but only a gateway this game started.</summary>
        void Stop()
        {
            var p = process;
            process = null;
            bool mine = weStartedIt;
            weStartedIt = false;
            if (p != null && mine)
            {
                try
                {
                    if (!p.HasExited)
                    {
                        if (Application.platform == RuntimePlatform.WindowsPlayer || Application.platform == RuntimePlatform.WindowsEditor)
                        {
                            // A Windows venv's python.exe is a launcher that starts the real interpreter as a child.
                            // Killing only the launcher would leave the gateway holding the port, so kill the tree.
                            using (var kill = Process.Start(new ProcessStartInfo("taskkill", "/PID " + p.Id + " /T /F")
                                { UseShellExecute = false, CreateNoWindow = true }))
                                kill?.WaitForExit(3000);
                        }
                        else p.Kill();
                    }
                }
                catch (Exception e) { Debug.LogWarning("Zvezda: could not stop the gateway: " + e.Message); }
            }
            if (p != null) p.Dispose();
            lock (gate) { logWriter?.Dispose(); logWriter = null; }
        }

        // ---------------------------------------------------------------- log ------------------
        void OpenLog()
        {
            try
            {
                string dir = Path.Combine(AiDir, "data");
                Directory.CreateDirectory(dir);
                lock (gate) { logWriter?.Dispose(); logWriter = new StreamWriter(Path.Combine(dir, "gateway.log"), false, new UTF8Encoding(false)) { AutoFlush = true }; }
            }
            catch (Exception e) { Debug.LogWarning("Zvezda: gateway log unavailable: " + e.Message); }
        }

        void Append(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            lock (gate)
            {
                tail.Enqueue(line);
                while (tail.Count > 40) tail.Dequeue();
                try { logWriter?.WriteLine(line); } catch { /* the log is a convenience */ }
            }
        }

        // ---------------------------------------------------------------- discovery ------------
        static bool IsAiDir(string dir) =>
            !string.IsNullOrEmpty(dir) && File.Exists(Path.Combine(dir, "gateway", "app.py"));

        static bool IsLocal(string url)
        {
            try { var h = new Uri(url).Host; return h == "127.0.0.1" || h == "localhost" || h == "::1"; }
            catch { return false; }
        }

        /// <summary>
        /// Finds the 'ai' folder: ZVEZDA_AI_DIR, the saved path, then walking up from the game's data
        /// folder (works for the editor and for UnityRTS/Builds/Zvezda/Zvezda.exe inside the repository).
        /// </summary>
        static string Locate()
        {
            string fromEnv = Environment.GetEnvironmentVariable("ZVEZDA_AI_DIR");
            if (IsAiDir(fromEnv)) return fromEnv;
            string saved = PlayerPrefs.GetString(PrefDir, "");
            if (IsAiDir(saved)) return saved;
            foreach (string start in new[] { Application.dataPath, Directory.GetCurrentDirectory() })
            {
                string dir = start;
                for (int i = 0; i < 8 && !string.IsNullOrEmpty(dir); i++)
                {
                    string candidate = Path.Combine(dir, "ai");
                    if (IsAiDir(candidate)) return Path.GetFullPath(candidate);
                    if (IsAiDir(dir)) return Path.GetFullPath(dir);
                    var parent = Directory.GetParent(dir);
                    dir = parent != null ? parent.FullName : null;
                }
            }
            return "";
        }

        static string PythonPath(string aiDir)
        {
            bool windows = Application.platform == RuntimePlatform.WindowsPlayer || Application.platform == RuntimePlatform.WindowsEditor;
            string venv = windows ? Path.Combine(aiDir, ".venv", "Scripts", "python.exe") : Path.Combine(aiDir, ".venv", "bin", "python");
            if (File.Exists(venv)) return venv;
            return windows ? "python" : "python3";
        }
    }
}
