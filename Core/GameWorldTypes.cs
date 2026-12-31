using System;
using System.Collections.Generic;

namespace CommandHelper.Core
{
    public enum AssetCategory
    {
        Item,
        Vehicle,
        Animal,
        Weather,
        Quest
    }

    public enum ItemRarityTier
    {
        Common,
        Uncommon,
        Rare,
        Epic,
        Legendary,
        Mythical
    }

    public enum CommandSource
    {
        UserCustom = 0,
        CuratedVanilla = 1,
        RegisteredFallback = 2,
        BuiltInPluginPreset = 3
    }

    public enum CompletionStage
    {
        None,
        Command,
        Parameter
    }

    public readonly struct AssetIconKey : IEquatable<AssetIconKey>
    {
        public ushort Id { get; }
        public string Guid { get; }
        public bool IsEmpty => Id == 0 && string.IsNullOrEmpty(Guid);

        public AssetIconKey(ushort id, string guid)
        {
            Id = id;
            Guid = guid ?? string.Empty;
        }

        public bool Equals(AssetIconKey other)
        {
            return Id == other.Id
                && string.Equals(Guid, other.Guid, StringComparison.OrdinalIgnoreCase);
        }

        public override bool Equals(object obj)
        {
            return obj is AssetIconKey other && Equals(other);
        }

        public override int GetHashCode()
        {
            return HashCode.Combine(
                Id,
                StringComparer.OrdinalIgnoreCase.GetHashCode(Guid ?? string.Empty));
        }

        public override string ToString()
        {
            return Id > 0 ? $"#{Id}" : Guid;
        }
    }

    public readonly struct DayCycle
    {
        public static readonly DayCycle Default = new DayCycle(3600u, 0.8f, 0.05f);

        public uint CycleSeconds { get; }
        public float Bias { get; }
        public float Transition { get; }

        public DayCycle(uint cycleSeconds, float bias, float transition)
        {
            CycleSeconds = cycleSeconds;
            Bias = bias;
            Transition = transition;
        }
    }

    public readonly struct SessionSnapshot
    {
        /// <summary>
        /// true = cheats enabled; false = cheats known disabled; null = unknown (e.g. Steam-ID direct join).
        /// </summary>
        public bool? CheatsEnabled { get; }
        public DayCycle LightingCycle { get; }
        public int CommandsVersion { get; }

        public SessionSnapshot(bool? cheatsEnabled, DayCycle lightingCycle, int commandsVersion)
        {
            CheatsEnabled = cheatsEnabled;
            LightingCycle = lightingCycle;
            CommandsVersion = commandsVersion;
        }
    }

    public readonly struct RegisteredCommand
    {
        public string Name { get; }
        public string Syntax { get; }
        public string Description { get; }

        public RegisteredCommand(string name, string syntax = "", string description = "")
        {
            Name = name ?? string.Empty;
            Syntax = syntax ?? string.Empty;
            Description = description ?? string.Empty;
        }
    }

    public readonly struct OnlinePlayer
    {
        public string CharacterName { get; }
        public string PlayerName { get; }
        public ulong SteamId { get; }

        public string DisplayName => !string.IsNullOrWhiteSpace(CharacterName) ? CharacterName : PlayerName;

        public OnlinePlayer(string characterName, string playerName = null, ulong steamId = 0)
        {
            CharacterName = characterName ?? string.Empty;
            PlayerName = playerName ?? string.Empty;
            SteamId = steamId;
        }
    }

    public sealed class WorldAsset
    {
        public ushort Id { get; }
        public string Guid { get; }
        public string InsertToken { get; }
        public string FriendlyName { get; }
        public string InternalName { get; }
        public string CategoryTag { get; }
        public ItemRarityTier? Rarity { get; }
        public bool HasIcon { get; }
        public string SearchBlob { get; }

        public AssetIconKey? IconKey => HasIcon ? new AssetIconKey(Id, Guid) : (AssetIconKey?)null;

        public WorldAsset(
            ushort id,
            string guid,
            string friendlyName,
            string internalName = null,
            string categoryTag = "",
            ItemRarityTier? rarity = null,
            bool hasIcon = false,
            string extraSearchTags = "")
        {
            Id = id;
            Guid = guid ?? string.Empty;
            InsertToken = id > 0 ? id.ToString() : Guid;
            FriendlyName = !string.IsNullOrWhiteSpace(friendlyName) ? friendlyName.Trim() : (internalName ?? string.Empty);
            InternalName = internalName ?? FriendlyName;
            CategoryTag = categoryTag ?? string.Empty;
            Rarity = rarity;
            HasIcon = hasIcon && (id > 0 || !string.IsNullOrEmpty(Guid));
            SearchBlob = $"{InsertToken} {FriendlyName} {InternalName} {Guid} {extraSearchTags}".Trim();
        }

        public static WorldAsset Item(
            ushort id,
            string friendlyName,
            string guid = "",
            string internalName = null,
            string categoryTag = "物品",
            ItemRarityTier? rarity = null)
        {
            return new WorldAsset(id, guid, friendlyName, internalName, categoryTag, rarity, hasIcon: true);
        }

        public static WorldAsset ItemByGuid(
            string guid,
            string friendlyName,
            string internalName = null,
            string categoryTag = "物品",
            ItemRarityTier? rarity = null)
        {
            return new WorldAsset(0, guid, friendlyName, internalName, categoryTag, rarity, hasIcon: true);
        }

        public static WorldAsset Currency(string guid, string friendlyName, string internalName = null)
        {
            return new WorldAsset(0, guid, friendlyName, internalName, "货币", null, hasIcon: false, extraSearchTags: "currency 货币");
        }

        public static WorldAsset Vehicle(
            ushort id,
            string friendlyName,
            string guid = "",
            string internalName = null,
            ItemRarityTier? rarity = null)
        {
            return new WorldAsset(id, guid, friendlyName, internalName, "载具", rarity, hasIcon: false);
        }

        public static WorldAsset Animal(ushort id, string friendlyName, string guid = "", string internalName = null)
        {
            return new WorldAsset(id, guid, friendlyName, internalName, "动物", null, hasIcon: false);
        }

        public static WorldAsset Weather(string guid, string friendlyName, string internalName = null)
        {
            return new WorldAsset(0, guid, friendlyName, internalName, "天气资产", null, hasIcon: false, extraSearchTags: "weather");
        }

        public static WorldAsset Quest(ushort id, string friendlyName, string guid = "", string internalName = null)
        {
            return new WorldAsset(id, guid, friendlyName, internalName, "任务", null, hasIcon: false);
        }
    }

    /// <summary>
    /// Read-only interface to live Unturned session state (or an in-memory FakeWorldAdapter in tests).
    /// Lazy asset indexing and cache invalidation are encapsulated inside the concrete implementation.
    /// </summary>
    public interface IGameWorld
    {
        SessionSnapshot GetSession();
        IReadOnlyList<RegisteredCommand> GetRegisteredCommands();
        IReadOnlyList<WorldAsset> GetAssets(AssetCategory category);
        IReadOnlyList<OnlinePlayer> GetOnlinePlayers();
        IReadOnlyList<string> GetMapLocations();
    }
}
