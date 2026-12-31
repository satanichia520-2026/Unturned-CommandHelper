using System.Linq;
using CommandHelper.Core;
using Xunit;

namespace CommandHelper.Tests
{
    public sealed class ChatCompletionSessionTests
    {
        [Fact]
        public void ArrowKeyGuard_RestoresOverwrittenRepeatChatText_WithoutResettingSelectionOrScroll()
        {
            var world = new FakeWorldAdapter();
            var session = new ChatCompletionSession(world);
            var opts = new SessionOptions(maxVisibleRows: 4);

            // Open chat and type "/" -> 31 vanilla commands available
            session.OnChattingStateChanged(true, "", false, opts);
            SessionEffects edited = session.OnTextEdited("/", true, opts);
            Assert.True(edited.PopupChanged);
            Assert.Equal(0, edited.Popup.SelectedIndex);
            Assert.Equal(0, edited.Popup.ScrollOffset);

            // Press DownArrow 5 times -> moves into scrolled viewport (SelectedIndex = 5, ScrollOffset = 2)
            for (int i = 0; i < 5; i++)
            {
                SessionEffects down = session.OnArrowKey(+1, isKeyDown: true, isChatting: true, opts);
                Assert.True(down.ConsumeGuiEvent);
                Assert.True(down.PopupChanged);
            }

            Assert.Equal(5, session.CurrentPopup.SelectedIndex);
            Assert.Equal(2, session.CurrentPopup.ScrollOffset);
            Assert.Equal("6/31", session.CurrentPopup.CounterText);

            // Simulate PlayerUI.OnGUI running repeatChat(-1) on KeyUp, overwriting chatField with an old chat message
            SessionEffects keyUp = session.OnArrowKey(+1, isKeyDown: false, isChatting: true, opts);
            Assert.True(keyUp.ConsumeGuiEvent);
            Assert.True(keyUp.ResetVanillaRepeatChatIndex);

            // LateUpdate sees overwritten text "old_chat_history" -> MUST restore "/" WITHOUT resetting selection/scroll!
            SessionEffects tick = session.OnLateUpdateTick(
                isChatting: true,
                currentFieldText: "old_chat_history",
                holdingOrReleasingArrow: true,
                options: opts);

            Assert.Equal("/", tick.SetChatText);
            Assert.True(tick.ResetVanillaRepeatChatIndex);
            Assert.False(tick.PopupChanged);
            Assert.Equal(5, session.CurrentPopup.SelectedIndex);
            Assert.Equal(2, session.CurrentPopup.ScrollOffset);

            // Holding DownArrow for >5 frames keeps extending guard so late KeyUp still cannot clobber input
            for (int frame = 0; frame < 6; frame++)
            {
                SessionEffects held = session.OnLateUpdateTick(true, "/", holdingOrReleasingArrow: true, opts);
                Assert.True(held.ResetVanillaRepeatChatIndex);
            }

            SessionEffects lateOverwrite = session.OnLateUpdateTick(true, "stale_history", holdingOrReleasingArrow: false, opts);
            Assert.Equal("/", lateOverwrite.SetChatText);
            Assert.Equal(5, session.CurrentPopup.SelectedIndex);
        }

        [Fact]
        public void QuickSlashOpen_NormalizesEmptyOrDoubleSlash_AndCaretSnapStopsOnceUserTypes()
        {
            var world = new FakeWorldAdapter();
            var session = new ChatCompletionSession(world);

            SessionEffects press = session.OnQuickSlashPressed(canOpenChatNow: true);
            Assert.True(press.OpenChatAndFocus);

            // Simulate chat opening with "//" because TMP also ingested the '/' keypress
            session.OnChattingStateChanged(true, "//", false);
            SessionEffects firstTick = session.OnLateUpdateTick(true, "//", false);
            Assert.Equal("/", firstTick.SetChatText);
            Assert.True(firstTick.PopupChanged);
            Assert.True(firstTick.Popup.IsVisible);

            // Next frame: text is still "/" -> snaps caret cleanly to end
            SessionEffects snapTick = session.OnLateUpdateTick(true, "/", false);
            Assert.True(snapTick.SnapCaretToEnd);

            // Player starts typing "/g" -> caret snap guard cancels and never yanks cursor
            session.OnTextEdited("/g", true);
            SessionEffects afterUserType = session.OnLateUpdateTick(true, "/g", false);
            Assert.False(afterUserType.SnapCaretToEnd);
            Assert.Null(afterUserType.SetChatText);
        }

        [Fact]
        public void ApplySelection_ByTabAndByScrolledRowClick_AdvancesToNextSlotAndReEvaluates()
        {
            var world = new FakeWorldAdapter()
                .WithItems(
                    WorldAsset.Item(363, "Maplestrike"),
                    WorldAsset.Item(18, "Timberwolf"),
                    WorldAsset.Item(15, "Medkit"),
                    WorldAsset.Item(76, "Blowtorch"),
                    WorldAsset.Item(253, "Alicepack"));
            var session = new ChatCompletionSession(world);
            var opts = new SessionOptions(maxVisibleRows: 3);

            session.OnChattingStateChanged(true, "", false, opts);
            session.OnTextEdited("/give ", true, opts);

            // Scroll down so viewport starts at index 2 (VisibleRows[0]=item 2, VisibleRows[1]=item 3)
            session.OnMoveSelection(+1, true, opts);
            session.OnMoveSelection(+1, true, opts);
            session.OnMoveSelection(+1, true, opts);
            Assert.Equal(1, session.CurrentPopup.ScrollOffset);

            // Clicking visible row 1 selects ItemIndex = ScrollOffset + 1 = 2 (Medkit -> 15? sorted by ID: 15,18,76,253,363 -> index 2 = 76)
            string expectedFullText = session.CurrentPopup.VisibleRows[1].Item.FullText;
            SessionEffects applied = session.OnApplySelection(clickedVisibleRowIndex: 1, isChatting: true, opts);

            Assert.Equal(expectedFullText, applied.SetChatText);
            Assert.True(applied.PopupChanged);
            Assert.True(applied.Popup.IsVisible);
        }

        [Fact]
        public void ProgrammaticTextEdit_ReentrancyIsIgnoredWithoutBreakingArrowGuard()
        {
            var world = new FakeWorldAdapter();
            var session = new ChatCompletionSession(world);

            session.OnChattingStateChanged(true, "/", false);
            session.OnArrowKey(+1, isKeyDown: true, isChatting: true);
            Assert.Equal(1, session.CurrentPopup.SelectedIndex);

            // Simulate a Glazier backend that fires OnTextChanged synchronously during programmatic restore
            session.BeginProgrammaticTextEdit();
            SessionEffects reentrant = session.OnTextEdited("/", true);
            session.EndProgrammaticTextEdit();

            Assert.False(reentrant.PopupChanged);
            Assert.Equal(1, session.CurrentPopup.SelectedIndex);
        }

        [Fact]
        public void ChatClose_RecordsCommandOnlyWhenNotEscaped_AndResetsAllTransientFlags()
        {
            var world = new FakeWorldAdapter();
            var session = new ChatCompletionSession(world);

            // Close with Escape -> must NOT record "/save" and must clear pendingSlashOpen
            session.OnQuickSlashPressed(true);
            session.OnChattingStateChanged(true, "/save", false);
            session.OnTextEdited("/save", true);
            SessionEffects escaped = session.OnChattingStateChanged(false, "", escapeHeld: true);
            Assert.True(escaped.PopupChanged);
            Assert.False(escaped.Popup.IsVisible);

            // Re-open chat: "/give" still ranks #1 (not "/save"), and stale pendingSlashOpen did NOT fire
            session.OnChattingStateChanged(true, "", false);
            SessionEffects tick = session.OnLateUpdateTick(true, "", false);
            Assert.Null(tick.SetChatText);
            session.OnTextEdited("/", true);
            Assert.Equal("/give", session.CurrentPopup.VisibleRows[0].Item.DisplayTitle);

            // Submit "/save" without Escape -> records command so "/save" floats to #1 next turn
            session.OnTextEdited("/save", true);
            session.OnChattingStateChanged(false, "", escapeHeld: false);

            session.OnChattingStateChanged(true, "", false);
            session.OnTextEdited("/", true);
            Assert.Equal("/save", session.CurrentPopup.VisibleRows[0].Item.DisplayTitle);
        }

        [Fact]
        public void GhostPreview_RespectsToggleAnd28CharLengthThreshold_AndSelectionWrapsAround()
        {
            var world = new FakeWorldAdapter()
                .WithItems(WorldAsset.Item(363, "Maplestrike"));
            var session = new ChatCompletionSession(world);

            session.OnChattingStateChanged(true, "", false);
            SessionEffects shortInput = session.OnTextEdited("/gi", true);
            Assert.True(shortInput.Popup.ShowGhostPreview);
            Assert.StartsWith("Tab → ", shortInput.Popup.GhostPreviewText);

            // Wrapping backward from index 0 lands on last item
            SessionEffects wrappedUp = session.OnMoveSelection(-1, true);
            Assert.Equal(wrappedUp.Popup.CounterText.Split('/')[1], wrappedUp.Popup.CounterText.Split('/')[0]);

            // ShowGhostPreview = false suppresses ghost preview
            SessionEffects disabledGhost = session.OnTextEdited("/gi", true, new SessionOptions(showGhostPreview: false));
            Assert.False(disabledGhost.Popup.ShowGhostPreview);

            // Long input (>= 28 chars) hides ghost preview so it never overlaps typed text
            SessionEffects longInput = session.OnTextEdited("/give a_very_long_player_name/map", true);
            Assert.False(longInput.Popup.ShowGhostPreview);
        }
    }
}
