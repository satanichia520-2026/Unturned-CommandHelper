using System;
using System.Collections.Generic;

namespace CommandHelper.Core
{
    /// <summary>
    /// Core command completion engine owning catalog precedence &amp; caching, unified declarative
    /// Argument Slot evaluation, fuzzy asset/command scoring, recent-command weighting, and cheats-warning rules.
    /// </summary>
    public sealed class CommandCompleter
    {
        public const string DefaultUserCommandsJson = BuiltInCatalogData.DefaultUserCommandsJson;

        private const int MaxRecentCommands = 12;

        private readonly IGameWorld world;
        private readonly List<string> recentCommands = new List<string>(MaxRecentCommands + 2);
        private List<CommandSpec> userCustomSpecs = new List<CommandSpec>();
        private int userCustomVersion;

        // Cached Command Catalog keyed by (CommandsVersion, userCustomVersion, EnableCustomCommands, EnableCommonPluginPresets).
        private bool hasCachedCatalog;
        private int cachedCommandsVersion;
        private int cachedUserCustomVersion;
        private bool cachedEnableCustom;
        private bool cachedEnablePresets;
        private Dictionary<string, CommandSpec> cachedCatalogByName = new Dictionary<string, CommandSpec>(StringComparer.OrdinalIgnoreCase);
        private List<CommandSpec> cachedCatalogList = new List<CommandSpec>();

        public CommandCompleter(IGameWorld world)
        {
            this.world = world ?? throw new ArgumentNullException(nameof(world));
        }

        /// <summary>
        /// Evaluates raw chat input into an immutable Completion Result snapshot.
        /// </summary>
        public CompletionResult Evaluate(string rawInput, CompletionOptions options = null)
        {
            if (string.IsNullOrEmpty(rawInput))
            {
                return CompletionResult.Hidden;
            }

            char prefix = rawInput[0];
            if (prefix != '/' && prefix != '@')
            {
                return CompletionResult.Hidden;
            }

            CompletionOptions effectiveOptions = options ?? CompletionOptions.Default;
            SessionSnapshot session = world.GetSession();
            EnsureCatalogUpToDate(session, effectiveOptions);

            string body = rawInput.Substring(1);
            int firstSpace = body.IndexOf(' ');

            if (firstSpace < 0)
            {
                return EvaluateCommandStage(prefix, body, session, effectiveOptions);
            }

            string cmdName = body.Substring(0, firstSpace);
            if (string.IsNullOrEmpty(cmdName))
            {
                // Matches Unturned Commander.execute: "/ give" has an empty command token and is invalid.
                return CompletionResult.Hidden;
            }

            string paramPart = body.Substring(firstSpace + 1);
            return EvaluateParameterStage(prefix, cmdName, paramPart, session, effectiveOptions);
        }

        /// <summary>
        /// Records a submitted command line into the bounded MRU list.
        /// Deliberately does NOT call TrimStart() after prefix, matching Unturned Commander.execute.
        /// </summary>
        public void RecordExecutedCommand(string rawChatText)
        {
            if (string.IsNullOrWhiteSpace(rawChatText))
            {
                return;
            }

            char prefix = rawChatText[0];
            if (prefix != '/' && prefix != '@')
            {
                return;
            }

            string body = rawChatText.Substring(1);
            if (string.IsNullOrEmpty(body) || char.IsWhiteSpace(body[0]))
            {
                return;
            }

            int space = body.IndexOf(' ');
            string cmdName = space >= 0 ? body.Substring(0, space) : body;
            if (string.IsNullOrEmpty(cmdName))
            {
                return;
            }

            for (int i = recentCommands.Count - 1; i >= 0; i--)
            {
                if (string.Equals(recentCommands[i], cmdName, StringComparison.OrdinalIgnoreCase))
                {
                    recentCommands.RemoveAt(i);
                }
            }

            recentCommands.Insert(0, cmdName);
            if (recentCommands.Count > MaxRecentCommands)
            {
                recentCommands.RemoveAt(recentCommands.Count - 1);
            }
        }

        /// <summary>
        /// Parses raw custom_commands.json content and atomically replaces active User Custom specs.
        /// Disabled entries (Enabled == false) are excluded and never suppress lower-precedence sources.
        /// Never throws on malformed JSON.
        /// </summary>
        public UserCommandsLoadResult LoadUserCustomJson(string json)
        {
            UserCommandsLoadResult result = UserCustomJsonParser.Parse(json, out List<CommandSpec> parsedSpecs);
            userCustomSpecs = parsedSpecs;
            userCustomVersion++;
            return result;
        }

        private void EnsureCatalogUpToDate(SessionSnapshot session, CompletionOptions options)
        {
            if (hasCachedCatalog
                && cachedCommandsVersion == session.CommandsVersion
                && cachedUserCustomVersion == userCustomVersion
                && cachedEnableCustom == options.EnableCustomCommands
                && cachedEnablePresets == options.EnableCommonPluginPresets)
            {
                return;
            }

            Dictionary<string, CommandSpec> byName = new Dictionary<string, CommandSpec>(StringComparer.OrdinalIgnoreCase);

            // Strict 4-tier precedence (lowest to highest so higher tiers overwrite cleanly):
            // Built-in Plugin Preset < Registered Fallback < Curated Vanilla < User Custom (Enabled=true)

            if (options.EnableCommonPluginPresets)
            {
                IReadOnlyList<CommandSpec> presets = BuiltInCatalogData.BuiltInPluginPresetSpecs;
                for (int i = 0; i < presets.Count; i++)
                {
                    byName[presets[i].Name] = presets[i];
                }
            }

            IReadOnlyList<RegisteredCommand> registered = world.GetRegisteredCommands();
            if (registered != null)
            {
                for (int i = 0; i < registered.Count; i++)
                {
                    RegisteredCommand reg = registered[i];
                    if (string.IsNullOrWhiteSpace(reg.Name))
                    {
                        continue;
                    }

                    string name = reg.Name.Trim();
                    string syntax = !string.IsNullOrWhiteSpace(reg.Syntax) ? reg.Syntax.Trim() : name;
                    string desc = !string.IsNullOrWhiteSpace(reg.Description) ? reg.Description.Trim() : "自定义或内置指令";
                    bool takesArgs = CommandSpec.InferTakesArguments(syntax, null);

                    byName[name] = new CommandSpec(
                        name: name,
                        syntax: syntax,
                        description: desc,
                        source: CommandSource.RegisteredFallback,
                        separator: '/',
                        slots: Array.Empty<ArgumentSlot>(),
                        optionalLeadingPlayer: OptionalLeadingPlayerMode.None,
                        requiresCheats: false,
                        takesArguments: takesArgs,
                        priority: 0);
                }
            }

            IReadOnlyList<CommandSpec> curated = BuiltInCatalogData.CuratedVanillaSpecs;
            for (int i = 0; i < curated.Count; i++)
            {
                byName[curated[i].Name] = curated[i];
            }

            if (options.EnableCustomCommands && userCustomSpecs != null)
            {
                for (int i = 0; i < userCustomSpecs.Count; i++)
                {
                    byName[userCustomSpecs[i].Name] = userCustomSpecs[i];
                }
            }

            List<CommandSpec> allList = new List<CommandSpec>(byName.Values);

            cachedCatalogByName = byName;
            cachedCatalogList = allList;
            cachedCommandsVersion = session.CommandsVersion;
            cachedUserCustomVersion = userCustomVersion;
            cachedEnableCustom = options.EnableCustomCommands;
            cachedEnablePresets = options.EnableCommonPluginPresets;
            hasCachedCatalog = true;
        }

        private CompletionResult EvaluateCommandStage(
            char prefix,
            string query,
            SessionSnapshot session,
            CompletionOptions options)
        {
            List<Suggestion> items = new List<Suggestion>(Math.Min(cachedCatalogList.Count, 64));

            for (int i = 0; i < cachedCatalogList.Count; i++)
            {
                CommandSpec spec = cachedCatalogList[i];
                int score = ScoreCommandName(spec, query, options.PrioritizeRecentCommands);
                if (score <= 0)
                {
                    continue;
                }

                string trailingSpace = spec.TakesArguments ? " " : string.Empty;
                items.Add(new Suggestion(
                    displayTitle: $"{prefix}{spec.Name}",
                    displaySubtitle: spec.FormatSubtitle(),
                    fullText: $"{prefix}{spec.Name}{trailingSpace}",
                    ghostHint: $"{spec.Name}{trailingSpace}",
                    score: score,
                    source: spec.Source));
            }

            SortSuggestions(items);

            bool shouldShow = items.Count > 0 || string.IsNullOrEmpty(query);
            if (!shouldShow)
            {
                return CompletionResult.Hidden;
            }

            if (items.Count > 0)
            {
                string topCmdName = items[0].DisplayTitle.Substring(1);
                CommandSpec topSpec = cachedCatalogByName.TryGetValue(topCmdName, out CommandSpec found) ? found : null;
                bool requiresCheats = topSpec != null && topSpec.RequiresCheats;
                string usage = topSpec != null ? topSpec.FormatUsageLine(prefix) : $"{prefix}{topCmdName}";

                return new CompletionResult(
                    shouldShow: true,
                    usageLine: usage,
                    requiresCheats: requiresCheats,
                    showCheatsWarning: ShouldWarnCheats(requiresCheats, session, options),
                    stage: CompletionStage.Command,
                    resolvedSource: topSpec?.Source,
                    suggestions: items);
            }

            return new CompletionResult(
                shouldShow: true,
                usageLine: $"未找到匹配 \"{prefix}{query}\" 的指令",
                requiresCheats: false,
                showCheatsWarning: false,
                stage: CompletionStage.Command,
                resolvedSource: null,
                suggestions: items);
        }

        private CompletionResult EvaluateParameterStage(
            char prefix,
            string cmdName,
            string paramPart,
            SessionSnapshot session,
            CompletionOptions options)
        {
            if (!cachedCatalogByName.TryGetValue(cmdName, out CommandSpec spec))
            {
                return new CompletionResult(
                    shouldShow: true,
                    usageLine: $"{prefix}{cmdName}  —  自定义或内置指令",
                    requiresCheats: false,
                    showCheatsWarning: false,
                    stage: CompletionStage.Parameter,
                    resolvedSource: null,
                    suggestions: Array.Empty<Suggestion>());
            }

            List<Suggestion> suggestions = new List<Suggestion>(64);

            if (spec.Slots.Count > 0)
            {
                ParseParameterSegments(
                    prefix,
                    cmdName,
                    paramPart,
                    spec.Separator,
                    out string firstSegment,
                    out int rawSlotIndex,
                    out string activeQuery,
                    out string beforeActive);

                IReadOnlyList<OnlinePlayer> onlinePlayers = null;
                bool hasMultiplePlayers = false;
                bool shiftedForLeadingPlayer = false;

                if (spec.Separator == '/' && spec.OptionalLeadingPlayer != OptionalLeadingPlayerMode.None)
                {
                    onlinePlayers = world.GetOnlinePlayers() ?? Array.Empty<OnlinePlayer>();
                    hasMultiplePlayers = onlinePlayers.Count > 1;

                    if (rawSlotIndex > 0 && MatchesAnyOnlinePlayer(firstSegment, onlinePlayers))
                    {
                        shiftedForLeadingPlayer = true;
                    }
                }

                int effectiveSlotIndex = shiftedForLeadingPlayer ? rawSlotIndex - 1 : rawSlotIndex;

                if (effectiveSlotIndex >= 0 && effectiveSlotIndex < spec.Slots.Count)
                {
                    ArgumentSlot activeSlot = spec.Slots[effectiveSlotIndex];
                    for (int i = 0; i < activeSlot.Providers.Count; i++)
                    {
                        CollectFromProvider(
                            activeSlot.Providers[i],
                            activeQuery,
                            beforeActive,
                            session,
                            ref onlinePlayers,
                            suggestions);
                    }
                }

                // For /give, /vehicle, /animal: proactively suggest "<player>/" at slot 0 when >1 players are online.
                if (rawSlotIndex == 0
                    && spec.Separator == '/'
                    && spec.OptionalLeadingPlayer == OptionalLeadingPlayerMode.ProactiveWithSlash
                    && hasMultiplePlayers)
                {
                    AddPlayerSuggestions(onlinePlayers, activeQuery, beforeActive, appendSlash: true, suggestions);
                }

                DeduplicateSuggestions(suggestions);
                SortSuggestions(suggestions);
            }

            return new CompletionResult(
                shouldShow: true,
                usageLine: spec.FormatUsageLine(prefix),
                requiresCheats: spec.RequiresCheats,
                showCheatsWarning: ShouldWarnCheats(spec.RequiresCheats, session, options),
                stage: CompletionStage.Parameter,
                resolvedSource: spec.Source,
                suggestions: suggestions);
        }

        private void CollectFromProvider(
            SuggestionProvider provider,
            string activeQuery,
            string beforeActive,
            SessionSnapshot session,
            ref IReadOnlyList<OnlinePlayer> cachedPlayers,
            List<Suggestion> target)
        {
            switch (provider.Kind)
            {
                case SuggestionProviderKind.Assets:
                {
                    IReadOnlyList<WorldAsset> assets = world.GetAssets(provider.AssetCategory);
                    if (assets != null && assets.Count > 0)
                    {
                        AddAssetSuggestions(assets, activeQuery, beforeActive, target, provider.MaxCandidates);
                    }
                    break;
                }

                case SuggestionProviderKind.Players:
                {
                    if (cachedPlayers == null)
                    {
                        cachedPlayers = world.GetOnlinePlayers() ?? Array.Empty<OnlinePlayer>();
                    }

                    if (!provider.OnlyWhenMultiplePlayers || cachedPlayers.Count > 1)
                    {
                        AddPlayerSuggestions(cachedPlayers, activeQuery, beforeActive, provider.AppendSlash, target);
                    }
                    break;
                }

                case SuggestionProviderKind.Locations:
                {
                    IReadOnlyList<string> locations = world.GetMapLocations();
                    if (locations != null && locations.Count > 0)
                    {
                        AddLocationSuggestions(locations, activeQuery, beforeActive, target);
                    }
                    break;
                }

                case SuggestionProviderKind.DayCycleTimes:
                {
                    AddDayCycleTimeSuggestions(session.LightingCycle, activeQuery, beforeActive, target);
                    break;
                }

                case SuggestionProviderKind.CommandNames:
                {
                    AddCommandNameSuggestions(activeQuery, beforeActive, target);
                    break;
                }

                case SuggestionProviderKind.Choices:
                {
                    AddChoiceSuggestions(provider.LiteralChoices, activeQuery, beforeActive, target, provider.BaseScore);
                    break;
                }
            }
        }

        private static void ParseParameterSegments(
            char prefix,
            string cmdName,
            string paramPart,
            char separator,
            out string firstSegment,
            out int rawSlotIndex,
            out string activeQuery,
            out string beforeActive)
        {
            if (separator == '/')
            {
                string[] segments = paramPart.Split('/');
                firstSegment = segments.Length > 0 ? segments[0] : string.Empty;
                rawSlotIndex = segments.Length - 1;
                activeQuery = segments[rawSlotIndex];
                beforeActive = rawSlotIndex <= 0
                    ? $"{prefix}{cmdName} "
                    : $"{prefix}{cmdName} {string.Join("/", segments, 0, rawSlotIndex)}/";
                return;
            }

            int lastSpace = paramPart.LastIndexOf(' ');
            if (lastSpace < 0)
            {
                firstSegment = paramPart;
                rawSlotIndex = 0;
                activeQuery = paramPart;
                beforeActive = $"{prefix}{cmdName} ";
                return;
            }

            string completedPart = paramPart.Substring(0, lastSpace + 1);
            string[] completedTokens = completedPart.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            firstSegment = completedTokens.Length > 0 ? completedTokens[0] : string.Empty;
            rawSlotIndex = completedTokens.Length;
            activeQuery = paramPart.Substring(lastSpace + 1);
            beforeActive = $"{prefix}{cmdName} {completedPart}";
        }

        private static void AddAssetSuggestions(
            IReadOnlyList<WorldAsset> entries,
            string query,
            string beforeActive,
            List<Suggestion> target,
            int maxCandidates)
        {
            List<Suggestion> matched = new List<Suggestion>(Math.Min(entries.Count, 128));
            for (int i = 0; i < entries.Count; i++)
            {
                WorldAsset entry = entries[i];
                if (entry == null || string.IsNullOrEmpty(entry.InsertToken))
                {
                    continue;
                }

                int score = ScoreAsset(entry, query);
                if (score <= 0)
                {
                    continue;
                }

                string idLabel = entry.Id > 0
                    ? $"[{entry.Id}]"
                    : (entry.Guid.Length >= 8 ? $"[{entry.Guid.Substring(0, 8)}…]" : string.Empty);

                string sub = string.Equals(entry.FriendlyName, entry.InternalName, StringComparison.OrdinalIgnoreCase)
                    ? entry.CategoryTag
                    : $"{entry.CategoryTag} · {entry.InternalName}";

                matched.Add(new Suggestion(
                    displayTitle: $"{entry.FriendlyName}  {idLabel}",
                    displaySubtitle: sub,
                    fullText: beforeActive + entry.InsertToken,
                    ghostHint: $"{entry.InsertToken} ({entry.FriendlyName})",
                    score: score,
                    iconKey: entry.IconKey,
                    rarity: entry.Rarity));
            }

            SortSuggestions(matched);

            int count = Math.Min(maxCandidates, matched.Count);
            for (int i = 0; i < count; i++)
            {
                target.Add(matched[i]);
            }
        }

        private static void AddLocationSuggestions(
            IReadOnlyList<string> locations,
            string query,
            string beforeActive,
            List<Suggestion> target)
        {
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < locations.Count; i++)
            {
                string raw = locations[i];
                if (string.IsNullOrWhiteSpace(raw))
                {
                    continue;
                }

                string locName = raw.Trim();
                if (!seen.Add(locName))
                {
                    continue;
                }

                int score = ScorePlainText(locName, query);
                if (score <= 0)
                {
                    continue;
                }

                target.Add(new Suggestion(
                    displayTitle: locName,
                    displaySubtitle: "地图地标 (Location)",
                    fullText: beforeActive + locName,
                    ghostHint: locName,
                    score: score));
            }
        }

        private static void AddPlayerSuggestions(
            IReadOnlyList<OnlinePlayer> players,
            string query,
            string beforeActive,
            bool appendSlash,
            List<Suggestion> target)
        {
            if (players == null)
            {
                return;
            }

            for (int i = 0; i < players.Count; i++)
            {
                string playerName = players[i].DisplayName;
                if (string.IsNullOrWhiteSpace(playerName))
                {
                    continue;
                }

                int score = ScorePlainText(playerName, query);
                if (score <= 0)
                {
                    continue;
                }

                string suffix = appendSlash ? "/" : string.Empty;
                target.Add(new Suggestion(
                    displayTitle: playerName,
                    displaySubtitle: "在线玩家",
                    fullText: beforeActive + playerName + suffix,
                    ghostHint: playerName + suffix,
                    score: score - 20));
            }
        }

        private static void AddDayCycleTimeSuggestions(
            DayCycle lightingCycle,
            string query,
            string beforeActive,
            List<Suggestion> target)
        {
            uint cycle = lightingCycle.CycleSeconds > 0 ? lightingCycle.CycleSeconds : 3600u;
            float bias = lightingCycle.Bias > 0.01f ? lightingCycle.Bias : 0.8f;
            float transition = lightingCycle.Transition > 0.001f ? lightingCycle.Transition : 0.05f;

            uint dawn = (uint)(cycle * transition);
            uint noon = (uint)(cycle * (bias * 0.5f));
            uint dusk = (uint)(cycle * bias);
            uint night = (uint)(cycle * Math.Min(0.99f, bias + transition));
            uint midnight = (uint)(cycle * Math.Min(0.99f, bias + (1f - bias) * 0.5f));

            LiteralChoice[] choices =
            {
                new LiteralChoice(dawn.ToString(), $"黎明 / 白天开始（周期 {cycle}s）"),
                new LiteralChoice(noon.ToString(), "正午 / 阳光最足"),
                new LiteralChoice(dusk.ToString(), "黄昏 / 日落"),
                new LiteralChoice(night.ToString(), "入夜 / 黑夜开始"),
                new LiteralChoice(midnight.ToString(), "午夜")
            };

            AddChoiceSuggestions(choices, query, beforeActive, target, baseScore: 700);
        }

        private void AddCommandNameSuggestions(
            string query,
            string beforeActive,
            List<Suggestion> target)
        {
            // Reads the exact same cached Command Catalog used by command-stage & parameter-stage,
            // guaranteeing User Custom overrides apply consistently to /help as well.
            for (int i = 0; i < cachedCatalogList.Count; i++)
            {
                CommandSpec spec = cachedCatalogList[i];
                int score = ScorePlainText(spec.Name, query);
                if (score <= 0)
                {
                    continue;
                }

                target.Add(new Suggestion(
                    displayTitle: spec.Name,
                    displaySubtitle: spec.FormatSubtitle(),
                    fullText: beforeActive + spec.Name,
                    ghostHint: spec.Name,
                    score: score,
                    source: spec.Source));
            }
        }

        private static void AddChoiceSuggestions(
            IReadOnlyList<LiteralChoice> choices,
            string query,
            string beforeActive,
            List<Suggestion> target,
            int baseScore)
        {
            for (int i = 0; i < choices.Count; i++)
            {
                string token = choices[i].Token;
                string desc = choices[i].Description;
                int score = ScorePlainText(token, query);
                if (score <= 0 && !string.IsNullOrEmpty(query) && desc.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    score = 350;
                }

                if (score <= 0)
                {
                    continue;
                }

                target.Add(new Suggestion(
                    displayTitle: token,
                    displaySubtitle: desc,
                    fullText: beforeActive + token,
                    ghostHint: $"{token} ({desc})",
                    score: baseScore + score - i));
            }
        }

        private static bool MatchesAnyOnlinePlayer(string segment, IReadOnlyList<OnlinePlayer> players)
        {
            if (string.IsNullOrWhiteSpace(segment) || players == null || players.Count == 0)
            {
                return false;
            }

            string trimmed = segment.Trim();
            bool isSteamId = ulong.TryParse(trimmed, out ulong steamId) && steamId > 0;

            for (int i = 0; i < players.Count; i++)
            {
                OnlinePlayer p = players[i];
                if (isSteamId && p.SteamId == steamId)
                {
                    return true;
                }

                if (!string.IsNullOrEmpty(p.CharacterName)
                    && p.CharacterName.IndexOf(trimmed, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }

                if (!string.IsNullOrEmpty(p.PlayerName)
                    && p.PlayerName.IndexOf(trimmed, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool ShouldWarnCheats(bool requiresCheats, SessionSnapshot session, CompletionOptions options)
        {
            return options.WarnWhenCheatsDisabled
                && requiresCheats
                && session.CheatsEnabled == false;
        }

        private int ScoreCommandName(CommandSpec spec, string query, bool prioritizeRecent)
        {
            int baseScore = ScorePlainText(spec.Name, query);
            if (baseScore <= 0)
            {
                return 0;
            }

            baseScore += spec.Priority;

            if (prioritizeRecent)
            {
                for (int i = 0; i < recentCommands.Count; i++)
                {
                    if (string.Equals(recentCommands[i], spec.Name, StringComparison.OrdinalIgnoreCase))
                    {
                        baseScore += 180 - (i * 10);
                        break;
                    }
                }
            }

            return baseScore;
        }

        private static int ScorePlainText(string candidate, string query)
        {
            if (string.IsNullOrEmpty(query))
            {
                return 100;
            }

            string q = query.Trim();
            if (string.IsNullOrEmpty(q))
            {
                return 100;
            }

            if (string.Equals(candidate, q, StringComparison.OrdinalIgnoreCase))
            {
                return 900;
            }

            if (candidate.StartsWith(q, StringComparison.OrdinalIgnoreCase))
            {
                return 700 - Math.Min(80, candidate.Length);
            }

            int idx = candidate.IndexOf(q, StringComparison.OrdinalIgnoreCase);
            if (idx >= 0)
            {
                return 450 - Math.Min(100, idx * 3);
            }

            return 0;
        }

        private static int ScoreAsset(WorldAsset entry, string query)
        {
            if (string.IsNullOrEmpty(query))
            {
                return 100;
            }

            string q = query.Trim();
            if (string.IsNullOrEmpty(q))
            {
                return 100;
            }

            if (string.Equals(entry.InsertToken, q, StringComparison.OrdinalIgnoreCase))
            {
                return 1200;
            }

            if (string.Equals(entry.FriendlyName, q, StringComparison.OrdinalIgnoreCase)
                || string.Equals(entry.InternalName, q, StringComparison.OrdinalIgnoreCase))
            {
                return 1100;
            }

            if (entry.InsertToken.StartsWith(q, StringComparison.OrdinalIgnoreCase))
            {
                return 900 - Math.Min(100, entry.InsertToken.Length);
            }

            if (entry.FriendlyName.StartsWith(q, StringComparison.OrdinalIgnoreCase))
            {
                return 820 - Math.Min(100, entry.FriendlyName.Length);
            }

            if (entry.InternalName.StartsWith(q, StringComparison.OrdinalIgnoreCase))
            {
                return 760 - Math.Min(100, entry.InternalName.Length);
            }

            int idxFriendly = entry.FriendlyName.IndexOf(q, StringComparison.OrdinalIgnoreCase);
            if (idxFriendly >= 0)
            {
                return 600 - Math.Min(150, idxFriendly * 3);
            }

            int idxInternal = entry.InternalName.IndexOf(q, StringComparison.OrdinalIgnoreCase);
            if (idxInternal >= 0)
            {
                return 540 - Math.Min(150, idxInternal * 3);
            }

            if (!string.IsNullOrEmpty(entry.Guid)
                && entry.Guid.StartsWith(q, StringComparison.OrdinalIgnoreCase))
            {
                return 480;
            }

            if (q.IndexOf(' ') >= 0)
            {
                string[] parts = q.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length > 1)
                {
                    bool allMatched = true;
                    for (int i = 0; i < parts.Length; i++)
                    {
                        if (entry.SearchBlob.IndexOf(parts[i], StringComparison.OrdinalIgnoreCase) < 0)
                        {
                            allMatched = false;
                            break;
                        }
                    }

                    if (allMatched)
                    {
                        return 420;
                    }
                }
            }

            return 0;
        }

        private static void DeduplicateSuggestions(List<Suggestion> suggestions)
        {
            if (suggestions == null || suggestions.Count <= 1)
            {
                return;
            }

            Dictionary<string, int> bestIndexByFullText = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            List<Suggestion> unique = new List<Suggestion>(suggestions.Count);

            for (int i = 0; i < suggestions.Count; i++)
            {
                Suggestion item = suggestions[i];
                string key = item.FullText ?? string.Empty;
                if (bestIndexByFullText.TryGetValue(key, out int existingIdx))
                {
                    if (item.Score > unique[existingIdx].Score)
                    {
                        unique[existingIdx] = item;
                    }
                }
                else
                {
                    bestIndexByFullText[key] = unique.Count;
                    unique.Add(item);
                }
            }

            if (unique.Count < suggestions.Count)
            {
                suggestions.Clear();
                suggestions.AddRange(unique);
            }
        }

        private static void SortSuggestions(List<Suggestion> items)
        {
            items.Sort((a, b) =>
            {
                int cmp = b.Score.CompareTo(a.Score);
                return cmp != 0 ? cmp : string.Compare(a.DisplayTitle, b.DisplayTitle, StringComparison.OrdinalIgnoreCase);
            });
        }
    }
}
