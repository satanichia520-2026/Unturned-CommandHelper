using System;
using System.Collections.Generic;
using CommandHelper.Core;
using SDG.Unturned;
using UnityEngine;

namespace CommandHelper
{
    /// <summary>
    /// Unturned runtime implementation of IGameWorld.
    /// Owns lazy per-category Unturned asset indexing, automatic refresh invalidation,
    /// live session reads, and safe Unturned icon/rarity resolution for Glazier UI.
    /// </summary>
    internal sealed class UnturnedWorldAdapter : IGameWorld, IDisposable
    {
        private readonly Dictionary<AssetCategory, List<WorldAsset>> cachedAssets =
            new Dictionary<AssetCategory, List<WorldAsset>>();

        private readonly Dictionary<AssetIconKey, ItemAsset> itemAssetsByIconKey =
            new Dictionary<AssetIconKey, ItemAsset>();

        private readonly Dictionary<AssetIconKey, Texture2D> iconCache =
            new Dictionary<AssetIconKey, Texture2D>();

        private readonly List<RegisteredCommand> registeredBuffer = new List<RegisteredCommand>(96);
        private readonly List<OnlinePlayer> playersBuffer = new List<OnlinePlayer>(24);
        private readonly List<string> locationsBuffer = new List<string>(64);

        private int commandsVersion = 1;
        private int lastCommandsFingerprint = int.MinValue;
        private bool disposed;

        public UnturnedWorldAdapter()
        {
            Assets.onAssetsRefreshed += OnUnturnedAssetsRefreshed;
            Level.onPostLevelLoaded += OnUnturnedPostLevelLoaded;
        }

        public void Dispose()
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            Assets.onAssetsRefreshed -= OnUnturnedAssetsRefreshed;
            Level.onPostLevelLoaded -= OnUnturnedPostLevelLoaded;
            InvalidateAssetsAndIcons();
        }

        public SessionSnapshot GetSession()
        {
            int fingerprint = ComputeCommanderFingerprint();
            if (fingerprint != lastCommandsFingerprint)
            {
                lastCommandsFingerprint = fingerprint;
                commandsVersion++;
            }

            bool? cheatsEnabled = ResolveCheatsEnabled();
            DayCycle cycle = new DayCycle(
                LightingManager.cycle,
                LevelLighting.bias,
                LevelLighting.transition);

            return new SessionSnapshot(cheatsEnabled, cycle, commandsVersion);
        }

        public IReadOnlyList<RegisteredCommand> GetRegisteredCommands()
        {
            registeredBuffer.Clear();
            List<Command> registered = Commander.commands;
            if (registered == null)
            {
                return registeredBuffer;
            }

            for (int i = 0; i < registered.Count; i++)
            {
                Command cmd = registered[i];
                if (cmd == null || string.IsNullOrWhiteSpace(cmd.command))
                {
                    continue;
                }

                registeredBuffer.Add(new RegisteredCommand(
                    cmd.command.Trim(),
                    cmd.info ?? string.Empty,
                    cmd.help ?? string.Empty));
            }

            return registeredBuffer;
        }

        public IReadOnlyList<WorldAsset> GetAssets(AssetCategory category)
        {
            if (cachedAssets.TryGetValue(category, out List<WorldAsset> existing))
            {
                return existing;
            }

            List<WorldAsset> built = BuildCategory(category);
            cachedAssets[category] = built;
            return built;
        }

        public IReadOnlyList<OnlinePlayer> GetOnlinePlayers()
        {
            playersBuffer.Clear();
            if (Provider.clients == null)
            {
                return playersBuffer;
            }

            for (int i = 0; i < Provider.clients.Count; i++)
            {
                SteamPlayer sp = Provider.clients[i];
                if (sp == null)
                {
                    continue;
                }

                playersBuffer.Add(new OnlinePlayer(
                    characterName: sp.playerID.characterName,
                    playerName: sp.playerID.playerName,
                    steamId: sp.playerID.steamID.m_SteamID));
            }

            return playersBuffer;
        }

        public IReadOnlyList<string> GetMapLocations()
        {
            locationsBuffer.Clear();
            LocationDevkitNodeSystem nodeSystem = LocationDevkitNodeSystem.Get();
            if (nodeSystem == null)
            {
                return locationsBuffer;
            }

            IReadOnlyList<LocationDevkitNode> nodes = nodeSystem.GetAllNodes();
            if (nodes == null)
            {
                return locationsBuffer;
            }

            for (int i = 0; i < nodes.Count; i++)
            {
                LocationDevkitNode node = nodes[i];
                if (node != null && !string.IsNullOrWhiteSpace(node.locationName))
                {
                    locationsBuffer.Add(node.locationName.Trim());
                }
            }

            return locationsBuffer;
        }

        public void RequestItemIcon(AssetIconKey iconKey, ISleekImage target, Func<bool> isStillValid)
        {
            if (disposed || iconKey.IsEmpty || target == null)
            {
                return;
            }

            if (iconCache.TryGetValue(iconKey, out Texture2D cached) && cached != null)
            {
                target.Texture = cached;
                target.IsVisible = true;
                return;
            }

            if (!itemAssetsByIconKey.TryGetValue(iconKey, out ItemAsset asset) || asset == null)
            {
                asset = ResolveItemAssetFallback(iconKey);
                if (asset == null)
                {
                    return;
                }

                itemAssetsByIconKey[iconKey] = asset;
            }

            try
            {
                ItemTool.getIcon(
                    asset.id,
                    0,
                    100,
                    asset.getState(),
                    asset,
                    null,
                    string.Empty,
                    string.Empty,
                    64,
                    64,
                    false,
                    true,
                    (_, texture) =>
                    {
                        if (!disposed && texture != null)
                        {
                            iconCache[iconKey] = texture;
                        }

                        try
                        {
                            if (!disposed && texture != null && (isStillValid == null || isStillValid()))
                            {
                                target.Texture = texture;
                                target.IsVisible = true;
                            }
                        }
                        catch
                        {
                            // Target widget may have been disposed before icon finished rendering.
                        }
                    });
            }
            catch
            {
                // Ignore icon generation failures for exotic modded items.
            }
        }

        public static Color GetRarityColor(ItemRarityTier rarity)
        {
            return ItemTool.getRarityColorUI(ToUnturnedRarity(rarity));
        }

        private void OnUnturnedAssetsRefreshed()
        {
            InvalidateAssetsAndIcons();
            commandsVersion++;
        }

        private void OnUnturnedPostLevelLoaded(int level)
        {
            InvalidateAssetsAndIcons();
            commandsVersion++;
        }

        private void InvalidateAssetsAndIcons()
        {
            cachedAssets.Clear();
            itemAssetsByIconKey.Clear();
            // Textures returned by ItemTool.getIcon are owned by Unturned; never Destroy them.
            iconCache.Clear();
        }

        private static bool? ResolveCheatsEnabled()
        {
            if (Provider.isServer)
            {
                return Provider.hasCheats;
            }

            // On multiplayer clients, Provider.hasCheats is not synced from remote servers;
            // the advertised flag lives on Provider.CurrentServerAdvertisement (null when joined by Steam ID).
            SteamServerAdvertisement serverAd = Provider.CurrentServerAdvertisement;
            return serverAd != null ? (bool?)serverAd.hasCheats : null;
        }

        private static int ComputeCommanderFingerprint()
        {
            List<Command> registered = Commander.commands;
            if (registered == null)
            {
                return 0;
            }

            unchecked
            {
                int hash = 17;
                hash = (hash * 31) + registered.Count;
                for (int i = 0; i < registered.Count; i++)
                {
                    Command cmd = registered[i];
                    if (cmd != null && cmd.command != null)
                    {
                        hash = (hash * 31) + StringComparer.OrdinalIgnoreCase.GetHashCode(cmd.command);
                    }
                }
                return hash;
            }
        }

        private List<WorldAsset> BuildCategory(AssetCategory category)
        {
            List<WorldAsset> list = new List<WorldAsset>(category == AssetCategory.Item ? 1024 : 128);
            try
            {
                switch (category)
                {
                    case AssetCategory.Item:
                        BuildItemsAndCurrencies(list);
                        break;
                    case AssetCategory.Vehicle:
                        BuildVehicles(list);
                        break;
                    case AssetCategory.Animal:
                        BuildAnimals(list);
                        break;
                    case AssetCategory.Weather:
                        BuildWeathers(list);
                        break;
                    case AssetCategory.Quest:
                        BuildQuests(list);
                        break;
                }

                UnturnedLog.info($"[CommandHelper] Indexed {category} assets: Count={list.Count}");
            }
            catch (Exception ex)
            {
                UnturnedLog.exception(ex, $"[CommandHelper] Failed to build {category} asset index.");
            }

            return list;
        }

        private void BuildItemsAndCurrencies(List<WorldAsset> target)
        {
            itemAssetsByIconKey.Clear();

            List<ItemAsset> rawItems = new List<ItemAsset>(1024);
            Assets.find(rawItems);

            for (int i = 0; i < rawItems.Count; i++)
            {
                ItemAsset asset = rawItems[i];
                if (asset == null || asset.isPro)
                {
                    continue;
                }

                string guidStr = asset.GUID != Guid.Empty ? asset.GUID.ToString("N") : string.Empty;
                if (asset.id == 0 && string.IsNullOrEmpty(guidStr))
                {
                    continue;
                }

                string friendly = !string.IsNullOrWhiteSpace(asset.itemName) ? asset.itemName.Trim() : asset.name;
                WorldAsset entry = new WorldAsset(
                    id: asset.id,
                    guid: guidStr,
                    friendlyName: friendly,
                    internalName: asset.name ?? string.Empty,
                    categoryTag: FormatItemType(asset.type),
                    rarity: FromUnturnedRarity(asset.rarity),
                    hasIcon: true);

                target.Add(entry);
                if (entry.IconKey.HasValue)
                {
                    itemAssetsByIconKey[entry.IconKey.Value] = asset;
                }
            }

            target.Sort(CompareAssets);

            List<ItemCurrencyAsset> currencies = new List<ItemCurrencyAsset>(16);
            Assets.find(currencies);

            for (int i = 0; i < currencies.Count; i++)
            {
                ItemCurrencyAsset currency = currencies[i];
                if (currency == null || currency.GUID == Guid.Empty)
                {
                    continue;
                }

                string guidStr = currency.GUID.ToString("N");
                string friendly = !string.IsNullOrWhiteSpace(currency.FriendlyName) ? currency.FriendlyName.Trim() : currency.name;
                target.Add(WorldAsset.Currency(guidStr, friendly, currency.name ?? string.Empty));
            }
        }

        private static void BuildVehicles(List<WorldAsset> target)
        {
            List<VehicleAsset> raw = new List<VehicleAsset>(256);
            Assets.find(raw);

            for (int i = 0; i < raw.Count; i++)
            {
                VehicleAsset asset = raw[i];
                if (asset == null)
                {
                    continue;
                }

                string guidStr = asset.GUID != Guid.Empty ? asset.GUID.ToString("N") : string.Empty;
                if (asset.id == 0 && string.IsNullOrEmpty(guidStr))
                {
                    continue;
                }

                string friendly = !string.IsNullOrWhiteSpace(asset.vehicleName) ? asset.vehicleName.Trim() : asset.name;
                target.Add(WorldAsset.Vehicle(asset.id, friendly, guidStr, asset.name ?? string.Empty, FromUnturnedRarity(asset.rarity)));
            }

            target.Sort(CompareAssets);
        }

        private static void BuildAnimals(List<WorldAsset> target)
        {
            List<AnimalAsset> raw = new List<AnimalAsset>(64);
            Assets.find(raw);

            for (int i = 0; i < raw.Count; i++)
            {
                AnimalAsset asset = raw[i];
                if (asset == null)
                {
                    continue;
                }

                string guidStr = asset.GUID != Guid.Empty ? asset.GUID.ToString("N") : string.Empty;
                if (asset.id == 0 && string.IsNullOrEmpty(guidStr))
                {
                    continue;
                }

                string friendly = !string.IsNullOrWhiteSpace(asset.animalName) ? asset.animalName.Trim() : asset.name;
                target.Add(WorldAsset.Animal(asset.id, friendly, guidStr, asset.name ?? string.Empty));
            }

            target.Sort(CompareAssets);
        }

        private static void BuildWeathers(List<WorldAsset> target)
        {
            List<WeatherAssetBase> raw = new List<WeatherAssetBase>(32);
            Assets.find(raw);

            for (int i = 0; i < raw.Count; i++)
            {
                WeatherAssetBase asset = raw[i];
                if (asset == null || asset.GUID == Guid.Empty)
                {
                    continue;
                }

                string guidStr = asset.GUID.ToString("N");
                string friendly = !string.IsNullOrWhiteSpace(asset.FriendlyName) ? asset.FriendlyName.Trim() : asset.name;
                target.Add(WorldAsset.Weather(guidStr, friendly, asset.name ?? string.Empty));
            }

            target.Sort((a, b) => string.Compare(a.FriendlyName, b.FriendlyName, StringComparison.OrdinalIgnoreCase));
        }

        private static void BuildQuests(List<WorldAsset> target)
        {
            List<QuestAsset> raw = new List<QuestAsset>(128);
            Assets.find(raw);

            for (int i = 0; i < raw.Count; i++)
            {
                QuestAsset asset = raw[i];
                if (asset == null)
                {
                    continue;
                }

                string guidStr = asset.GUID != Guid.Empty ? asset.GUID.ToString("N") : string.Empty;
                if (asset.id == 0 && string.IsNullOrEmpty(guidStr))
                {
                    continue;
                }

                string friendly = !string.IsNullOrWhiteSpace(asset.questName) ? asset.questName.Trim() : asset.name;
                target.Add(WorldAsset.Quest(asset.id, friendly, guidStr, asset.name ?? string.Empty));
            }

            target.Sort(CompareAssets);
        }

        private static ItemAsset ResolveItemAssetFallback(AssetIconKey iconKey)
        {
            try
            {
                if (!string.IsNullOrEmpty(iconKey.Guid) && Guid.TryParse(iconKey.Guid, out Guid parsedGuid))
                {
                    ItemAsset byGuid = Assets.find(parsedGuid) as ItemAsset;
                    if (byGuid != null)
                    {
                        return byGuid;
                    }
                }

                if (iconKey.Id > 0)
                {
                    return Assets.find(EAssetType.ITEM, iconKey.Id) as ItemAsset;
                }
            }
            catch
            {
                // Ignore lookup edge cases.
            }

            return null;
        }

        private static int CompareAssets(WorldAsset a, WorldAsset b)
        {
            if (a.Id > 0 && b.Id > 0)
            {
                return a.Id.CompareTo(b.Id);
            }

            if (a.Id > 0)
            {
                return -1;
            }

            if (b.Id > 0)
            {
                return 1;
            }

            return string.Compare(a.FriendlyName, b.FriendlyName, StringComparison.OrdinalIgnoreCase);
        }

        private static ItemRarityTier FromUnturnedRarity(EItemRarity rarity)
        {
            switch (rarity)
            {
                case EItemRarity.UNCOMMON: return ItemRarityTier.Uncommon;
                case EItemRarity.RARE: return ItemRarityTier.Rare;
                case EItemRarity.EPIC: return ItemRarityTier.Epic;
                case EItemRarity.LEGENDARY: return ItemRarityTier.Legendary;
                case EItemRarity.MYTHICAL: return ItemRarityTier.Mythical;
                default: return ItemRarityTier.Common;
            }
        }

        private static EItemRarity ToUnturnedRarity(ItemRarityTier rarity)
        {
            switch (rarity)
            {
                case ItemRarityTier.Uncommon: return EItemRarity.UNCOMMON;
                case ItemRarityTier.Rare: return EItemRarity.RARE;
                case ItemRarityTier.Epic: return EItemRarity.EPIC;
                case ItemRarityTier.Legendary: return EItemRarity.LEGENDARY;
                case ItemRarityTier.Mythical: return EItemRarity.MYTHICAL;
                default: return EItemRarity.COMMON;
            }
        }

        private static string FormatItemType(EItemType type)
        {
            switch (type)
            {
                case EItemType.GUN: return "枪械";
                case EItemType.MELEE: return "近战";
                case EItemType.THROWABLE: return "投掷物";
                case EItemType.MAGAZINE: return "弹匣";
                case EItemType.SIGHT: return "瞄具";
                case EItemType.BARREL: return "枪口";
                case EItemType.TACTICAL: return "战术配件";
                case EItemType.GRIP: return "握把";
                case EItemType.MEDICAL: return "医疗";
                case EItemType.FOOD: return "食物";
                case EItemType.WATER: return "饮品";
                case EItemType.BACKPACK: return "背包";
                case EItemType.VEST: return "背心";
                case EItemType.SHIRT: return "上衣";
                case EItemType.PANTS: return "裤子";
                case EItemType.HAT: return "头盔/帽子";
                case EItemType.MASK: return "面具";
                case EItemType.GLASSES: return "眼镜";
                case EItemType.BARRICADE: return "路障/家具";
                case EItemType.STRUCTURE: return "建筑结构";
                case EItemType.STORAGE: return "储物箱";
                case EItemType.GENERATOR: return "发电机";
                case EItemType.FUEL: return "燃料";
                case EItemType.TOOL: return "工具";
                case EItemType.SUPPLY: return "材料";
                case EItemType.FISHER: return "钓具";
                case EItemType.FARM: return "种子";
                case EItemType.OPTIC: return "望远镜";
                case EItemType.TRAP: return "陷阱";
                case EItemType.BEACON: return "尸潮信标";
                case EItemType.VEHICLE_REPAIR_TOOL: return "修车工具";
                case EItemType.TIRE: return "轮胎";
                case EItemType.COMPASS: return "指南针";
                case EItemType.MAP: return "地图/GPS";
                case EItemType.CHARGE: return "炸药";
                case EItemType.DETONATOR: return "引爆器";
                default: return type.ToString();
            }
        }
    }
}
