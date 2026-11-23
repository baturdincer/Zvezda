using System.Collections.Generic;
using Fusion;
using Zvezda.Lobby;

namespace Zvezda
{
    /// <summary>
    /// The only place that reads or writes Fusion's session objects (SessionInfo, SessionProperty). Everything else works with the
    /// plain RoomListing of Sim/Lobby. Matches the SDK report in docs/fusion-api-2.0.13.txt (SessionProperty is a class with implicit
    /// conversions from string and int; SessionInfo.Properties is a ReadOnlyDictionary).
    /// </summary>
    public static class FusionLobbyAdapter
    {
        public const string KeyVersion = "zv", KeyName = "name", KeyPassword = "pw", KeyMap = "map", KeySeed = "seed";

        /// <summary>The properties a host publishes with its room: they are what the browser shows.</summary>
        public static Dictionary<string, SessionProperty> Properties(string roomId, string displayName, string password, int mapSize, int seed)
        {
            return new Dictionary<string, SessionProperty>
            {
                [KeyVersion] = GameInfo.Version,
                [KeyName] = displayName,
                [KeyPassword] = RoomRules.PasswordHash(roomId, password),
                [KeyMap] = mapSize,
                [KeySeed] = seed
            };
        }

        public static RoomListing ToListing(SessionInfo info)
        {
            var room = new RoomListing
            {
                Id = info.Name, Region = info.Region, Players = info.PlayerCount, MaxPlayers = info.MaxPlayers > 0 ? info.MaxPlayers : GameInfo.MaxPlayers,
                IsOpen = info.IsOpen, IsVisible = info.IsVisible
            };
            var props = info.Properties;
            if (props != null)
            {
                room.Version = Text(props, KeyVersion);
                room.Name = RoomRules.CleanName(Text(props, KeyName), "Room");
                room.PasswordHash = Text(props, KeyPassword);
                room.MapSize = Number(props, KeyMap);
                room.Seed = Number(props, KeySeed);
            }
            return room;
        }

        static string Text(IReadOnlyDictionary<string, SessionProperty> props, string key) =>
            props.TryGetValue(key, out var p) ? p.PropertyValue as string ?? "" : "";

        static int Number(IReadOnlyDictionary<string, SessionProperty> props, string key) =>
            props.TryGetValue(key, out var p) && p.PropertyValue is int i ? i : 0;

        /// <summary>Host: closes the room to new players, so the browser lists it as "in game".</summary>
        public static void MarkInGame(NetworkRunner runner)
        {
            if (runner == null || runner.SessionInfo == null) return;
            runner.SessionInfo.IsOpen = false;
        }
    }
}
