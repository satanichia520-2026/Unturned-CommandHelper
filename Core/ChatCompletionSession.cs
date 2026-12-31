using System;
using System.Collections.Generic;

namespace CommandHelper.Core
{
    public sealed class SessionOptions
    {
        public static readonly SessionOptions Default = new SessionOptions();

        public CompletionOptions Completion { get; }
        public int MaxVisibleRows { get; }
        public bool ShowGhostPreview { get; }
        public bool QuickSlashOpen { get; }

        public SessionOptions(
            CompletionOptions completion = null,
            int maxVisibleRows = 8,
            bool showGhostPreview = true,
            bool quickSlashOpen = true)
        {
            Completion = completion ?? CompletionOptions.Default;
            MaxVisibleRows = Math.Max(1, Math.Min(15, maxVisibleRows));
            ShowGhostPreview = showGhostPreview;
            QuickSlashOpen = quickSlashOpen;
        }
    }

    public sealed class PopupRowSnapshot
    {
        public int ItemIndex { get; }
        public bool IsSelected { get; }
        public Suggestion Item { get; }

        public PopupRowSnapshot(int itemIndex, bool isSelected, Suggestion item)
        {
            ItemIndex = itemIndex;
            IsSelected = isSelected;
            Item = item;
        }
    }

    public sealed class PopupSnapshot
    {
        public static readonly PopupSnapshot Hidden = new PopupSnapshot(
            isVisible: false,
            usageLine: string.Empty,
            showCheatsWarning: false,
            counterText: "0/0",
            showGhostPreview: false,
            ghostPreviewText: string.Empty,
            selectedIndex: 0,
            scrollOffset: 0,
            visibleRows: Array.Empty<PopupRowSnapshot>());

        public bool IsVisible { get; }
        public string UsageLine { get; }
        public bool ShowCheatsWarning { get; }
        public string CounterText { get; }
        public bool ShowGhostPreview { get; }
        public string GhostPreviewText { get; }
        public int SelectedIndex { get; }
        public int ScrollOffset { get; }
        public IReadOnlyList<PopupRowSnapshot> VisibleRows { get; }
        public int VisibleRowCount => VisibleRows.Count;

        public PopupSnapshot(
            bool isVisible,
            string usageLine,
            bool showCheatsWarning,
            string counterText,
            bool showGhostPreview,
            string ghostPreviewText,
            int selectedIndex,
            int scrollOffset,
            IReadOnlyList<PopupRowSnapshot> visibleRows)
        {
            IsVisible = isVisible;
            UsageLine = usageLine ?? string.Empty;
            ShowCheatsWarning = showCheatsWarning;
            CounterText = counterText ?? "0/0";
            ShowGhostPreview = showGhostPreview;
            GhostPreviewText = ghostPreviewText ?? string.Empty;
            SelectedIndex = selectedIndex;
            ScrollOffset = scrollOffset;
            VisibleRows = visibleRows ?? Array.Empty<PopupRowSnapshot>();
        }
    }

    public readonly struct SessionEffects
    {
        public static readonly SessionEffects None = default;

        public bool OpenChatAndFocus { get; }
        public string SetChatText { get; }
        public bool SnapCaretToEnd { get; }
        public bool ResetVanillaRepeatChatIndex { get; }
        public bool ConsumeGuiEvent { get; }
        public bool PopupChanged { get; }
        public PopupSnapshot Popup { get; }

        public SessionEffects(
            bool openChatAndFocus = false,
            string setChatText = null,
            bool snapCaretToEnd = false,
            bool resetVanillaRepeatChatIndex = false,
            bool consumeGuiEvent = false,
            bool popupChanged = false,
            PopupSnapshot popup = null)
        {
            OpenChatAndFocus = openChatAndFocus;
            SetChatText = setChatText;
            SnapCaretToEnd = snapCaretToEnd;
            ResetVanillaRepeatChatIndex = resetVanillaRepeatChatIndex;
            ConsumeGuiEvent = consumeGuiEvent;
            PopupChanged = popupChanged;
            Popup = popup ?? PopupSnapshot.Hidden;
        }
    }

    /// <summary>
    /// Pure in-process Completion Session state machine owning selection &amp; scroll window state,
    /// quick-slash normalization, Up/Down vanilla repeatChat guarding, caret snap guard,
    /// programmatic text-edit reentrancy suppression, and CommandCompleter orchestration.
    /// </summary>
    public sealed class ChatCompletionSession
    {
        private const int MaxGhostRawInputLength = 28;

        private readonly CommandCompleter completer;

        private bool wasChatting;
        private string lastNonEmptyChatText = string.Empty;
        private bool pendingSlashOpen;
        private int pendingCaretSnapFrames;
        private string caretSnapExpectedText;
        private string guardedChatText;
        private int restoreGuardedTextFrames;
        private int programmaticEditDepth;

        private CompletionResult currentResult;
        private int selectedIndex;
        private int scrollOffset;
        private string currentInputText = string.Empty;

        public bool IsPopupVisible => CurrentPopup.IsVisible;
        public PopupSnapshot CurrentPopup { get; private set; } = PopupSnapshot.Hidden;

        public ChatCompletionSession(CommandCompleter completer)
        {
            this.completer = completer ?? throw new ArgumentNullException(nameof(completer));
        }

        public ChatCompletionSession(IGameWorld world)
            : this(new CommandCompleter(world))
        {
        }

        public UserCommandsLoadResult LoadUserCustomJson(string json)
        {
            return completer.LoadUserCustomJson(json);
        }

        public void BeginProgrammaticTextEdit()
        {
            programmaticEditDepth++;
        }

        public void EndProgrammaticTextEdit()
        {
            if (programmaticEditDepth > 0)
            {
                programmaticEditDepth--;
            }
        }

        public SessionEffects OnQuickSlashPressed(bool canOpenChatNow, SessionOptions options = null)
        {
            SessionOptions opts = options ?? SessionOptions.Default;
            if (!opts.QuickSlashOpen || !canOpenChatNow || wasChatting)
            {
                return SessionEffects.None;
            }

            pendingSlashOpen = true;
            return new SessionEffects(openChatAndFocus: true);
        }

        public SessionEffects OnChattingStateChanged(
            bool isChatting,
            string currentFieldText,
            bool escapeHeld,
            SessionOptions options = null)
        {
            SessionOptions opts = options ?? SessionOptions.Default;

            if (isChatting && !wasChatting)
            {
                wasChatting = true;
                lastNonEmptyChatText = currentFieldText ?? string.Empty;
                EvaluateAndBuildPopup(lastNonEmptyChatText, opts);
                return new SessionEffects(popupChanged: true, popup: CurrentPopup);
            }

            if (!isChatting && wasChatting)
            {
                wasChatting = false;
                if (!escapeHeld && !string.IsNullOrWhiteSpace(lastNonEmptyChatText))
                {
                    completer.RecordExecutedCommand(lastNonEmptyChatText);
                }

                ResetTransientState();
                return new SessionEffects(popupChanged: true, popup: PopupSnapshot.Hidden);
            }

            return SessionEffects.None;
        }

        public SessionEffects OnTextEdited(string text, bool isChatting, SessionOptions options = null)
        {
            if (!isChatting || programmaticEditDepth > 0)
            {
                return SessionEffects.None;
            }

            SessionOptions opts = options ?? SessionOptions.Default;
            guardedChatText = null;
            restoreGuardedTextFrames = 0;
            pendingCaretSnapFrames = 0;
            caretSnapExpectedText = null;
            lastNonEmptyChatText = text ?? string.Empty;

            EvaluateAndBuildPopup(lastNonEmptyChatText, opts);
            return new SessionEffects(popupChanged: true, popup: CurrentPopup);
        }

        public SessionEffects OnArrowKey(int delta, bool isKeyDown, bool isChatting, SessionOptions options = null)
        {
            if (!isChatting || !IsPopupVisible)
            {
                return SessionEffects.None;
            }

            SessionOptions opts = options ?? SessionOptions.Default;
            if (isKeyDown)
            {
                if (guardedChatText == null)
                {
                    guardedChatText = lastNonEmptyChatText;
                }

                restoreGuardedTextFrames = 4;
                MoveSelectionInternal(delta, opts);
                return new SessionEffects(
                    consumeGuiEvent: true,
                    popupChanged: true,
                    popup: CurrentPopup);
            }

            // KeyUp: block PlayerUI.OnGUI from calling repeatChat(+1/-1) and guard subsequent frames.
            restoreGuardedTextFrames = 3;
            return new SessionEffects(
                resetVanillaRepeatChatIndex: true,
                consumeGuiEvent: true);
        }

        public SessionEffects OnMoveSelection(int delta, bool isChatting, SessionOptions options = null)
        {
            if (!isChatting || !IsPopupVisible)
            {
                return SessionEffects.None;
            }

            SessionOptions opts = options ?? SessionOptions.Default;
            MoveSelectionInternal(delta, opts);
            return new SessionEffects(popupChanged: true, popup: CurrentPopup);
        }

        public SessionEffects OnApplySelection(int? clickedVisibleRowIndex, bool isChatting, SessionOptions options = null)
        {
            if (!isChatting || !IsPopupVisible || currentResult == null || currentResult.Suggestions.Count == 0)
            {
                return SessionEffects.None;
            }

            SessionOptions opts = options ?? SessionOptions.Default;
            if (clickedVisibleRowIndex.HasValue)
            {
                int rowIdx = clickedVisibleRowIndex.Value;
                if (rowIdx < 0 || rowIdx >= CurrentPopup.VisibleRowCount)
                {
                    return SessionEffects.None;
                }

                selectedIndex = CurrentPopup.VisibleRows[rowIdx].ItemIndex;
            }

            Suggestion selected = GetSelectedSuggestion();
            if (selected == null)
            {
                return SessionEffects.None;
            }

            guardedChatText = null;
            restoreGuardedTextFrames = 0;

            string completedText = selected.FullText;
            lastNonEmptyChatText = completedText;
            caretSnapExpectedText = completedText;
            pendingCaretSnapFrames = 2;

            EvaluateAndBuildPopup(completedText, opts);
            return new SessionEffects(
                setChatText: completedText,
                popupChanged: true,
                popup: CurrentPopup);
        }

        public SessionEffects OnLateUpdateTick(
            bool isChatting,
            string currentFieldText,
            bool holdingOrReleasingArrow,
            SessionOptions options = null)
        {
            SessionOptions opts = options ?? SessionOptions.Default;
            string fieldText = currentFieldText ?? string.Empty;

            string setChatText = null;
            bool snapCaret = false;
            bool resetRepeatChat = false;
            bool popupChanged = false;
            bool armedCaretSnapThisTick = false;

            if (pendingSlashOpen)
            {
                pendingSlashOpen = false;
                if (isChatting)
                {
                    if (string.IsNullOrEmpty(fieldText) || fieldText == "//")
                    {
                        lastNonEmptyChatText = "/";
                        caretSnapExpectedText = "/";
                        pendingCaretSnapFrames = 3;
                        armedCaretSnapThisTick = true;
                        setChatText = "/";
                        fieldText = "/";
                        EvaluateAndBuildPopup("/", opts);
                        popupChanged = true;
                    }
                    else
                    {
                        lastNonEmptyChatText = fieldText;
                        caretSnapExpectedText = fieldText;
                        pendingCaretSnapFrames = 2;
                        armedCaretSnapThisTick = true;
                        snapCaret = true;
                        EvaluateAndBuildPopup(fieldText, opts);
                        popupChanged = true;
                    }
                }
            }

            bool arrowActive = IsPopupVisible && isChatting && holdingOrReleasingArrow;
            if (arrowActive && guardedChatText != null)
            {
                restoreGuardedTextFrames = Math.Max(restoreGuardedTextFrames, 3);
            }

            if (restoreGuardedTextFrames > 0)
            {
                restoreGuardedTextFrames--;
                if (isChatting && guardedChatText != null)
                {
                    if (!string.Equals(fieldText, guardedChatText, StringComparison.Ordinal))
                    {
                        // Restore text WITHOUT re-evaluating so selectedIndex & scrollOffset stay intact.
                        setChatText = guardedChatText;
                    }
                    else
                    {
                        snapCaret = true;
                    }

                    resetRepeatChat = true;
                }

                if (restoreGuardedTextFrames == 0 && !arrowActive)
                {
                    guardedChatText = null;
                }
            }

            if (pendingCaretSnapFrames > 0 && !armedCaretSnapThisTick)
            {
                pendingCaretSnapFrames--;
                if (isChatting)
                {
                    // Only snap caret while text still matches what we set; never yank cursor if player already typed.
                    if (caretSnapExpectedText == null || string.Equals(fieldText, caretSnapExpectedText, StringComparison.Ordinal))
                    {
                        snapCaret = true;
                    }
                    else
                    {
                        pendingCaretSnapFrames = 0;
                        caretSnapExpectedText = null;
                    }
                }
                else
                {
                    pendingCaretSnapFrames = 0;
                    caretSnapExpectedText = null;
                }
            }

            if (setChatText == null && !snapCaret && !resetRepeatChat && !popupChanged)
            {
                return SessionEffects.None;
            }

            return new SessionEffects(
                setChatText: setChatText,
                snapCaretToEnd: snapCaret,
                resetVanillaRepeatChatIndex: resetRepeatChat,
                popupChanged: popupChanged,
                popup: CurrentPopup);
        }

        public SessionEffects Reset(bool isCurrentlyChatting = false)
        {
            bool wasVisible = IsPopupVisible;
            wasChatting = isCurrentlyChatting;
            ResetTransientState();
            return wasVisible
                ? new SessionEffects(popupChanged: true, popup: PopupSnapshot.Hidden)
                : SessionEffects.None;
        }

        private void ResetTransientState()
        {
            lastNonEmptyChatText = string.Empty;
            pendingSlashOpen = false;
            pendingCaretSnapFrames = 0;
            caretSnapExpectedText = null;
            guardedChatText = null;
            restoreGuardedTextFrames = 0;
            currentResult = null;
            selectedIndex = 0;
            scrollOffset = 0;
            currentInputText = string.Empty;
            CurrentPopup = PopupSnapshot.Hidden;
        }

        private void EvaluateAndBuildPopup(string rawInput, SessionOptions options)
        {
            currentInputText = rawInput ?? string.Empty;
            CompletionResult result = completer.Evaluate(currentInputText, options.Completion);

            if (result == null || !result.ShouldShow)
            {
                currentResult = null;
                selectedIndex = 0;
                scrollOffset = 0;
                CurrentPopup = PopupSnapshot.Hidden;
                return;
            }

            currentResult = result;
            selectedIndex = 0;
            scrollOffset = 0;
            RebuildPopupSnapshot(options);
        }

        private void MoveSelectionInternal(int delta, SessionOptions options)
        {
            if (currentResult == null || currentResult.Suggestions.Count == 0)
            {
                return;
            }

            int count = currentResult.Suggestions.Count;
            selectedIndex = (selectedIndex + delta) % count;
            if (selectedIndex < 0)
            {
                selectedIndex += count;
            }

            int maxRows = options.MaxVisibleRows;
            if (selectedIndex < scrollOffset)
            {
                scrollOffset = selectedIndex;
            }
            else if (selectedIndex >= scrollOffset + maxRows)
            {
                scrollOffset = selectedIndex - maxRows + 1;
            }

            RebuildPopupSnapshot(options);
        }

        private void RebuildPopupSnapshot(SessionOptions options)
        {
            if (currentResult == null || !currentResult.ShouldShow)
            {
                CurrentPopup = PopupSnapshot.Hidden;
                return;
            }

            IReadOnlyList<Suggestion> suggestions = currentResult.Suggestions;
            int totalCount = suggestions.Count;
            int maxRows = options.MaxVisibleRows;
            int visibleCount = Math.Min(totalCount, maxRows);

            if (totalCount == 0)
            {
                selectedIndex = 0;
                scrollOffset = 0;
            }
            else
            {
                selectedIndex = Math.Max(0, Math.Min(totalCount - 1, selectedIndex));
                int maxScroll = Math.Max(0, totalCount - visibleCount);
                scrollOffset = Math.Max(0, Math.Min(maxScroll, scrollOffset));
            }

            PopupRowSnapshot[] rows = visibleCount > 0
                ? new PopupRowSnapshot[visibleCount]
                : Array.Empty<PopupRowSnapshot>();

            for (int i = 0; i < visibleCount; i++)
            {
                int itemIndex = scrollOffset + i;
                rows[i] = new PopupRowSnapshot(
                    itemIndex: itemIndex,
                    isSelected: itemIndex == selectedIndex,
                    item: suggestions[itemIndex]);
            }

            Suggestion selected = GetSelectedSuggestion();
            bool showGhost = options.ShowGhostPreview
                && selected != null
                && !string.IsNullOrEmpty(selected.GhostHint)
                && currentInputText.Length < MaxGhostRawInputLength;

            string ghostText = showGhost ? $"Tab → {selected.GhostHint}" : string.Empty;
            string counterText = totalCount > 0 ? $"{selectedIndex + 1}/{totalCount}" : "0/0";

            CurrentPopup = new PopupSnapshot(
                isVisible: true,
                usageLine: currentResult.UsageLine,
                showCheatsWarning: currentResult.ShowCheatsWarning,
                counterText: counterText,
                showGhostPreview: showGhost,
                ghostPreviewText: ghostText,
                selectedIndex: selectedIndex,
                scrollOffset: scrollOffset,
                visibleRows: rows);
        }

        private Suggestion GetSelectedSuggestion()
        {
            if (currentResult == null || currentResult.Suggestions.Count == 0)
            {
                return null;
            }

            if (selectedIndex < 0 || selectedIndex >= currentResult.Suggestions.Count)
            {
                return null;
            }

            return currentResult.Suggestions[selectedIndex];
        }
    }
}
