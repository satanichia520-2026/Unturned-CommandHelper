using System;
using System.Collections.Generic;

namespace CommandHelper.Core
{
    internal enum OptionalLeadingPlayerMode
    {
        None,
        /// <summary>
        /// If Separator == '/' and segment 0 matches an online player, shift subsequent slots by 1,
        /// without proactively injecting "&lt;player&gt;/" at segment 0 (e.g. /teleport, /experience, /reputation, /quest, /flag).
        /// </summary>
        ShiftOnly,
        /// <summary>
        /// ShiftOnly plus proactively suggest online players with trailing "/" at segment 0 when &gt;1 players
        /// are online (e.g. /give, /vehicle, /animal).
        /// </summary>
        ProactiveWithSlash
    }

    internal readonly struct LiteralChoice
    {
        public string Token { get; }
        public string Description { get; }

        public LiteralChoice(string token, string description)
        {
            Token = token ?? string.Empty;
            Description = description ?? string.Empty;
        }
    }

    internal enum SuggestionProviderKind
    {
        Assets,
        Players,
        Locations,
        DayCycleTimes,
        CommandNames,
        Choices
    }

    internal sealed class SuggestionProvider
    {
        public static readonly SuggestionProvider Locations = new SuggestionProvider(SuggestionProviderKind.Locations);
        public static readonly SuggestionProvider DayCycleTimes = new SuggestionProvider(SuggestionProviderKind.DayCycleTimes);
        public static readonly SuggestionProvider CommandNames = new SuggestionProvider(SuggestionProviderKind.CommandNames);

        public static readonly LiteralChoice[] WeatherPresetChoices =
        {
            new LiteralChoice("none", "清除/重置当前天气"),
            new LiteralChoice("storm", "切换暴风雨 (Default Rain)"),
            new LiteralChoice("blizzard", "切换暴风雪 (Default Snow)"),
            new LiteralChoice("disable", "禁用自动天气循环"),
            new LiteralChoice("0", "取消自定义天气")
        };

        public static readonly LiteralChoice[] StandardAmountChoices =
        {
            new LiteralChoice("1", "1"),
            new LiteralChoice("5", "5"),
            new LiteralChoice("10", "10"),
            new LiteralChoice("20", "20"),
            new LiteralChoice("50", "50"),
            new LiteralChoice("100", "100")
        };

        public static readonly LiteralChoice[] GiveAmountChoices =
        {
            new LiteralChoice("1", "1 个"),
            new LiteralChoice("5", "5 个"),
            new LiteralChoice("10", "10 个"),
            new LiteralChoice("20", "20 个"),
            new LiteralChoice("50", "50 个"),
            new LiteralChoice("100", "100 个"),
            new LiteralChoice("255", "255 个（单次上限）")
        };

        public static readonly LiteralChoice[] MoneyChoices =
        {
            new LiteralChoice("100", "100"),
            new LiteralChoice("500", "500"),
            new LiteralChoice("1000", "1,000"),
            new LiteralChoice("5000", "5,000"),
            new LiteralChoice("10000", "10,000")
        };

        public SuggestionProviderKind Kind { get; }
        public AssetCategory AssetCategory { get; }
        public int MaxCandidates { get; }
        public bool AppendSlash { get; }
        public bool OnlyWhenMultiplePlayers { get; }
        public IReadOnlyList<LiteralChoice> LiteralChoices { get; }
        public int BaseScore { get; }

        private SuggestionProvider(
            SuggestionProviderKind kind,
            AssetCategory assetCategory = AssetCategory.Item,
            int maxCandidates = 60,
            bool appendSlash = false,
            bool onlyWhenMultiplePlayers = false,
            IReadOnlyList<LiteralChoice> literalChoices = null,
            int baseScore = 650)
        {
            Kind = kind;
            AssetCategory = assetCategory;
            MaxCandidates = maxCandidates;
            AppendSlash = appendSlash;
            OnlyWhenMultiplePlayers = onlyWhenMultiplePlayers;
            LiteralChoices = literalChoices ?? Array.Empty<LiteralChoice>();
            BaseScore = baseScore;
        }

        public static SuggestionProvider Assets(AssetCategory category, int maxCandidates)
        {
            return new SuggestionProvider(
                SuggestionProviderKind.Assets,
                assetCategory: category,
                maxCandidates: maxCandidates);
        }

        public static SuggestionProvider Players(bool appendSlash = false, bool onlyWhenMultiplePlayers = false)
        {
            return new SuggestionProvider(
                SuggestionProviderKind.Players,
                appendSlash: appendSlash,
                onlyWhenMultiplePlayers: onlyWhenMultiplePlayers);
        }

        public static SuggestionProvider Choices(IReadOnlyList<LiteralChoice> choices, int baseScore = 650)
        {
            return new SuggestionProvider(
                SuggestionProviderKind.Choices,
                literalChoices: choices,
                baseScore: baseScore);
        }
    }

    internal sealed class ArgumentSlot
    {
        public static readonly ArgumentSlot Empty = new ArgumentSlot(Array.Empty<SuggestionProvider>());

        public IReadOnlyList<SuggestionProvider> Providers { get; }

        public ArgumentSlot(params SuggestionProvider[] providers)
        {
            Providers = providers ?? Array.Empty<SuggestionProvider>();
        }

        public ArgumentSlot(IReadOnlyList<SuggestionProvider> providers)
        {
            Providers = providers ?? Array.Empty<SuggestionProvider>();
        }

        public static ArgumentSlot ParseDsl(string slotExpression)
        {
            if (string.IsNullOrWhiteSpace(slotExpression))
            {
                return Empty;
            }

            string[] rawParts = slotExpression.Split('+');
            List<SuggestionProvider> providers = new List<SuggestionProvider>(rawParts.Length + 1);

            for (int i = 0; i < rawParts.Length; i++)
            {
                string part = rawParts[i].Trim();
                if (string.IsNullOrEmpty(part))
                {
                    continue;
                }

                AppendProvidersFromToken(part, providers);
            }

            return providers.Count == 0 ? Empty : new ArgumentSlot(providers);
        }

        public static ArgumentSlot[] ParseDslList(IReadOnlyList<string> slotExpressions)
        {
            if (slotExpressions == null || slotExpressions.Count == 0)
            {
                return Array.Empty<ArgumentSlot>();
            }

            ArgumentSlot[] slots = new ArgumentSlot[slotExpressions.Count];
            for (int i = 0; i < slotExpressions.Count; i++)
            {
                slots[i] = ParseDsl(slotExpressions[i]);
            }

            return slots;
        }

        private static void AppendProvidersFromToken(string token, List<SuggestionProvider> target)
        {
            if (token.StartsWith("preset:", StringComparison.OrdinalIgnoreCase))
            {
                string choicesRaw = token.Substring("preset:".Length);
                SuggestionProvider pipeProvider = BuildPipeChoicesProvider(choicesRaw);
                if (pipeProvider != null)
                {
                    target.Add(pipeProvider);
                }
                return;
            }

            if (token.IndexOf('|') >= 0)
            {
                SuggestionProvider pipeProvider = BuildPipeChoicesProvider(token);
                if (pipeProvider != null)
                {
                    target.Add(pipeProvider);
                }
                return;
            }

            switch (token.ToLowerInvariant())
            {
                case "item":
                case "items":
                    target.Add(SuggestionProvider.Assets(AssetCategory.Item, 60));
                    break;

                case "vehicle":
                case "vehicles":
                    target.Add(SuggestionProvider.Assets(AssetCategory.Vehicle, 60));
                    break;

                case "animal":
                case "animals":
                    target.Add(SuggestionProvider.Assets(AssetCategory.Animal, 50));
                    break;

                case "weather":
                case "weathers":
                    target.Add(SuggestionProvider.Choices(SuggestionProvider.WeatherPresetChoices, baseScore: 760));
                    target.Add(SuggestionProvider.Assets(AssetCategory.Weather, 30));
                    break;

                case "quest":
                case "quests":
                    target.Add(SuggestionProvider.Assets(AssetCategory.Quest, 50));
                    break;

                case "player":
                case "players":
                    target.Add(SuggestionProvider.Players(appendSlash: false, onlyWhenMultiplePlayers: false));
                    break;

                case "location":
                case "locations":
                    target.Add(SuggestionProvider.Locations);
                    break;

                case "time":
                case "daytime":
                    target.Add(SuggestionProvider.DayCycleTimes);
                    break;

                case "amount":
                case "count":
                case "qty":
                    target.Add(SuggestionProvider.Choices(SuggestionProvider.StandardAmountChoices, baseScore: 650));
                    break;

                case "give_amount":
                    target.Add(SuggestionProvider.Choices(SuggestionProvider.GiveAmountChoices, baseScore: 650));
                    break;

                case "money":
                case "number":
                case "num":
                case "exp":
                    target.Add(SuggestionProvider.Choices(SuggestionProvider.MoneyChoices, baseScore: 650));
                    break;

                case "command":
                case "cmd":
                    target.Add(SuggestionProvider.CommandNames);
                    break;

                case "text":
                case "any":
                case "string":
                case "name":
                case "reason":
                case "message":
                case "id":
                case "steamid":
                    break;
            }
        }

        private static SuggestionProvider BuildPipeChoicesProvider(string pipeDelimited)
        {
            if (string.IsNullOrWhiteSpace(pipeDelimited))
            {
                return null;
            }

            string[] raw = pipeDelimited.Split('|');
            List<LiteralChoice> choices = new List<LiteralChoice>(raw.Length);
            for (int i = 0; i < raw.Length; i++)
            {
                string choice = raw[i].Trim();
                if (!string.IsNullOrEmpty(choice))
                {
                    choices.Add(new LiteralChoice(choice, GetFriendlyChoiceDescription(choice)));
                }
            }

            return choices.Count == 0 ? null : SuggestionProvider.Choices(choices, baseScore: 720);
        }

        private static string GetFriendlyChoiceDescription(string choice)
        {
            switch (choice.ToLowerInvariant())
            {
                case "accept": return "接受请求 (accept)";
                case "deny": return "拒绝请求 (deny)";
                case "cancel": return "取消请求 (cancel)";
                case "wp": return "地图右键标点 (Waypoint)";
                case "bed": return "已绑定的床位 (Bed)";
                default: return "预设选项";
            }
        }
    }

    internal sealed class CommandSpec
    {
        public string Name { get; }
        public string Syntax { get; }
        public string Description { get; }
        public CommandSource Source { get; }
        public char Separator { get; }
        public IReadOnlyList<ArgumentSlot> Slots { get; }
        public OptionalLeadingPlayerMode OptionalLeadingPlayer { get; }
        public bool RequiresCheats { get; }
        public bool TakesArguments { get; }
        public int Priority { get; }

        public CommandSpec(
            string name,
            string syntax,
            string description,
            CommandSource source,
            char separator,
            IReadOnlyList<ArgumentSlot> slots,
            OptionalLeadingPlayerMode optionalLeadingPlayer,
            bool requiresCheats,
            bool takesArguments,
            int priority)
        {
            Name = name ?? string.Empty;
            Syntax = !string.IsNullOrWhiteSpace(syntax) ? syntax.Trim() : Name;
            Description = description ?? string.Empty;
            Source = source;
            Separator = separator == '/' ? '/' : ' ';
            Slots = slots ?? Array.Empty<ArgumentSlot>();
            OptionalLeadingPlayer = optionalLeadingPlayer;
            RequiresCheats = requiresCheats;
            TakesArguments = takesArguments;
            Priority = Math.Max(0, Math.Min(300, priority));
        }

        public string FormatSubtitle()
        {
            string body = !string.IsNullOrWhiteSpace(Description) ? Description : Syntax;
            switch (Source)
            {
                case CommandSource.UserCustom:
                    return $"[自定义] {body}";
                case CommandSource.BuiltInPluginPreset:
                    return $"[插件] {body}";
                default:
                    return body;
            }
        }

        public string FormatUsageLine(char prefix)
        {
            return $"{prefix}{Syntax}  —  {FormatSubtitle()}";
        }

        public static bool InferTakesArguments(string syntax, IReadOnlyList<ArgumentSlot> slots)
        {
            if (slots != null && slots.Count > 0)
            {
                return true;
            }

            if (string.IsNullOrWhiteSpace(syntax))
            {
                return false;
            }

            return syntax.IndexOf(' ') >= 0
                || syntax.IndexOf('<') >= 0
                || syntax.IndexOf('[') >= 0;
        }

        public static CommandSpec CreateAlias(CommandSpec primary, string aliasName)
        {
            string aliasSyntax = ReplaceLeadingCommandToken(primary.Syntax, primary.Name, aliasName);
            string aliasDesc = string.IsNullOrEmpty(primary.Description)
                ? $"/{primary.Name} 别名"
                : $"{primary.Description}（/{primary.Name} 别名）";

            return new CommandSpec(
                name: aliasName,
                syntax: aliasSyntax,
                description: aliasDesc,
                source: primary.Source,
                separator: primary.Separator,
                slots: primary.Slots,
                optionalLeadingPlayer: primary.OptionalLeadingPlayer,
                requiresCheats: primary.RequiresCheats,
                takesArguments: primary.TakesArguments,
                priority: Math.Max(0, primary.Priority - 5));
        }

        public static string NormalizeCommandName(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return string.Empty;
            }

            string trimmed = raw.Trim();
            while (trimmed.Length > 0 && (trimmed[0] == '/' || trimmed[0] == '@'))
            {
                trimmed = trimmed.Substring(1).TrimStart();
            }

            int space = trimmed.IndexOf(' ');
            if (space >= 0)
            {
                trimmed = trimmed.Substring(0, space);
            }

            return trimmed;
        }

        private static string ReplaceLeadingCommandToken(string syntax, string originalName, string aliasName)
        {
            if (string.IsNullOrWhiteSpace(syntax))
            {
                return aliasName;
            }

            if (syntax.StartsWith(originalName, StringComparison.OrdinalIgnoreCase))
            {
                int nextIdx = originalName.Length;
                if (nextIdx == syntax.Length || syntax[nextIdx] == ' ')
                {
                    return aliasName + syntax.Substring(nextIdx);
                }
            }

            return syntax;
        }
    }
}
