using System;
using CommandHelper.Core;
using SDG.Unturned;

namespace CommandHelper
{
    /// <summary>
    /// Thin Glazier adapter applying pure ChatLayoutPlan coordinates from ChatLayoutCalculator.
    /// Uses uniform value-equality short-circuiting across BOTH BottomLeft and Vanilla modes
    /// (zero idle reflection or Glazier mutation in Vanilla mode).
    /// </summary>
    internal sealed class ChatLayoutManager
    {
        private bool hasCapturedVanilla;
        private VanillaChatMetrics vanillaMetrics;
        private bool hasAppliedPlan;
        private ChatLayoutPlan lastAppliedPlan;

        public SleekFullscreenBox LifeContainer { get; private set; }
        public ChatLayoutPlan CurrentPlan => lastAppliedPlan;

        public bool Attach()
        {
            LifeContainer = PlayerLifeUI.container;
            ISleekField chatField = PlayerLifeUI.chatField;
            if (LifeContainer == null || chatField == null)
            {
                return false;
            }

            if (!hasCapturedVanilla)
            {
                ISleekScrollView scrollV2 = UnturnedChatReflection.GetChatScrollViewV2();
                ISleekScrollView historyV1 = UnturnedChatReflection.GetChatHistoryBoxV1();
                SleekChatEntryV1[] previews = UnturnedChatReflection.GetChatPreviewLabelsV1();

                vanillaMetrics = new VanillaChatMetrics(
                    fieldPosScaleY: chatField.PositionScale_Y,
                    fieldPosOffsetY: chatField.PositionOffset_Y,
                    fieldSizeX: chatField.SizeOffset_X,
                    fieldSizeY: chatField.SizeOffset_Y,
                    scrollV2PosScaleY: scrollV2 != null ? scrollV2.PositionScale_Y : 0f,
                    scrollV2PosOffsetY: scrollV2 != null ? scrollV2.PositionOffset_Y : 0f,
                    scrollV2SizeX: scrollV2 != null ? scrollV2.SizeOffset_X : 630f,
                    scrollV2SizeY: scrollV2 != null ? scrollV2.SizeOffset_Y : 0f,
                    historyV1SizeY: historyV1 != null ? historyV1.SizeOffset_Y : 0f,
                    previewV1Count: previews != null ? previews.Length : 0);

                hasCapturedVanilla = true;
            }

            hasAppliedPlan = false;
            return true;
        }

        public void Detach(bool restoreVanilla)
        {
            if (restoreVanilla && hasCapturedVanilla && PlayerLifeUI.chatField != null)
            {
                ChatLayoutPlan vanillaPlan = ChatLayoutCalculator.ComputeChatLayout(
                    new ChatLayoutInputs(
                        modEnabled: false,
                        useBottomLeft: false,
                        moveChatHistoryWithInput: false,
                        configuredInputWidth: vanillaMetrics.FieldSizeX,
                        lifeBoxVisible: false,
                        lifeBoxHeight: 0f,
                        vanilla: vanillaMetrics));
                ApplyPlanToGlazier(vanillaPlan);
                lastAppliedPlan = vanillaPlan;
            }

            LifeContainer = null;
            hasCapturedVanilla = false;
            hasAppliedPlan = false;
        }

        public bool ApplyLayout(CommandHelperConfig config)
        {
            if (!hasCapturedVanilla || PlayerLifeUI.chatField == null)
            {
                return false;
            }

            bool modEnabled = config != null && config.Enabled;
            bool useBottomLeft = modEnabled && config.IsBottomLeft;
            bool moveHistory = useBottomLeft && config.MoveChatHistoryWithInput;
            float configuredWidth = modEnabled ? config.ChatInputWidth : vanillaMetrics.FieldSizeX;

            bool lifeBoxVisible = false;
            float lifeBoxHeight = 0f;
            VanillaChatMetrics liveMetrics = vanillaMetrics;

            // Only probe live lifeBox/history dimensions when BottomLeft layout actually needs them;
            // Vanilla mode performs zero per-frame reflection.
            if (useBottomLeft)
            {
                ISleekBox lifeBox = UnturnedChatReflection.GetLifeBox();
                if (lifeBox != null)
                {
                    lifeBoxVisible = lifeBox.IsVisible;
                    lifeBoxHeight = lifeBox.SizeOffset_Y;
                }

                if (moveHistory)
                {
                    liveMetrics = ReadLiveHistoryMetrics(vanillaMetrics);
                }
            }

            ChatLayoutPlan plan = ChatLayoutCalculator.ComputeChatLayout(
                new ChatLayoutInputs(
                    modEnabled: modEnabled,
                    useBottomLeft: useBottomLeft,
                    moveChatHistoryWithInput: moveHistory,
                    configuredInputWidth: configuredWidth,
                    lifeBoxVisible: lifeBoxVisible,
                    lifeBoxHeight: lifeBoxHeight,
                    vanilla: liveMetrics));

            if (hasAppliedPlan && plan.Equals(lastAppliedPlan))
            {
                return false;
            }

            ApplyPlanToGlazier(plan);
            lastAppliedPlan = plan;
            hasAppliedPlan = true;
            return true;
        }

        public PopupLayoutPlan ComputePopupLayout(int visibleRowCount)
        {
            return ChatLayoutCalculator.ComputePopupLayout(lastAppliedPlan, visibleRowCount);
        }

        private void ApplyPlanToGlazier(ChatLayoutPlan plan)
        {
            ISleekField chatField = PlayerLifeUI.chatField;
            if (chatField == null)
            {
                return;
            }

            chatField.PositionScale_Y = plan.FieldPosScaleY;
            chatField.PositionOffset_Y = plan.FieldPosOffsetY;
            chatField.SizeOffset_X = plan.FieldWidth;

            // Keep closed chat completely off-screen when widened beyond vanilla 500px.
            if (!PlayerLifeUI.chatting)
            {
                chatField.PositionOffset_X = plan.ClosedFieldOffsetX;
            }

            ApplyChatHistoryPlan(plan);
        }

        private static void ApplyChatHistoryPlan(ChatLayoutPlan plan)
        {
            try
            {
                ISleekScrollView scrollV2 = UnturnedChatReflection.GetChatScrollViewV2();
                if (scrollV2 != null)
                {
                    scrollV2.PositionScale_Y = plan.ScrollV2PosScaleY;
                    scrollV2.PositionOffset_Y = plan.ScrollV2PosOffsetY;
                    scrollV2.SizeOffset_X = plan.ScrollV2Width;
                }

                // Fallback for legacy IMGUI V1 chat mode
                ISleekScrollView historyV1 = UnturnedChatReflection.GetChatHistoryBoxV1();
                if (historyV1 != null)
                {
                    historyV1.PositionScale_Y = plan.HistoryV1PosScaleY;
                    historyV1.PositionOffset_Y = plan.HistoryV1PosOffsetY;
                }

                SleekChatEntryV1[] previews = UnturnedChatReflection.GetChatPreviewLabelsV1();
                if (previews != null && previews.Length > 0)
                {
                    for (int i = 0; i < previews.Length; i++)
                    {
                        if (previews[i] == null)
                        {
                            continue;
                        }

                        previews[i].PositionScale_Y = plan.PreviewV1PosScaleY;
                        previews[i].PositionOffset_Y = plan.PreviewV1BaseOffsetY + (i * plan.PreviewV1RowStep);
                    }
                }
            }
            catch (Exception ex)
            {
                UnturnedLog.exception(ex, "[CommandHelper] Failed to reposition chat history.");
            }
        }

        private static VanillaChatMetrics ReadLiveHistoryMetrics(VanillaChatMetrics baseMetrics)
        {
            ISleekScrollView scrollV2 = UnturnedChatReflection.GetChatScrollViewV2();
            ISleekScrollView historyV1 = UnturnedChatReflection.GetChatHistoryBoxV1();
            SleekChatEntryV1[] previews = UnturnedChatReflection.GetChatPreviewLabelsV1();

            return new VanillaChatMetrics(
                fieldPosScaleY: baseMetrics.FieldPosScaleY,
                fieldPosOffsetY: baseMetrics.FieldPosOffsetY,
                fieldSizeX: baseMetrics.FieldSizeX,
                fieldSizeY: baseMetrics.FieldSizeY,
                scrollV2PosScaleY: baseMetrics.ScrollV2PosScaleY,
                scrollV2PosOffsetY: baseMetrics.ScrollV2PosOffsetY,
                scrollV2SizeX: baseMetrics.ScrollV2SizeX,
                scrollV2SizeY: scrollV2 != null ? scrollV2.SizeOffset_Y : baseMetrics.ScrollV2SizeY,
                historyV1SizeY: historyV1 != null ? historyV1.SizeOffset_Y : baseMetrics.HistoryV1SizeY,
                previewV1Count: previews != null ? previews.Length : baseMetrics.PreviewV1Count);
        }
    }
}
