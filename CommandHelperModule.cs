using System;
using System.IO;
using CommandHelper.Core;
using SDG.Framework.Modules;
using SDG.Unturned;
using UnityEngine;

namespace CommandHelper
{
    public sealed class CommandHelperModule : IModuleNexus
    {
        public const string ModuleName = "CommandHelper";
        public const string ModuleVersion = "1.1.0";
        public const string ModuleAuthor = "ChenXY";
        private const string ConfigFileName = "config.json";
        private const string CustomCommandsFileName = "custom_commands.json";

        private GameObject runnerObject;

        public void initialize()
        {
            if (Dedicator.IsDedicatedServer)
            {
                return;
            }

            string moduleDir = ResolveModuleDirectory();
            string configPath = Path.Combine(moduleDir, ConfigFileName);
            string customCommandsPath = Path.Combine(moduleDir, CustomCommandsFileName);
            CommandHelperConfig config = LoadInitialConfig(configPath);

            if (runnerObject != null)
            {
                UnityEngine.Object.Destroy(runnerObject);
                runnerObject = null;
            }

            runnerObject = new GameObject("CommandHelperRunner");
            UnityEngine.Object.DontDestroyOnLoad(runnerObject);
            CommandHelperBehaviour behaviour = runnerObject.AddComponent<CommandHelperBehaviour>();
            behaviour.Configure(configPath, customCommandsPath, config);

            UnturnedLog.info(
                $"[CommandHelper] Initialized v{ModuleVersion} by {ModuleAuthor}. Enabled={config.Enabled}, Position={config.ChatBarPosition}, MoveHistory={config.MoveChatHistoryWithInput}, QuickSlash={config.QuickSlashOpen}, CustomCmds={config.EnableCustomCommands}, PluginPresets={config.EnableCommonPluginPresets}");
        }

        public void shutdown()
        {
            if (runnerObject != null)
            {
                UnityEngine.Object.Destroy(runnerObject);
                runnerObject = null;
            }

            UnturnedLog.info("[CommandHelper] Shut down.");
        }

        private static CommandHelperConfig LoadInitialConfig(string configPath)
        {
            WatchedJsonFile watcher = new WatchedJsonFile(configPath, new CommandHelperConfig().ToIndentedJson());
            if (watcher.EnsureDefaultFileExists(out string createErr))
            {
                UnturnedLog.info($"[CommandHelper] Created default config at: {configPath}");
            }
            else if (!string.IsNullOrEmpty(createErr))
            {
                UnturnedLog.warn($"[CommandHelper] Failed creating default config: {createErr}");
            }

            if (!watcher.TryReadIfChanged(out string json, out string readErr))
            {
                if (!string.IsNullOrEmpty(readErr))
                {
                    UnturnedLog.warn($"[CommandHelper] Failed reading config from {configPath}: {readErr}");
                }
                return new CommandHelperConfig();
            }

            ConfigParseResult parsed = CommandHelperConfig.ParseJson(json);
            if (!parsed.Succeeded)
            {
                UnturnedLog.warn($"[CommandHelper] Invalid config at {configPath} ({parsed.ErrorMessage}), using defaults.");
                return parsed.Config;
            }

            if (parsed.NeedsBackfill && watcher.WriteAndTrack(parsed.Config.ToIndentedJson(), out string writeErr))
            {
                UnturnedLog.info($"[CommandHelper] Backfilled missing config fields in: {configPath}");
            }

            return parsed.Config;
        }

        private static string ResolveModuleDirectory()
        {
            try
            {
                Module module = ModuleHook.getModuleByName(ModuleName);
                string moduleDir = module?.config?.DirectoryPath;
                if (!string.IsNullOrEmpty(moduleDir))
                {
                    return moduleDir;
                }
            }
            catch (Exception ex)
            {
                UnturnedLog.exception(ex, "[CommandHelper] Failed to query ModuleHook directory path.");
            }

            string location = typeof(CommandHelperModule).Assembly.Location;
            string dir = string.IsNullOrEmpty(location)
                ? AppDomain.CurrentDomain.BaseDirectory
                : Path.GetDirectoryName(location);
            return dir ?? ".";
        }
    }
}
