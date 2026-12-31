using System;
using System.IO;
using CommandHelper.Core;
using Xunit;

namespace CommandHelper.Tests
{
    public sealed class ConfigAndWatcherTests
    {
        [Fact]
        public void ParseJson_FullValidConfig_PreservesValuesWithoutBackfill()
        {
            string fullJson = new CommandHelperConfig
            {
                ChatBarPosition = CommandHelperConfig.PositionVanilla,
                ChatInputWidth = 640,
                MaxSuggestions = 12,
                EnableCommonPluginPresets = true
            }.ToIndentedJson();

            ConfigParseResult parsed = CommandHelperConfig.ParseJson(fullJson);

            Assert.True(parsed.Succeeded);
            Assert.False(parsed.NeedsBackfill);
            Assert.Equal("Vanilla", parsed.Config.ChatBarPosition);
            Assert.False(parsed.Config.IsBottomLeft);
            Assert.Equal(640, parsed.Config.ChatInputWidth);
            Assert.Equal(12, parsed.Config.MaxSuggestions);
            Assert.True(parsed.Config.EnableCommonPluginPresets);
        }

        [Fact]
        public void ParseJson_MissingAnyField_FlagsBackfillGenericallyAndPreservesExistingSettings()
        {
            // Missing ShowItemIcons & QuickSlashOpen (NOT just the 2 old hardcoded keys)
            string partialJson = @"{
                ""Enabled"": true,
                ""ChatBarPosition"": ""vanilla"",
                ""MoveChatHistoryWithInput"": false,
                ""ChatInputWidth"": 700,
                ""MaxSuggestions"": 10,
                ""ShowGhostPreview"": false,
                ""WarnWhenCheatsDisabled"": false,
                ""PrioritizeRecentCommands"": false,
                ""EnableCustomCommands"": true,
                ""EnableCommonPluginPresets"": true
            }";

            ConfigParseResult parsed = CommandHelperConfig.ParseJson(partialJson);

            Assert.True(parsed.Succeeded);
            Assert.True(parsed.NeedsBackfill);
            Assert.Equal("Vanilla", parsed.Config.ChatBarPosition);
            Assert.Equal(700, parsed.Config.ChatInputWidth);
            Assert.False(parsed.Config.ShowGhostPreview);
            Assert.True(parsed.Config.ShowItemIcons);   // Default restored
            Assert.True(parsed.Config.QuickSlashOpen);  // Default restored

            // Re-parsing the backfilled JSON requires no further backfill
            ConfigParseResult reparsed = CommandHelperConfig.ParseJson(parsed.Config.ToIndentedJson());
            Assert.True(reparsed.Succeeded);
            Assert.False(reparsed.NeedsBackfill);
        }

        [Fact]
        public void ParseJson_ClampsOutOfRangeValuesAndHandlesInvalidJsonGracefully()
        {
            ConfigParseResult clamped = CommandHelperConfig.ParseJson(@"{
                ""ChatBarPosition"": ""UnknownMode"",
                ""ChatInputWidth"": 9999,
                ""MaxSuggestions"": 1
            }");

            Assert.True(clamped.Succeeded);
            Assert.True(clamped.NeedsBackfill);
            Assert.Equal(CommandHelperConfig.PositionBottomLeft, clamped.Config.ChatBarPosition);
            Assert.Equal(850, clamped.Config.ChatInputWidth);
            Assert.Equal(4, clamped.Config.MaxSuggestions);

            ConfigParseResult malformed = CommandHelperConfig.ParseJson("{ broken");
            Assert.False(malformed.Succeeded);
            Assert.False(string.IsNullOrEmpty(malformed.ErrorMessage));
            Assert.True(malformed.Config.Enabled);
            Assert.Equal(520, malformed.Config.ChatInputWidth);

            ConfigParseResult arrayRoot = CommandHelperConfig.ParseJson("[]");
            Assert.False(arrayRoot.Succeeded);
        }

        [Fact]
        public void WatchedJsonFile_CreatePollModifyWriteAndDelete_AgainstRealTempDirectory()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "CommandHelper_Test_" + Guid.NewGuid().ToString("N"));
            string filePath = Path.Combine(tempDir, "config.json");

            try
            {
                var watcher = new WatchedJsonFile(filePath, "{\"Enabled\":true}");

                // 1. Creates default file only once
                Assert.True(watcher.EnsureDefaultFileExists(out string err1));
                Assert.Null(err1);
                Assert.False(watcher.EnsureDefaultFileExists(out string err2));
                Assert.Null(err2);

                // 2. First TryReadIfChanged reads initial content; immediate second call short-circuits
                Assert.True(watcher.TryReadIfChanged(out string first, out _));
                Assert.Equal("{\"Enabled\":true}", first);
                Assert.False(watcher.TryReadIfChanged(out _, out _));

                // 3. External edit triggers reload
                File.WriteAllText(filePath, "{\"Enabled\":false,\"ChatInputWidth\":600}");
                File.SetLastWriteTimeUtc(filePath, DateTime.UtcNow.AddSeconds(5));
                Assert.True(watcher.TryReadIfChanged(out string updated, out _));
                Assert.Contains("600", updated);
                Assert.False(watcher.TryReadIfChanged(out _, out _));

                // 4. WriteAndTrack writes without triggering a redundant re-read
                Assert.True(watcher.WriteAndTrack("{\"Enabled\":true,\"ChatInputWidth\":700}", out string writeErr));
                Assert.Null(writeErr);
                Assert.False(watcher.TryReadIfChanged(out _, out _));

                // 5. External deletion notifies caller with empty string once
                File.Delete(filePath);
                Assert.True(watcher.TryReadIfChanged(out string deletedContent, out _));
                Assert.Equal(string.Empty, deletedContent);
                Assert.False(watcher.TryReadIfChanged(out _, out _));
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, recursive: true);
                }
            }
        }
    }
}
