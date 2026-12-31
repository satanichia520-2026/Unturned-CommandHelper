using System;
using CommandHelper.Core;
using SDG.Unturned;
using UnityEngine;

namespace CommandHelper
{
    /// <summary>
    /// Thin Unity lifecycle adapter forwarding input/GUI events to ChatCompletionSession
    /// and applying returned SessionEffects to PlayerLifeUI and CommandSuggestionUI.
    /// </summary>
    internal sealed class CommandHelperBehaviour : MonoBehaviour
    {
        private CommandHelperConfig config;
        private WatchedJsonFile configFile;
        private WatchedJsonFile customCommandsFile;

        private UnturnedWorldAdapter worldAdapter;
        private ChatCompletionSession session;
        private readonly ChatLayoutManager layoutManager = new ChatLayoutManager();

        private ISleekField attachedChatField;
        private CommandSuggestionUI suggestionUI;
        private bool? originalOnFocusSelectAll;

        public void Configure(string configPath, string customCommandsPath, CommandHelperConfig initialConfig)
        {
            config = initialConfig ?? new CommandHelperConfig();

            configFile = new WatchedJsonFile(configPath, new CommandHelperConfig().ToIndentedJson());
            if (configFile.EnsureDefaultFileExists(out string cfgCreateErr))
            {
                UnturnedLog.info($"[CommandHelper] Created default config at: {configPath}");
            }
            else if (!string.IsNullOrEmpty(cfgCreateErr))
            {
                UnturnedLog.warn($"[CommandHelper] Failed creating config.json: {cfgCreateErr}");
            }

            worldAdapter?.Dispose();
            worldAdapter = new UnturnedWorldAdapter();
            session = new ChatCompletionSession(worldAdapter);

            customCommandsFile = new WatchedJsonFile(customCommandsPath, CommandCompleter.DefaultUserCommandsJson);
            if (customCommandsFile.EnsureDefaultFileExists(out string customCreateErr))
            {
                UnturnedLog.info($"[CommandHelper] Created default custom commands file at: {customCommandsPath}");
            }
            else if (!string.IsNullOrEmpty(customCreateErr))
            {
                UnturnedLog.warn($"[CommandHelper] Failed creating custom_commands.json: {customCreateErr}");
            }

            SyncConfigIfChanged();
            SyncCustomCommandsIfChanged();
        }

        private void OnEnable()
        {
            Level.onPostLevelLoaded += OnPostLevelLoaded;
        }

        private void OnDisable()
        {
            Level.onPostLevelLoaded -= OnPostLevelLoaded;
            DetachFromGame(restoreVanillaLayout: true);
        }

        private void OnDestroy()
        {
            DetachFromGame(restoreVanillaLayout: true);
            worldAdapter?.Dispose();
            worldAdapter = null;
        }

        private void OnPostLevelLoaded(int level)
        {
            SyncConfigIfChanged();
            SyncCustomCommandsIfChanged();
        }

        private void Update()
        {
            bool inGame = Level.isLoaded
                && !Level.isExiting
                && Provider.isConnected
                && Player.LocalPlayer != null
                && PlayerUI.window != null
                && PlayerLifeUI.chatField != null;

            if (!inGame)
            {
                if (attachedChatField != null)
                {
                    DetachFromGame(restoreVanillaLayout: false);
                }
                return;
            }

            if (attachedChatField != PlayerLifeUI.chatField)
            {
                AttachToGame();
            }

            if (attachedChatField == null || session == null)
            {
                return;
            }

            // Keep layout synchronized with config and dynamic lifeBox height.
            bool layoutChanged = layoutManager.ApplyLayout(config);
            if (layoutChanged && session.IsPopupVisible)
            {
                RenderPopup(session.CurrentPopup);
            }

            if (config == null || !config.Enabled)
            {
                if (session.IsPopupVisible)
                {
                    ApplyEffects(session.Reset(isCurrentlyChatting: PlayerLifeUI.chatting));
                }
                return;
            }

            SessionOptions opts = config.ToSessionOptions();

            HandleQuickSlashHotkey(opts);
            HandleChattingStateTransitions(opts);
            HandleActiveChatInput(opts);
        }

        private void LateUpdate()
        {
            if (attachedChatField == null || session == null || config == null || !config.Enabled)
            {
                return;
            }

            bool holdingOrReleasingArrow = Input.GetKey(KeyCode.UpArrow)
                || Input.GetKey(KeyCode.DownArrow)
                || Input.GetKeyUp(KeyCode.UpArrow)
                || Input.GetKeyUp(KeyCode.DownArrow);

            SessionEffects effects = session.OnLateUpdateTick(
                isChatting: PlayerLifeUI.chatting,
                currentFieldText: attachedChatField.Text,
                holdingOrReleasingArrow: holdingOrReleasingArrow,
                options: config.ToSessionOptions());

            ApplyEffects(effects);
        }

        private void OnGUI()
        {
            if (session == null || !session.IsPopupVisible || !PlayerLifeUI.chatting || config == null || !config.Enabled)
            {
                return;
            }

            Event e = Event.current;
            if (e == null || !e.isKey)
            {
                return;
            }

            if (e.keyCode == KeyCode.UpArrow || e.keyCode == KeyCode.DownArrow)
            {
                if (e.type == EventType.KeyDown || e.type == EventType.KeyUp)
                {
                    int delta = e.keyCode == KeyCode.UpArrow ? -1 : +1;
                    SessionEffects effects = session.OnArrowKey(
                        delta: delta,
                        isKeyDown: e.type == EventType.KeyDown,
                        isChatting: PlayerLifeUI.chatting,
                        options: config.ToSessionOptions());

                    ApplyEffects(effects, e);
                }
            }
        }

        private void HandleQuickSlashHotkey(SessionOptions opts)
        {
            if (PlayerLifeUI.chatting)
            {
                return;
            }

            if (!Input.GetKeyDown(KeyCode.Slash) && !Input.GetKeyDown(KeyCode.KeypadDivide))
            {
                return;
            }

            bool canOpenChatNow = !PlayerDashboardUI.active
                && !PlayerPauseUI.active
                && PlayerLifeUI.active
                && PlayerUI.window.isEnabled
                && Glazier.Get().ShouldGameProcessKeyDown;

            ApplyEffects(session.OnQuickSlashPressed(canOpenChatNow, opts));
        }

        private void HandleChattingStateTransitions(SessionOptions opts)
        {
            bool isChatting = PlayerLifeUI.chatting;
            if (isChatting)
            {
                // Cheap mtime check so live edits to config.json or custom_commands.json take effect immediately.
                SyncConfigIfChanged();
                SyncCustomCommandsIfChanged();
                opts = config.ToSessionOptions();
            }

            SessionEffects effects = session.OnChattingStateChanged(
                isChatting: isChatting,
                currentFieldText: attachedChatField.Text,
                escapeHeld: Input.GetKey(KeyCode.Escape),
                options: opts);

            ApplyEffects(effects);
        }

        private void HandleActiveChatInput(SessionOptions opts)
        {
            if (!PlayerLifeUI.chatting || !session.IsPopupVisible)
            {
                return;
            }

            // Tab completes the currently highlighted suggestion (Shift+Tab cycles backward).
            if (Input.GetKeyDown(KeyCode.Tab))
            {
                if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift))
                {
                    ApplyEffects(session.OnMoveSelection(-1, PlayerLifeUI.chatting, opts));
                }
                else
                {
                    ApplyEffects(session.OnApplySelection(null, PlayerLifeUI.chatting, opts));
                }
                return;
            }

            // Mouse wheel scrolls suggestion list when hovering/typing commands.
            float scroll = Input.mouseScrollDelta.y;
            if (Mathf.Abs(scroll) > 0.05f)
            {
                ApplyEffects(session.OnMoveSelection(scroll > 0f ? -1 : +1, PlayerLifeUI.chatting, opts));
            }
        }

        private void AttachToGame()
        {
            DetachFromGame(restoreVanillaLayout: false);

            if (!layoutManager.Attach())
            {
                return;
            }

            SyncConfigIfChanged();
            SyncCustomCommandsIfChanged();

            attachedChatField = PlayerLifeUI.chatField;
            attachedChatField.OnTextChanged += OnChatTextChanged;
            originalOnFocusSelectAll = UnturnedChatReflection.DisableFocusSelectAll(attachedChatField);

            suggestionUI = new CommandSuggestionUI(
                layoutManager.LifeContainer,
                attachedChatField,
                OnVisibleRowClicked,
                worldAdapter != null
                    ? (System.Action<AssetIconKey, ISleekImage, Func<bool>>)worldAdapter.RequestItemIcon
                    : null);

            layoutManager.ApplyLayout(config);
            session?.Reset(isCurrentlyChatting: PlayerLifeUI.chatting);
            UnturnedLog.info("[CommandHelper] Attached to PlayerLifeUI.");
        }

        private void DetachFromGame(bool restoreVanillaLayout)
        {
            if (attachedChatField != null)
            {
                try
                {
                    attachedChatField.OnTextChanged -= OnChatTextChanged;
                    if (restoreVanillaLayout && originalOnFocusSelectAll.HasValue)
                    {
                        UnturnedChatReflection.RestoreFocusSelectAll(attachedChatField, originalOnFocusSelectAll.Value);
                    }
                }
                catch
                {
                    // Chat field may already be disposed during scene transition.
                }

                attachedChatField = null;
            }

            originalOnFocusSelectAll = null;

            if (suggestionUI != null)
            {
                suggestionUI.Dispose();
                suggestionUI = null;
            }

            layoutManager.Detach(restoreVanillaLayout);
            session?.Reset(isCurrentlyChatting: false);
        }

        private void OnChatTextChanged(ISleekField field, string text)
        {
            if (session == null || config == null || !config.Enabled)
            {
                return;
            }

            ApplyEffects(session.OnTextEdited(text, PlayerLifeUI.chatting, config.ToSessionOptions()));
        }

        private void OnVisibleRowClicked(int visibleRowIndex)
        {
            if (session == null || config == null || !config.Enabled)
            {
                return;
            }

            ApplyEffects(session.OnApplySelection(visibleRowIndex, PlayerLifeUI.chatting, config.ToSessionOptions()));
        }

        private void ApplyEffects(SessionEffects effects, Event guiEvent = null)
        {
            if (effects.OpenChatAndFocus)
            {
                PlayerLifeUI.openChat();
                UnturnedChatReflection.EnsureFieldFocused(attachedChatField);
            }

            if (effects.SetChatText != null && attachedChatField != null)
            {
                session.BeginProgrammaticTextEdit();
                try
                {
                    attachedChatField.Text = effects.SetChatText;
                }
                finally
                {
                    session.EndProgrammaticTextEdit();
                }

                UnturnedChatReflection.EnsureFieldFocused(attachedChatField);
                UnturnedChatReflection.MoveCaretToEnd(attachedChatField, effects.SetChatText.Length);
            }
            else if (effects.SnapCaretToEnd && attachedChatField != null)
            {
                UnturnedChatReflection.EnsureFieldFocused(attachedChatField);
                UnturnedChatReflection.MoveCaretToEnd(attachedChatField, (attachedChatField.Text ?? string.Empty).Length);
            }

            if (effects.ResetVanillaRepeatChatIndex)
            {
                UnturnedChatReflection.ResetVanillaRepeatChatIndex();
            }

            if (effects.PopupChanged)
            {
                RenderPopup(effects.Popup);
            }

            if (effects.ConsumeGuiEvent && guiEvent != null)
            {
                guiEvent.Use();
            }
        }

        private void RenderPopup(PopupSnapshot popup)
        {
            if (suggestionUI == null)
            {
                return;
            }

            if (popup == null || !popup.IsVisible)
            {
                suggestionUI.Hide();
                return;
            }

            PopupLayoutPlan popupLayout = layoutManager.ComputePopupLayout(popup.VisibleRowCount);
            bool showIcons = config == null || config.ShowItemIcons;
            suggestionUI.Render(popup, popupLayout, showIcons);
        }

        private void SyncConfigIfChanged()
        {
            if (configFile == null)
            {
                return;
            }

            if (!configFile.TryReadIfChanged(out string json, out string readErr))
            {
                if (!string.IsNullOrEmpty(readErr))
                {
                    UnturnedLog.warn($"[CommandHelper] Failed reading config.json: {readErr}");
                }
                return;
            }

            ConfigParseResult parsed = CommandHelperConfig.ParseJson(json);
            if (!parsed.Succeeded)
            {
                UnturnedLog.warn($"[CommandHelper] Invalid config.json ({parsed.ErrorMessage}), using defaults.");
                config = parsed.Config;
                return;
            }

            config = parsed.Config;
            if (parsed.NeedsBackfill)
            {
                if (configFile.WriteAndTrack(config.ToIndentedJson(), out string writeErr))
                {
                    UnturnedLog.info($"[CommandHelper] Backfilled missing config fields in: {configFile.FilePath}");
                }
                else if (!string.IsNullOrEmpty(writeErr))
                {
                    UnturnedLog.warn($"[CommandHelper] Failed backfilling config.json: {writeErr}");
                }
            }
        }

        private void SyncCustomCommandsIfChanged()
        {
            if (session == null || customCommandsFile == null)
            {
                return;
            }

            if (!customCommandsFile.TryReadIfChanged(out string json, out string readErr))
            {
                if (!string.IsNullOrEmpty(readErr))
                {
                    UnturnedLog.warn($"[CommandHelper] Failed reading custom_commands.json: {readErr}");
                }
                return;
            }

            UserCommandsLoadResult load = session.LoadUserCustomJson(json);
            for (int i = 0; i < load.Warnings.Count; i++)
            {
                UnturnedLog.warn($"[CommandHelper] {load.Warnings[i]}");
            }
        }
    }
}
