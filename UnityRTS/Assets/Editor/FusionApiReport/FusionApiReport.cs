using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Zvezda.EditorTools
{
    /// <summary>
    /// Writes FusionApi.txt (next to the Assets folder): the real signatures of the Fusion types the lobby code uses, read by
    /// reflection from the installed SDK. This assembly references nothing of the game or of Fusion, so it compiles and works even
    /// when the game's own scripts do not (for example because a Fusion signature differs from what the code expects).
    /// Menu: Zvezda > Report Fusion API. Send the file to the developer: the code is then corrected against facts, not memory.
    /// </summary>
    public static class FusionApiReport
    {
        static readonly string[] Types =
        {
            "Fusion.INetworkRunnerCallbacks", "Fusion.NetworkRunner", "Fusion.StartGameArgs", "Fusion.StartGameResult",
            "Fusion.SessionInfo", "Fusion.SessionProperty", "Fusion.SessionLobby", "Fusion.GameMode", "Fusion.ShutdownReason",
            "Fusion.NetDisconnectReason", "Fusion.NetConnectFailedReason", "Fusion.NetworkArray`1", "Fusion.PlayerRef",
            "Fusion.NetworkInput", "Fusion.NetAddress", "Fusion.SimulationMessagePtr", "Fusion.HostMigrationToken", "Fusion.ReliableKey",
            "Fusion.NetworkRunnerCallbackArgs", "Fusion.Photon.Realtime.FusionAppSettings", "Fusion.Photon.Realtime.AppSettings",
            "Fusion.PhotonAppSettings", "Fusion.CapacityAttribute", "Fusion.RpcAttribute"
        };

        static readonly string[] RunnerMembers =
            { "Session", "Lobby", "Join", "StartGame", "Shutdown", "Callbacks", "IsServer", "IsSingle", "IsRunning", "IsClient", "Spawn", "Despawn", "LocalPlayer", "GameMode" };

        [MenuItem("Zvezda/Report Fusion API")]
        public static void Run()
        {
            var sb = new StringBuilder();
            sb.AppendLine("Fusion API report - " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + " - Unity " + Application.unityVersion);
            sb.AppendLine();
            sb.AppendLine("Assemblies:");
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies().Where(a => a.GetName().Name.Contains("Fusion") || a.GetName().Name.Contains("Photon")).OrderBy(a => a.GetName().Name))
                sb.AppendLine("  " + a.GetName().Name + " " + a.GetName().Version);

            foreach (string name in Types)
            {
                try { Append(sb, name); }
                catch (Exception e) { sb.AppendLine(); sb.AppendLine("== " + name + " : report failed (" + e.GetType().Name + ": " + e.Message + ")"); }
            }
            Finish(sb);
        }

        static void Append(StringBuilder sb, string name)
        {
            {
                var type = Find(name);
                sb.AppendLine();
                if (type == null) { sb.AppendLine("== " + name + " : NOT FOUND"); return; }
                sb.AppendLine("== " + Pretty(type) + (type.IsInterface ? "  (interface)" : type.IsEnum ? "  (enum)" : type.IsValueType ? "  (struct)" : type.IsAbstract && type.IsSealed ? "  (static class)" : "  (class)"));
                if (type.IsEnum)
                {
                    sb.AppendLine("   values: " + string.Join(", ", Enum.GetNames(type).Select(n => n + "=" + Convert.ToInt64(Enum.Parse(type, n)))));
                    return;
                }
                bool filter = type.Name == "NetworkRunner";
                foreach (var m in type.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
                                      .OrderBy(m => m.MemberType).ThenBy(m => m.Name))
                {
                    if (m is MethodBase mb && (mb.IsSpecialName || mb.Name.StartsWith("get_") || mb.Name.StartsWith("set_"))) continue;
                    if (filter && !RunnerMembers.Any(k => m.Name.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0)) continue;
                    string line;
                    try { line = Describe(m); }
                    catch (Exception e) { line = m.MemberType + " " + m.Name + "   (could not describe: " + e.GetType().Name + ")"; }
                    sb.AppendLine("   " + line);
                }
                if (type.IsInterface)
                    foreach (var inherited in type.GetInterfaces()) sb.AppendLine("   : " + Pretty(inherited));
                if (type.Name == "SessionProperty")
                    foreach (var op in type.GetMethods(BindingFlags.Public | BindingFlags.Static).Where(m => m.Name.StartsWith("op_")))
                        sb.AppendLine("   operator " + op.Name + ": " + Pretty(op.GetParameters()[0].ParameterType) + " -> " + Pretty(op.ReturnType));
            }
        }

        static void Finish(StringBuilder sb)
        {
            string path = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "FusionApi.txt");
            File.WriteAllText(path, sb.ToString());
            Debug.Log("Fusion API report written to " + path + " - send that file to the developer.");
            EditorUtility.RevealInFinder(path);
        }

        static Type Find(string name)
        {
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            {
                var t = a.GetType(name, false);
                if (t != null) return t;
            }
            return null;
        }

        static string Describe(MemberInfo m)
        {
            switch (m)
            {
                case MethodInfo mi: return (mi.IsStatic ? "static " : "") + Pretty(mi.ReturnType) + " " + mi.Name + "(" + string.Join(", ", mi.GetParameters().Select(p => Pretty(p.ParameterType) + " " + p.Name + (p.HasDefaultValue ? " = " + (p.DefaultValue ?? "null") : ""))) + ")";
                case PropertyInfo pi: return "property " + Pretty(pi.PropertyType) + " " + pi.Name + " { " + (pi.CanRead ? "get; " : "") + (pi.CanWrite ? "set; " : "") + "}";
                case FieldInfo fi: return "field " + Pretty(fi.FieldType) + " " + fi.Name;
                case ConstructorInfo ci: return "ctor(" + string.Join(", ", ci.GetParameters().Select(p => Pretty(p.ParameterType) + " " + p.Name)) + ")";
                case EventInfo ei: return "event " + Pretty(ei.EventHandlerType) + " " + ei.Name;
                case Type nt: return "nested type " + nt.Name;
            }
            return m.MemberType + " " + m.Name;
        }

        static string Pretty(Type t)
        {
            if (t == null) return "?";
            if (t.IsByRef) return Pretty(t.GetElementType()) + "&";
            if (t.IsPointer) return Pretty(t.GetElementType()) + "*";
            if (t.IsArray) return Pretty(t.GetElementType()) + "[]";
            if (t.IsGenericType)
            {
                int tick = t.Name.IndexOf('`');          // a type nested in a generic type is generic without a backtick in its name
                string baseName = tick >= 0 ? t.Name.Substring(0, tick) : t.Name;
                return baseName + "<" + string.Join(", ", t.GetGenericArguments().Select(Pretty)) + ">";
            }
            return t.FullName != null && t.FullName.StartsWith("System.") && !t.IsGenericType ? t.Name : (t.FullName ?? t.Name);
        }
    }
}
