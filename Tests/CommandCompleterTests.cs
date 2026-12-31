using System;
using System.Linq;
using CommandHelper.Core;
using Xunit;

namespace CommandHelper.Tests
{
    public sealed class CommandCompleterTests
    {
        [Fact]
        public void NonCommandAndLeadingSpaceAfterSlash_ReturnHiddenWithoutWorldReads()
        {
            var world = new FakeWorldAdapter();
            var completer = new CommandCompleter(world);

            Assert.False(completer.Evaluate(null).ShouldShow);
            Assert.False(completer.Evaluate("").ShouldShow);
            Assert.False(completer.Evaluate("hello world").ShouldShow);
            Assert.False(completer.Evaluate(" /give 363").ShouldShow);

            // Unturned Commander.execute does not TrimStart() after '/'; "/ give" has an empty command token.
            Assert.False(completer.Evaluate("/ give 363").ShouldShow);
            Assert.Equal(0, world.TotalAssetReads);
        }

        [Fact]
        public void SourcePrecedence_AppliesUniformlyAcrossCommandParameterAndHelp_AndDisabledDoesNotSuppress()
        {
            var world = new FakeWorldAdapter()
                .WithRegisteredCommand("give", "Give [Player]/[Item]", "Raw registered give")
                .WithRegisteredCommand("tpa", "tpa <player>", "Server-registered TPA")
                .WithRegisteredCommand("Modules", "Modules", "List loaded modules");
            var completer = new CommandCompleter(world);
            var withPresets = CompletionOptions.Default.With(enableCommonPluginPresets: true);

            // 1. Registered Fallback beats Built-in Plugin Preset
            CompletionResult tpaRegistered = completer.Evaluate("/tpa ", withPresets);
            Assert.Equal(CommandSource.RegisteredFallback, tpaRegistered.ResolvedSource);
            Assert.Contains("Server-registered TPA", tpaRegistered.UsageLine);

            // 2. Disabled User Custom entries MUST NOT suppress Curated Vanilla or Built-in Plugin Presets
            UserCommandsLoadResult disabledLoad = completer.LoadUserCustomJson(@"{
                ""give"": { ""Enabled"": false, ""Description"": ""停用的覆盖"" },
                ""buy"":  { ""Enabled"": false, ""Description"": ""停用的商店"" }
            }");
            Assert.True(disabledLoad.Succeeded);
            Assert.Equal(0, disabledLoad.TotalActiveCount);
            Assert.Equal(2, disabledLoad.DisabledCount);

            Assert.Equal(CommandSource.CuratedVanilla, completer.Evaluate("/give ", withPresets).ResolvedSource);
            Assert.Equal(CommandSource.BuiltInPluginPreset, completer.Evaluate("/buy ", withPresets).ResolvedSource);

            // 3. Enabled User Custom beats Curated Vanilla & Registered Fallback in command, parameter, AND /help
            UserCommandsLoadResult enabledLoad = completer.LoadUserCustomJson(@"{
                ""give"": {
                    ""Enabled"": true,
                    ""Description"": ""服主特制刷物"",
                    ""Syntax"": ""give <礼包>"",
                    ""Separator"": "" "",
                    ""Args"": ""starter|vip"",
                    ""RequiresCheats"": false
                },
                ""tpa"": {
                    ""Enabled"": true,
                    ""Description"": ""自定义传送请求"",
                    ""Separator"": "" "",
                    ""Args"": ""player+accept|deny""
                }
            }");
            Assert.True(enabledLoad.Succeeded);
            Assert.Equal(2, enabledLoad.LoadedPrimaryCount);

            CompletionResult cmdStage = completer.Evaluate("/giv", withPresets);
            Assert.Equal(CommandSource.UserCustom, cmdStage.ResolvedSource);
            Assert.Contains("[自定义] 服主特制刷物", cmdStage.TopSuggestion.DisplaySubtitle);
            Assert.False(cmdStage.ShowCheatsWarning);

            CompletionResult paramStage = completer.Evaluate("/give ", withPresets);
            Assert.Equal(CommandSource.UserCustom, paramStage.ResolvedSource);
            Assert.Equal(new[] { "/give starter", "/give vip" },
                paramStage.Suggestions.Select(s => s.FullText).OrderBy(x => x).ToArray());

            // Regression check for the fixed /help override bug:
            CompletionResult helpGive = completer.Evaluate("/help giv", withPresets);
            Assert.Equal(CommandSource.UserCustom, helpGive.TopSuggestion.Source);
            Assert.Contains("[自定义] 服主特制刷物", helpGive.TopSuggestion.DisplaySubtitle);

            CompletionResult helpTpa = completer.Evaluate("/help tpa", withPresets);
            Assert.Equal(CommandSource.UserCustom, helpTpa.TopSuggestion.Source);
            Assert.Contains("[自定义] 自定义传送请求", helpTpa.TopSuggestion.DisplaySubtitle);
        }

        [Fact]
        public void Give_ProactiveLeadingPlayer_ItemAndGuidIconKeys_CurrencyNoIcon_And255Cap()
        {
            var world = new FakeWorldAdapter()
                .WithCheats(false)
                .WithPlayers("Alice", "Bob")
                .WithItems(
                    WorldAsset.Item(363, "Maplestrike", guid: "11111111222222223333333344444444", internalName: "Maplestrike", categoryTag: "枪械", rarity: ItemRarityTier.Epic),
                    WorldAsset.ItemByGuid("aaaaaaaa11111111bbbbbbbb22222222", "Modded Relic", internalName: "Relic_Blade", categoryTag: "近战", rarity: ItemRarityTier.Mythical),
                    WorldAsset.Currency("cccccccc33333333dddddddd44444444", "Gold Coin", internalName: "Gold_Currency"));
            var completer = new CommandCompleter(world);

            // Slot 0: suggests items, GUID-only workshop item, currency, AND proactive "<player>/"
            CompletionResult slot0 = completer.Evaluate("/give ");
            Assert.True(slot0.ShouldShow);
            Assert.True(slot0.ShowCheatsWarning);
            Assert.Equal(CommandSource.CuratedVanilla, slot0.ResolvedSource);
            Assert.Contains(slot0.Suggestions, s => s.FullText == "/give Alice/");
            Assert.Contains(slot0.Suggestions, s =>
                s.FullText == "/give 363"
                && s.IconKey.HasValue && s.IconKey.Value.Id == 363
                && s.Rarity == ItemRarityTier.Epic);
            Assert.Contains(slot0.Suggestions, s =>
                s.FullText == "/give aaaaaaaa11111111bbbbbbbb22222222"
                && s.IconKey.HasValue && s.IconKey.Value.Id == 0 && s.IconKey.Value.Guid == "aaaaaaaa11111111bbbbbbbb22222222"
                && s.Rarity == ItemRarityTier.Mythical);
            Assert.Contains(slot0.Suggestions, s =>
                s.FullText == "/give cccccccc33333333dddddddd44444444"
                && !s.IconKey.HasValue);

            // Self-target quantity includes 255 cap
            CompletionResult selfQty = completer.Evaluate("/give 363/");
            Assert.Contains(selfQty.Suggestions, s => s.DisplayTitle == "255" && s.FullText == "/give 363/255");

            // Leading-player shift: segment 0 = Alice -> segment 1 = item -> segment 2 = quantity with 255 cap
            CompletionResult shiftedItem = completer.Evaluate("/give Alice/maple");
            Assert.Equal("/give Alice/363", shiftedItem.TopSuggestion.FullText);

            CompletionResult shiftedQty = completer.Evaluate("/give Alice/363/");
            Assert.Contains(shiftedQty.Suggestions, s => s.DisplayTitle == "255" && s.FullText == "/give Alice/363/255");
        }

        [Fact]
        public void Teleport_NonSlashPlayerSuggestion_ShiftsOnSlash_WithoutReadingAssets()
        {
            var world = new FakeWorldAdapter()
                .WithPlayers("Alice", "Bob")
                .WithLocations("Seattle", "Charlottetown");
            var completer = new CommandCompleter(world);

            // Slot 0 suggests wp, bed, locations, AND non-slash player name
            CompletionResult slot0 = completer.Evaluate("/teleport ");
            Assert.Contains(slot0.Suggestions, s => s.FullText == "/teleport wp");
            Assert.Contains(slot0.Suggestions, s => s.FullText == "/teleport bed");
            Assert.Contains(slot0.Suggestions, s => s.FullText == "/teleport Seattle");
            Assert.Contains(slot0.Suggestions, s => s.FullText == "/teleport Alice");
            Assert.DoesNotContain(slot0.Suggestions, s => s.FullText == "/teleport Alice/");

            // After typing '/', leading player shifts and suggests destinations for Alice
            CompletionResult shifted = completer.Evaluate("/teleport Alice/Sea");
            Assert.Equal("/teleport Alice/Seattle", shifted.TopSuggestion.FullText);

            // Lazy asset contract: /teleport never reads any asset category
            Assert.Equal(0, world.TotalAssetReads);
        }

        [Fact]
        public void Weather_IncludesZeroPresetInBothVanillaAndCustomSlots()
        {
            var world = new FakeWorldAdapter()
                .WithWeathers(WorldAsset.Weather("99990000111122223333444455556666", "Blood Moon", "Weather_BloodMoon"));
            var completer = new CommandCompleter(world);
            completer.LoadUserCustomJson(@"{
                ""myweather"": { ""Enabled"": true, ""Args"": ""weather"", ""Separator"": "" "" }
            }");

            CompletionResult vanilla = completer.Evaluate("/weather ");
            CompletionResult custom = completer.Evaluate("/myweather ");

            Assert.Contains(vanilla.Suggestions, s => s.DisplayTitle == "0");
            Assert.Contains(vanilla.Suggestions, s => s.FullText == "/weather 99990000111122223333444455556666");
            Assert.Contains(custom.Suggestions, s => s.DisplayTitle == "0");
            Assert.Contains(custom.Suggestions, s => s.FullText == "/myweather 99990000111122223333444455556666");
        }

        [Fact]
        public void Time_ComputesDynamicCyclePresets_AndWorksInCustomTimeSlot()
        {
            var world = new FakeWorldAdapter()
                .WithDayCycle(cycleSeconds: 1800, bias: 0.8f, transition: 0.05f);
            var completer = new CommandCompleter(world);
            completer.LoadUserCustomJson(@"{
                ""settime"": { ""Enabled"": true, ""Args"": ""time"", ""Separator"": "" "" }
            }");

            CompletionResult vanilla = completer.Evaluate("/time ");
            CompletionResult custom = completer.Evaluate("/settime ");

            // dawn = 1800*0.05 = 90, noon = 1800*0.4 = 720, dusk = 1800*0.8 = 1440
            Assert.Contains(vanilla.Suggestions, s => s.DisplayTitle == "90");
            Assert.Contains(vanilla.Suggestions, s => s.DisplayTitle == "720");
            Assert.Contains(vanilla.Suggestions, s => s.DisplayTitle == "1440");
            Assert.Contains(custom.Suggestions, s => s.DisplayTitle == "720");
        }

        [Fact]
        public void PluginPresetsAndSpaceSeparatedArgs_HandleMultipleSpacesAndCompositeProviders()
        {
            var world = new FakeWorldAdapter()
                .WithPlayers("Alice", "Bob")
                .WithItems(WorldAsset.Item(363, "Maplestrike", categoryTag: "枪械"));
            var completer = new CommandCompleter(world);
            var presetsOn = CompletionOptions.Default.With(enableCommonPluginPresets: true);

            // Off by default: /buy not in catalog
            Assert.Null(completer.Evaluate("/buy ").ResolvedSource);

            // On: /buy searches items in slot 0 and amounts in slot 1 (even with accidental double spaces)
            CompletionResult buySlot0 = completer.Evaluate("/buy map", presetsOn);
            Assert.Equal(CommandSource.BuiltInPluginPreset, buySlot0.ResolvedSource);
            Assert.Equal("/buy 363", buySlot0.TopSuggestion.FullText);

            CompletionResult buySlot1 = completer.Evaluate("/buy 363  1", presetsOn);
            Assert.Contains(buySlot1.Suggestions, s => s.FullText == "/buy 363  10");

            // /tpa combines online players + accept|deny|cancel
            CompletionResult tpa = completer.Evaluate("/tpa ", presetsOn);
            Assert.Contains(tpa.Suggestions, s => s.FullText == "/tpa Alice");
            Assert.Contains(tpa.Suggestions, s => s.FullText == "/tpa accept");
            Assert.Contains(tpa.Suggestions, s => s.FullText == "/tpa deny");
            Assert.Contains(tpa.Suggestions, s => s.FullText == "/tpa cancel");

            // Alias /bal resolves alongside /balance
            CompletionResult bal = completer.Evaluate("/bal", presetsOn);
            Assert.Contains(bal.Suggestions, s => s.DisplayTitle == "/bal");
        }

        [Fact]
        public void CheatsWarning_ThreeStateSemantics_SuppressesFalsePositiveWhenUnknown()
        {
            var world = new FakeWorldAdapter();
            var completer = new CommandCompleter(world);

            world.WithCheats(false);
            Assert.True(completer.Evaluate("/give ").ShowCheatsWarning);
            Assert.False(completer.Evaluate("/give ", CompletionOptions.Default.With(warnWhenCheatsDisabled: false)).ShowCheatsWarning);
            Assert.False(completer.Evaluate("/save").ShowCheatsWarning); // /save does not require cheats

            world.WithCheats(true);
            Assert.False(completer.Evaluate("/give ").ShowCheatsWarning);

            // Multiplayer joined via Steam ID (CurrentServerAdvertisement == null -> CheatsEnabled == null)
            world.WithCheats(null);
            Assert.False(completer.Evaluate("/give ").ShowCheatsWarning);
        }

        [Fact]
        public void RecordExecutedCommand_NoTrimStartParity_AndRecentBoost()
        {
            var world = new FakeWorldAdapter();
            var completer = new CommandCompleter(world);

            // Invalid leading space after '/' must be ignored (matches Unturned Commander.execute)
            completer.RecordExecutedCommand("/ save");
            Assert.Equal("/give", completer.Evaluate("/").TopSuggestion.DisplayTitle);

            // Valid command rises to top when PrioritizeRecentCommands is true
            completer.RecordExecutedCommand("/save");
            Assert.Equal("/save", completer.Evaluate("/").TopSuggestion.DisplayTitle);
            Assert.Equal("/give", completer.Evaluate("/", CompletionOptions.Default.With(prioritizeRecentCommands: false)).TopSuggestion.DisplayTitle);
        }

        [Fact]
        public void CustomJson_PrimaryBeatsAlias_InvalidJsonClearsGracefullyWithWarning()
        {
            var world = new FakeWorldAdapter();
            var completer = new CommandCompleter(world);

            UserCommandsLoadResult load = completer.LoadUserCustomJson(@"{
                ""_comment"": ""ignored"",
                ""/shop"": {
                    ""Enabled"": true,
                    ""Description"": ""主商店"",
                    ""Aliases"": ""store, buy""
                },
                ""buy"": {
                    ""Enabled"": true,
                    ""Description"": ""独立购买指令""
                }
            }");

            Assert.True(load.Succeeded);
            Assert.Equal(2, load.LoadedPrimaryCount);
            Assert.Equal(1, load.LoadedAliasCount); // only "store"; "buy" is a primary entry and must not be shadowed

            Assert.Contains("独立购买指令", completer.Evaluate("/buy ").UsageLine);
            Assert.Contains("主商店", completer.Evaluate("/store ").UsageLine);

            // Malformed JSON never throws and reports a warning
            UserCommandsLoadResult bad = completer.LoadUserCustomJson("{ not valid json");
            Assert.False(bad.Succeeded);
            Assert.True(bad.HasWarnings);
            Assert.Equal(0, bad.TotalActiveCount);
        }

        [Fact]
        public void CatalogCache_DoesNotRefetchRegisteredCommandsUntilVersionOrToggleChanges()
        {
            var world = new FakeWorldAdapter()
                .WithRegisteredCommand("Modules", "Modules", "List modules");
            var completer = new CommandCompleter(world);

            completer.Evaluate("/");
            completer.Evaluate("/g");
            completer.Evaluate("/gi");
            completer.Evaluate("/give");

            // Registered commands fetched only ONCE across 4 keystrokes, and zero assets/players/locations read
            Assert.Equal(1, world.RegisteredCommandsReadCount);
            Assert.Equal(0, world.TotalAssetReads);
            Assert.Equal(0, world.OnlinePlayersReadCount);
            Assert.Equal(0, world.MapLocationsReadCount);

            // Adding a new registered command bumps CommandsVersion -> catalog rebuilds cleanly
            world.WithRegisteredCommand("CustomModCmd", "CustomModCmd", "From another mod");
            CompletionResult res = completer.Evaluate("/CustomMod");
            Assert.Equal(2, world.RegisteredCommandsReadCount);
            Assert.Equal("/CustomModCmd", res.TopSuggestion.DisplayTitle);
        }

        [Fact]
        public void MultiTokenAssetFuzzySearch_MatchesAcrossFriendlyAndInternalNames()
        {
            var world = new FakeWorldAdapter()
                .WithItems(
                    WorldAsset.Item(253, "军用背包", internalName: "Alicepack_Military", categoryTag: "背包"),
                    WorldAsset.Item(200, "民用背包", internalName: "Daypack", categoryTag: "背包"));
            var completer = new CommandCompleter(world);

            CompletionResult res = completer.Evaluate("/give 背包 Military");
            Assert.Single(res.Suggestions);
            Assert.Equal("/give 253", res.TopSuggestion.FullText);
        }
    }
}
