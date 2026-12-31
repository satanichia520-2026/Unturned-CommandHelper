using System;
using System.Collections.Generic;

namespace CommandHelper.Core
{
    internal static class BuiltInCatalogData
    {
        public const string DefaultUserCommandsJson = @"{
  ""tpa"": {
    ""Enabled"": false,
    ""Description"": ""向玩家发送传送请求，或接受/拒绝请求（示例，按需启用）"",
    ""Syntax"": ""tpa <玩家|accept|deny|cancel>"",
    ""Separator"": "" "",
    ""Args"": ""player+accept|deny|cancel"",
    ""Aliases"": """",
    ""RequiresCheats"": false,
    ""Priority"": 85
  },
  ""buy"": {
    ""Enabled"": false,
    ""Description"": ""向服务器商店购买物品（示例，支持中英文/ID 模糊搜物品）"",
    ""Syntax"": ""buy <物品ID或名> [数量]"",
    ""Separator"": "" "",
    ""Args"": ""item, amount"",
    ""Aliases"": """",
    ""RequiresCheats"": false,
    ""Priority"": 80
  },
  ""home"": {
    ""Enabled"": false,
    ""Description"": ""传送到已设置的家（示例，可把 Args 改成你自己的家名如 base|farm）"",
    ""Syntax"": ""home [家名]"",
    ""Separator"": "" "",
    ""Args"": ""base|farm"",
    ""Aliases"": """",
    ""RequiresCheats"": false,
    ""Priority"": 75
  }
}";

        public static readonly IReadOnlyList<CommandSpec> CuratedVanillaSpecs = BuildCuratedVanillaSpecs();
        public static readonly IReadOnlyList<CommandSpec> BuiltInPluginPresetSpecs = BuildPluginPresetSpecs();

        private static IReadOnlyList<CommandSpec> BuildCuratedVanillaSpecs()
        {
            ArgumentSlot itemSlot = new ArgumentSlot(SuggestionProvider.Assets(AssetCategory.Item, 60));
            ArgumentSlot giveAmountSlot = new ArgumentSlot(SuggestionProvider.Choices(SuggestionProvider.GiveAmountChoices, baseScore: 650));
            ArgumentSlot vehicleSlot = new ArgumentSlot(SuggestionProvider.Assets(AssetCategory.Vehicle, 60));
            ArgumentSlot animalSlot = new ArgumentSlot(SuggestionProvider.Assets(AssetCategory.Animal, 50));
            ArgumentSlot questSlot = new ArgumentSlot(SuggestionProvider.Assets(AssetCategory.Quest, 50));
            ArgumentSlot weatherSlot = new ArgumentSlot(
                SuggestionProvider.Choices(SuggestionProvider.WeatherPresetChoices, baseScore: 760),
                SuggestionProvider.Assets(AssetCategory.Weather, 30));
            ArgumentSlot teleportSlot = new ArgumentSlot(
                SuggestionProvider.Choices(
                    new[]
                    {
                        new LiteralChoice("wp", "传送到地图右键标点 (Waypoint)"),
                        new LiteralChoice("bed", "传送到已绑定的床位 (Bed)")
                    },
                    baseScore: 760),
                SuggestionProvider.Locations,
                SuggestionProvider.Players(appendSlash: false, onlyWhenMultiplePlayers: true));
            ArgumentSlot timeSlot = new ArgumentSlot(SuggestionProvider.DayCycleTimes);
            ArgumentSlot expSlot = new ArgumentSlot(
                SuggestionProvider.Choices(
                    new[]
                    {
                        new LiteralChoice("100", "+100 经验值"),
                        new LiteralChoice("500", "+500 经验值"),
                        new LiteralChoice("1000", "+1,000 经验值"),
                        new LiteralChoice("5000", "+5,000 经验值"),
                        new LiteralChoice("10000", "+10,000 经验值"),
                        new LiteralChoice("50000", "+50,000 经验值")
                    },
                    baseScore: 650));
            ArgumentSlot repSlot = new ArgumentSlot(
                SuggestionProvider.Choices(
                    new[]
                    {
                        new LiteralChoice("100", "+100 声望（善良）"),
                        new LiteralChoice("500", "+500 声望（典范）"),
                        new LiteralChoice("-100", "-100 声望（恶棍）"),
                        new LiteralChoice("-500", "-500 声望（恶名）")
                    },
                    baseScore: 650));
            ArgumentSlot cycleSlot = new ArgumentSlot(
                SuggestionProvider.Choices(
                    new[]
                    {
                        new LiteralChoice("600", "10 分钟一昼夜"),
                        new LiteralChoice("1800", "30 分钟一昼夜"),
                        new LiteralChoice("3600", "60 分钟一昼夜（默认）"),
                        new LiteralChoice("7200", "120 分钟一昼夜")
                    },
                    baseScore: 650));
            ArgumentSlot cameraSlot = new ArgumentSlot(
                SuggestionProvider.Choices(
                    new[]
                    {
                        new LiteralChoice("Both", "第一/第三人称皆可"),
                        new LiteralChoice("First", "仅第一人称"),
                        new LiteralChoice("Third", "仅第三人称"),
                        new LiteralChoice("Vehicle", "仅载具内第三人称")
                    },
                    baseScore: 650));
            ArgumentSlot modeSlot = new ArgumentSlot(
                SuggestionProvider.Choices(
                    new[]
                    {
                        new LiteralChoice("Easy", "简单模式"),
                        new LiteralChoice("Normal", "普通模式"),
                        new LiteralChoice("Hard", "困难模式")
                    },
                    baseScore: 650));
            ArgumentSlot playerSlot = new ArgumentSlot(SuggestionProvider.Players(appendSlash: false, onlyWhenMultiplePlayers: false));
            ArgumentSlot helpSlot = new ArgumentSlot(SuggestionProvider.CommandNames);

            List<CommandSpec> list = new List<CommandSpec>(32);

            void Add(
                string name,
                string syntax,
                string desc,
                bool cheats,
                bool takesArgs,
                int priority,
                OptionalLeadingPlayerMode leadingPlayer = OptionalLeadingPlayerMode.None,
                params ArgumentSlot[] slots)
            {
                list.Add(new CommandSpec(
                    name: name,
                    syntax: syntax,
                    description: desc,
                    source: CommandSource.CuratedVanilla,
                    separator: '/',
                    slots: slots,
                    optionalLeadingPlayer: leadingPlayer,
                    requiresCheats: cheats,
                    takesArguments: takesArgs,
                    priority: priority));
            }

            Add("give", "give [玩家]/<物品ID或名>/[数量]", "给予物品或货币（支持中英文/ID模糊搜索）", true, true, 120, OptionalLeadingPlayerMode.ProactiveWithSlash, itemSlot, giveAmountSlot);
            Add("vehicle", "vehicle [玩家]/<载具ID或名>", "在面前生成指定载具", true, true, 115, OptionalLeadingPlayerMode.ProactiveWithSlash, vehicleSlot);
            Add("teleport", "teleport [玩家]/<地标|wp|bed|玩家>", "传送到地标、地图标点、床或玩家", true, true, 110, OptionalLeadingPlayerMode.ShiftOnly, teleportSlot);
            Add("day", "day", "立刻切换为白天", true, false, 105);
            Add("night", "night", "立刻切换为黑夜", true, false, 100);
            Add("weather", "weather <none|storm|blizzard|天气GUID>", "切换或清除天气", true, true, 98, OptionalLeadingPlayerMode.None, weatherSlot);
            Add("airdrop", "airdrop", "立刻召唤一次空投运输机", true, false, 95);
            Add("time", "time <秒数>", "直接设置当前时间点", true, true, 92, OptionalLeadingPlayerMode.None, timeSlot);
            Add("experience", "experience [玩家]/<数值>", "给予经验值", true, true, 90, OptionalLeadingPlayerMode.ShiftOnly, expSlot);
            Add("animal", "animal [玩家]/<动物ID或名>", "生成指定动物", true, true, 85, OptionalLeadingPlayerMode.ProactiveWithSlash, animalSlot);
            Add("reputation", "reputation [玩家]/<数值>", "增减声望值（正数善良/负数恶棍）", true, true, 80, OptionalLeadingPlayerMode.ShiftOnly, repSlot);
            Add("quest", "quest [玩家]/<任务ID或GUID>", "直接给予指定任务", true, true, 75, OptionalLeadingPlayerMode.ShiftOnly, questSlot);
            Add("flag", "flag [玩家]/<FlagID>/<数值>", "修改 NPC 任务/事件标志位", true, true, 72, OptionalLeadingPlayerMode.ShiftOnly);
            Add("cycle", "cycle <秒数>", "修改昼夜循环总时长", false, true, 68, OptionalLeadingPlayerMode.None, cycleSlot);
            Add("save", "save", "立刻保存当前世界与玩家存档", false, false, 65);
            Add("help", "help [指令名]", "查看指令帮助说明", false, true, 60, OptionalLeadingPlayerMode.None, helpSlot);
            Add("players", "players", "查看当前在线玩家列表", false, false, 55);
            Add("kill", "kill <玩家>", "击杀指定玩家", false, true, 50, OptionalLeadingPlayerMode.None, playerSlot);
            Add("slay", "slay <玩家>/[原因]", "处决并封禁指定玩家", false, true, 48, OptionalLeadingPlayerMode.None, playerSlot);
            Add("spy", "spy <玩家>", "截取指定玩家的游戏画面", false, true, 45, OptionalLeadingPlayerMode.None, playerSlot);
            Add("camera", "camera <Both|First|Third|Vehicle>", "修改允许的视角模式", false, true, 44, OptionalLeadingPlayerMode.None, cameraSlot);
            Add("mode", "mode <Easy|Normal|Hard>", "修改游戏难度模式", false, true, 42, OptionalLeadingPlayerMode.None, modeSlot);
            Add("say", "say <消息>/[R]/[G]/[B]", "以系统公告发送消息", false, true, 40);
            Add("destroyDrivenVehicle", "destroyDrivenVehicle", "销毁当前正在驾驶的载具", true, false, 38);
            Add("kick", "kick <玩家>/[原因]", "踢出指定玩家", false, true, 35, OptionalLeadingPlayerMode.None, playerSlot);
            Add("ban", "ban <玩家>/[原因]/[秒数]", "封禁指定玩家", false, true, 34, OptionalLeadingPlayerMode.None, playerSlot);
            Add("unban", "unban <SteamID>", "解封指定玩家", false, true, 33);
            Add("admin", "admin <玩家>", "授予管理员权限", false, true, 32, OptionalLeadingPlayerMode.None, playerSlot);
            Add("unadmin", "unadmin <玩家>", "撤销管理员权限", false, true, 31, OptionalLeadingPlayerMode.None, playerSlot);
            Add("reload", "reload", "重载资源配置", false, false, 30);
            Add("shutdown", "shutdown [秒数]/[原因]", "关闭服务器", false, true, 25);

            return list;
        }

        private static IReadOnlyList<CommandSpec> BuildPluginPresetSpecs()
        {
            List<CommandSpec> primaryList = new List<CommandSpec>(36);
            HashSet<string> primaryNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<(string alias, CommandSpec primary)> pendingAliases = new List<(string, CommandSpec)>();

            void Add(string name, string syntax, string desc, string argsDsl, int priority = 65, string aliases = null)
            {
                ArgumentSlot[] slots = ParseCommaSeparatedDsl(argsDsl);
                bool takesArgs = CommandSpec.InferTakesArguments(syntax, slots);
                CommandSpec spec = new CommandSpec(
                    name: name,
                    syntax: syntax,
                    description: desc,
                    source: CommandSource.BuiltInPluginPreset,
                    separator: ' ',
                    slots: slots,
                    optionalLeadingPlayer: OptionalLeadingPlayerMode.None,
                    requiresCheats: false,
                    takesArguments: takesArgs,
                    priority: priority);

                primaryList.Add(spec);
                primaryNames.Add(name);

                if (!string.IsNullOrWhiteSpace(aliases))
                {
                    string[] parts = aliases.Split(',');
                    for (int i = 0; i < parts.Length; i++)
                    {
                        string alias = CommandSpec.NormalizeCommandName(parts[i]);
                        if (!string.IsNullOrEmpty(alias)
                            && !string.Equals(alias, name, StringComparison.OrdinalIgnoreCase))
                        {
                            pendingAliases.Add((alias, spec));
                        }
                    }
                }
            }

            // Teleport & TPA plugins
            Add("tpa", "tpa <玩家|accept|deny|cancel>", "向玩家发送传送请求或处理收到的请求", "player+accept|deny|cancel", 88);
            Add("tpaccept", "tpaccept", "接受收到的传送请求", "", 84);
            Add("tpdeny", "tpdeny", "拒绝收到的传送请求", "", 80);
            Add("tphere", "tphere <玩家>", "将指定玩家传送到自己身边", "player", 72);
            Add("tp", "tp <地标|wp|bed|玩家>", "传送到地标、标点、床或玩家（插件快捷指令）", "location+wp|bed+player", 86);
            Add("home", "home [家名]", "传送回已设置的家/床位", "", 85);
            Add("sethome", "sethome [家名]", "将当前位置设为家", "", 76);
            Add("delhome", "delhome <家名>", "删除已设置的家", "", 64);
            Add("homes", "homes", "查看已设置的家列表", "", 66);
            Add("warp", "warp <传送点>", "传送到服务器公共传送点", "", 78);
            Add("warps", "warps", "查看服务器公共传送点列表", "", 65);
            Add("back", "back", "返回上次死亡或传送前的位置", "", 78);

            // Kits, Vault & Economy plugins
            Add("kits", "kits", "查看可领取的礼包列表", "", 82);
            Add("kit", "kit <礼包名>", "领取指定礼包", "", 84);
            Add("vault", "vault [仓库名]", "打开个人虚拟仓库", "", 82);
            Add("trash", "trash", "打开垃圾桶销毁不需要的物品", "", 70);
            Add("shop", "shop [物品ID或名]", "查询服务器商店物品价格", "item", 76);
            Add("buy", "buy <物品ID或名> [数量]", "向服务器商店购买物品", "item, amount", 84);
            Add("sell", "sell <物品ID或名> [数量]", "向服务器商店出售物品", "item, amount", 80);
            Add("balance", "balance", "查看当前服务器货币余额", "", 74, aliases: "bal");
            Add("pay", "pay <玩家> <金额>", "向其他玩家转账", "player, money", 74);

            // RocketMod / OpenMod common utilities & admin shortcuts
            Add("i", "i <物品ID或名> [数量]", "给予物品（RocketMod /give 快捷指令）", "item, amount", 86);
            Add("v", "v <载具ID或名>", "生成载具（RocketMod /vehicle 快捷指令）", "vehicle", 84);
            Add("p", "p [玩家]", "查看权限组或在线玩家信息", "player", 68);
            Add("suicide", "suicide", "立刻自杀重生", "", 62);
            Add("heal", "heal [玩家]", "恢复满血、饥饿、口渴与感染度", "player", 74);
            Add("god", "god [玩家]", "开关无敌模式", "player", 72);
            Add("vanish", "vanish [玩家]", "开关隐身模式", "player", 70);
            Add("jump", "jump", "瞬移到准星指向的位置", "", 70);
            Add("ascend", "ascend [高度]", "向上瞬移指定米数", "amount", 64);
            Add("descend", "descend [高度]", "向下瞬移指定米数", "amount", 64);

            for (int i = 0; i < pendingAliases.Count; i++)
            {
                string alias = pendingAliases[i].alias;
                if (primaryNames.Add(alias))
                {
                    primaryList.Add(CommandSpec.CreateAlias(pendingAliases[i].primary, alias));
                }
            }

            return primaryList;
        }

        private static ArgumentSlot[] ParseCommaSeparatedDsl(string argsDsl)
        {
            if (string.IsNullOrWhiteSpace(argsDsl))
            {
                return Array.Empty<ArgumentSlot>();
            }

            string[] rawParts = argsDsl.Split(',');
            List<string> cleaned = new List<string>(rawParts.Length);
            for (int i = 0; i < rawParts.Length; i++)
            {
                string part = rawParts[i].Trim();
                if (!string.IsNullOrEmpty(part))
                {
                    cleaned.Add(part);
                }
            }

            return ArgumentSlot.ParseDslList(cleaned);
        }
    }
}
