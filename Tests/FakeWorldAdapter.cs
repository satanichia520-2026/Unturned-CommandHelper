using System.Collections.Generic;
using CommandHelper.Core;

namespace CommandHelper.Tests
{
    internal sealed class FakeWorldAdapter : IGameWorld
    {
        private readonly List<RegisteredCommand> registeredCommands = new List<RegisteredCommand>();
        private readonly Dictionary<AssetCategory, List<WorldAsset>> assetsByCategory =
            new Dictionary<AssetCategory, List<WorldAsset>>();
        private readonly List<OnlinePlayer> onlinePlayers = new List<OnlinePlayer>();
        private readonly List<string> mapLocations = new List<string>();
        private readonly Dictionary<AssetCategory, int> assetReadCounts =
            new Dictionary<AssetCategory, int>();

        private int commandsVersion = 1;

        public bool? CheatsEnabled { get; set; } = true;
        public DayCycle LightingCycle { get; set; } = DayCycle.Default;

        public int RegisteredCommandsReadCount { get; private set; }
        public int OnlinePlayersReadCount { get; private set; }
        public int MapLocationsReadCount { get; private set; }

        public int TotalAssetReads
        {
            get
            {
                int sum = 0;
                foreach (int c in assetReadCounts.Values)
                {
                    sum += c;
                }
                return sum;
            }
        }

        public int AssetReadCount(AssetCategory category)
        {
            return assetReadCounts.TryGetValue(category, out int count) ? count : 0;
        }

        public FakeWorldAdapter WithCheats(bool? cheatsEnabled)
        {
            CheatsEnabled = cheatsEnabled;
            return this;
        }

        public FakeWorldAdapter WithDayCycle(uint cycleSeconds, float bias = 0.8f, float transition = 0.05f)
        {
            LightingCycle = new DayCycle(cycleSeconds, bias, transition);
            return this;
        }

        public FakeWorldAdapter WithRegisteredCommand(string name, string syntax = "", string description = "")
        {
            registeredCommands.Add(new RegisteredCommand(name, syntax, description));
            commandsVersion++;
            return this;
        }

        public FakeWorldAdapter WithItems(params WorldAsset[] items)
        {
            GetOrCreateList(AssetCategory.Item).AddRange(items);
            return this;
        }

        public FakeWorldAdapter WithVehicles(params WorldAsset[] vehicles)
        {
            GetOrCreateList(AssetCategory.Vehicle).AddRange(vehicles);
            return this;
        }

        public FakeWorldAdapter WithAnimals(params WorldAsset[] animals)
        {
            GetOrCreateList(AssetCategory.Animal).AddRange(animals);
            return this;
        }

        public FakeWorldAdapter WithWeathers(params WorldAsset[] weathers)
        {
            GetOrCreateList(AssetCategory.Weather).AddRange(weathers);
            return this;
        }

        public FakeWorldAdapter WithQuests(params WorldAsset[] quests)
        {
            GetOrCreateList(AssetCategory.Quest).AddRange(quests);
            return this;
        }

        public FakeWorldAdapter WithPlayers(params string[] names)
        {
            for (int i = 0; i < names.Length; i++)
            {
                onlinePlayers.Add(new OnlinePlayer(names[i], names[i], 76561198000000000UL + (ulong)(i + 1)));
            }
            return this;
        }

        public FakeWorldAdapter WithPlayer(string characterName, string playerName = null, ulong steamId = 0)
        {
            onlinePlayers.Add(new OnlinePlayer(characterName, playerName ?? characterName, steamId));
            return this;
        }

        public FakeWorldAdapter WithLocations(params string[] locations)
        {
            mapLocations.AddRange(locations);
            return this;
        }

        public SessionSnapshot GetSession()
        {
            return new SessionSnapshot(CheatsEnabled, LightingCycle, commandsVersion);
        }

        public IReadOnlyList<RegisteredCommand> GetRegisteredCommands()
        {
            RegisteredCommandsReadCount++;
            return registeredCommands;
        }

        public IReadOnlyList<WorldAsset> GetAssets(AssetCategory category)
        {
            assetReadCounts[category] = AssetReadCount(category) + 1;
            return assetsByCategory.TryGetValue(category, out List<WorldAsset> list)
                ? (IReadOnlyList<WorldAsset>)list
                : System.Array.Empty<WorldAsset>();
        }

        public IReadOnlyList<OnlinePlayer> GetOnlinePlayers()
        {
            OnlinePlayersReadCount++;
            return onlinePlayers;
        }

        public IReadOnlyList<string> GetMapLocations()
        {
            MapLocationsReadCount++;
            return mapLocations;
        }

        private List<WorldAsset> GetOrCreateList(AssetCategory category)
        {
            if (!assetsByCategory.TryGetValue(category, out List<WorldAsset> list))
            {
                list = new List<WorldAsset>();
                assetsByCategory[category] = list;
            }
            return list;
        }
    }
}
