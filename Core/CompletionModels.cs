using System;
using System.Collections.Generic;

namespace CommandHelper.Core
{
    public sealed class CompletionOptions : IEquatable<CompletionOptions>
    {
        public static readonly CompletionOptions Default = new CompletionOptions();

        public bool WarnWhenCheatsDisabled { get; }
        public bool PrioritizeRecentCommands { get; }
        public bool EnableCustomCommands { get; }
        public bool EnableCommonPluginPresets { get; }

        public CompletionOptions(
            bool warnWhenCheatsDisabled = true,
            bool prioritizeRecentCommands = true,
            bool enableCustomCommands = true,
            bool enableCommonPluginPresets = false)
        {
            WarnWhenCheatsDisabled = warnWhenCheatsDisabled;
            PrioritizeRecentCommands = prioritizeRecentCommands;
            EnableCustomCommands = enableCustomCommands;
            EnableCommonPluginPresets = enableCommonPluginPresets;
        }

        public CompletionOptions With(
            bool? warnWhenCheatsDisabled = null,
            bool? prioritizeRecentCommands = null,
            bool? enableCustomCommands = null,
            bool? enableCommonPluginPresets = null)
        {
            return new CompletionOptions(
                warnWhenCheatsDisabled ?? WarnWhenCheatsDisabled,
                prioritizeRecentCommands ?? PrioritizeRecentCommands,
                enableCustomCommands ?? EnableCustomCommands,
                enableCommonPluginPresets ?? EnableCommonPluginPresets);
        }

        public bool Equals(CompletionOptions other)
        {
            if (other == null)
            {
                return false;
            }

            return WarnWhenCheatsDisabled == other.WarnWhenCheatsDisabled
                && PrioritizeRecentCommands == other.PrioritizeRecentCommands
                && EnableCustomCommands == other.EnableCustomCommands
                && EnableCommonPluginPresets == other.EnableCommonPluginPresets;
        }

        public override bool Equals(object obj)
        {
            return Equals(obj as CompletionOptions);
        }

        public override int GetHashCode()
        {
            return HashCode.Combine(
                WarnWhenCheatsDisabled,
                PrioritizeRecentCommands,
                EnableCustomCommands,
                EnableCommonPluginPresets);
        }
    }

    public sealed class Suggestion
    {
        public string DisplayTitle { get; }
        public string DisplaySubtitle { get; }
        public string FullText { get; }
        public string GhostHint { get; }
        public AssetIconKey? IconKey { get; }
        public ItemRarityTier? Rarity { get; }
        public CommandSource? Source { get; }
        internal int Score { get; }

        public Suggestion(
            string displayTitle,
            string displaySubtitle,
            string fullText,
            string ghostHint,
            int score,
            AssetIconKey? iconKey = null,
            ItemRarityTier? rarity = null,
            CommandSource? source = null)
        {
            DisplayTitle = displayTitle ?? string.Empty;
            DisplaySubtitle = displaySubtitle ?? string.Empty;
            FullText = fullText ?? string.Empty;
            GhostHint = ghostHint ?? string.Empty;
            Score = score;
            IconKey = iconKey;
            Rarity = rarity;
            Source = source;
        }

        public override string ToString()
        {
            return $"{DisplayTitle} => {FullText} (score={Score})";
        }
    }

    public sealed class CompletionResult
    {
        public static readonly CompletionResult Hidden = new CompletionResult(
            shouldShow: false,
            usageLine: string.Empty,
            requiresCheats: false,
            showCheatsWarning: false,
            stage: CompletionStage.None,
            resolvedSource: null,
            suggestions: Array.Empty<Suggestion>());

        public bool ShouldShow { get; }
        public string UsageLine { get; }
        public bool RequiresCheats { get; }
        public bool ShowCheatsWarning { get; }
        public CompletionStage Stage { get; }
        public CommandSource? ResolvedSource { get; }
        public IReadOnlyList<Suggestion> Suggestions { get; }
        public Suggestion TopSuggestion => Suggestions.Count > 0 ? Suggestions[0] : null;

        public CompletionResult(
            bool shouldShow,
            string usageLine,
            bool requiresCheats,
            bool showCheatsWarning,
            CompletionStage stage,
            CommandSource? resolvedSource,
            IReadOnlyList<Suggestion> suggestions)
        {
            ShouldShow = shouldShow;
            UsageLine = usageLine ?? string.Empty;
            RequiresCheats = requiresCheats;
            ShowCheatsWarning = showCheatsWarning;
            Stage = stage;
            ResolvedSource = resolvedSource;
            Suggestions = suggestions ?? Array.Empty<Suggestion>();
        }

        public override string ToString()
        {
            return $"Show={ShouldShow}, Stage={Stage}, Source={ResolvedSource}, CheatsWarn={ShowCheatsWarning}, Count={Suggestions.Count}, Usage='{UsageLine}'";
        }
    }

    public sealed class UserCommandsLoadResult
    {
        public bool Succeeded { get; }
        public int LoadedPrimaryCount { get; }
        public int LoadedAliasCount { get; }
        public int DisabledCount { get; }
        public int TotalActiveCount => LoadedPrimaryCount + LoadedAliasCount;
        public IReadOnlyList<string> Warnings { get; }
        public bool HasWarnings => Warnings.Count > 0;

        public UserCommandsLoadResult(
            bool succeeded,
            int loadedPrimaryCount,
            int loadedAliasCount,
            int disabledCount,
            IReadOnlyList<string> warnings = null)
        {
            Succeeded = succeeded;
            LoadedPrimaryCount = loadedPrimaryCount;
            LoadedAliasCount = loadedAliasCount;
            DisabledCount = disabledCount;
            Warnings = warnings ?? Array.Empty<string>();
        }
    }
}
