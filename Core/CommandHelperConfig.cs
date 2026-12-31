using System;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CommandHelper.Core
{
    public readonly struct ConfigParseResult
    {
        public CommandHelperConfig Config { get; }
        public bool Succeeded { get; }
        public bool NeedsBackfill { get; }
        public string ErrorMessage { get; }

        public ConfigParseResult(CommandHelperConfig config, bool succeeded, bool needsBackfill, string errorMessage = null)
        {
            Config = config ?? new CommandHelperConfig();
            Succeeded = succeeded;
            NeedsBackfill = needsBackfill;
            ErrorMessage = errorMessage;
        }
    }

    public sealed class CommandHelperConfig
    {
        public const string PositionBottomLeft = "BottomLeft";
        public const string PositionVanilla = "Vanilla";

        private static readonly string[] ExpectedPropertyNames = BuildExpectedPropertyNames();

        public bool Enabled { get; set; } = true;
        public string ChatBarPosition { get; set; } = PositionBottomLeft;
        public bool MoveChatHistoryWithInput { get; set; } = true;
        public int ChatInputWidth { get; set; } = 520;
        public bool QuickSlashOpen { get; set; } = true;
        public int MaxSuggestions { get; set; } = 8;
        public bool ShowItemIcons { get; set; } = true;
        public bool ShowGhostPreview { get; set; } = true;
        public bool WarnWhenCheatsDisabled { get; set; } = true;
        public bool PrioritizeRecentCommands { get; set; } = true;
        public bool EnableCustomCommands { get; set; } = true;
        public bool EnableCommonPluginPresets { get; set; } = false;

        [JsonIgnore]
        public bool IsBottomLeft => !string.Equals(ChatBarPosition, PositionVanilla, StringComparison.OrdinalIgnoreCase);

        public CompletionOptions ToCompletionOptions()
        {
            return new CompletionOptions(
                warnWhenCheatsDisabled: WarnWhenCheatsDisabled,
                prioritizeRecentCommands: PrioritizeRecentCommands,
                enableCustomCommands: EnableCustomCommands,
                enableCommonPluginPresets: EnableCommonPluginPresets);
        }

        public SessionOptions ToSessionOptions()
        {
            return new SessionOptions(
                completion: ToCompletionOptions(),
                maxVisibleRows: MaxSuggestions,
                showGhostPreview: ShowGhostPreview,
                quickSlashOpen: QuickSlashOpen);
        }

        public void Sanitize()
        {
            if (string.Equals(ChatBarPosition, PositionVanilla, StringComparison.OrdinalIgnoreCase))
            {
                ChatBarPosition = PositionVanilla;
            }
            else
            {
                ChatBarPosition = PositionBottomLeft;
            }

            ChatInputWidth = Math.Max(350, Math.Min(850, ChatInputWidth));
            MaxSuggestions = Math.Max(4, Math.Min(15, MaxSuggestions));
        }

        public string ToIndentedJson()
        {
            Sanitize();
            return JsonConvert.SerializeObject(this, Formatting.Indented);
        }

        /// <summary>
        /// Pure in-process JSON parser with automatic generic key-backfill detection.
        /// Any serialized property on CommandHelperConfig missing from the input JSON sets NeedsBackfill = true,
        /// preserving all existing user values while ensuring future config additions auto-migrate.
        /// </summary>
        public static ConfigParseResult ParseJson(string json)
        {
            CommandHelperConfig defaults = new CommandHelperConfig();
            if (string.IsNullOrWhiteSpace(json))
            {
                return new ConfigParseResult(defaults, succeeded: false, needsBackfill: false, errorMessage: "Config JSON was empty.");
            }

            try
            {
                JToken token = JToken.Parse(json);
                JObject obj = token as JObject;
                if (obj == null)
                {
                    return new ConfigParseResult(defaults, succeeded: false, needsBackfill: false, errorMessage: "Config root must be a JSON object.");
                }

                CommandHelperConfig loaded = obj.ToObject<CommandHelperConfig>();
                if (loaded == null)
                {
                    return new ConfigParseResult(defaults, succeeded: false, needsBackfill: false, errorMessage: "Failed to deserialize config.");
                }

                loaded.Sanitize();
                bool missingAnyKey = HasAnyMissingProperty(obj);
                return new ConfigParseResult(loaded, succeeded: true, needsBackfill: missingAnyKey);
            }
            catch (Exception ex)
            {
                return new ConfigParseResult(defaults, succeeded: false, needsBackfill: false, errorMessage: ex.Message);
            }
        }

        private static bool HasAnyMissingProperty(JObject obj)
        {
            for (int i = 0; i < ExpectedPropertyNames.Length; i++)
            {
                if (obj.Property(ExpectedPropertyNames[i], StringComparison.OrdinalIgnoreCase) == null)
                {
                    return true;
                }
            }

            return false;
        }

        private static string[] BuildExpectedPropertyNames()
        {
            JObject defaultObj = JObject.FromObject(new CommandHelperConfig());
            int count = defaultObj.Count;
            string[] names = new string[count];
            int idx = 0;
            foreach (JProperty prop in defaultObj.Properties())
            {
                names[idx++] = prop.Name;
            }
            return names;
        }
    }
}
