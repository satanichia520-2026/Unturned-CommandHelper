using CommandHelper.Core;
using Xunit;

namespace CommandHelper.Tests
{
    public sealed class ChatLayoutCalculatorTests
    {
        private static VanillaChatMetrics CreateVanillaMetrics()
        {
            return new VanillaChatMetrics(
                fieldPosScaleY: 0f,
                fieldPosOffsetY: 170f,
                fieldSizeX: 500f,
                fieldSizeY: 30f,
                scrollV2PosScaleY: 0f,
                scrollV2PosOffsetY: 10f,
                scrollV2SizeX: 630f,
                scrollV2SizeY: 150f,
                historyV1SizeY: 150f,
                previewV1Count: 5);
        }

        [Fact]
        public void BottomLeft_WithVisibleLifeBox_DocksAboveStatusIconsAndMovesHistory()
        {
            var inputs = new ChatLayoutInputs(
                modEnabled: true,
                useBottomLeft: true,
                moveChatHistoryWithInput: true,
                configuredInputWidth: 520f,
                lifeBoxVisible: true,
                lifeBoxHeight: 160f,
                vanilla: CreateVanillaMetrics());

            ChatLayoutPlan plan = ChatLayoutCalculator.ComputeChatLayout(inputs);

            // reservedBottom = 160 + 70 = 230; fieldY = -(230 + 30) = -260
            Assert.Equal(1.0f, plan.FieldPosScaleY);
            Assert.Equal(-260f, plan.FieldPosOffsetY);
            Assert.Equal(520f, plan.FieldWidth);
            Assert.Equal(-570f, plan.ClosedFieldOffsetX);
            Assert.True(plan.ExpandSuggestionsUpward);
            Assert.True(plan.MoveHistoryBottomLeft);

            // ScrollV2 sits 10px above field: -260 - 150 - 10 = -420; width = max(630, 520 + 130 = 650)
            Assert.Equal(1.0f, plan.ScrollV2PosScaleY);
            Assert.Equal(-420f, plan.ScrollV2PosOffsetY);
            Assert.Equal(650f, plan.ScrollV2Width);

            // V1 preview base: -260 - (5 * 40) - 10 = -470
            Assert.Equal(1.0f, plan.PreviewV1PosScaleY);
            Assert.Equal(-470f, plan.PreviewV1BaseOffsetY);
        }

        [Fact]
        public void BottomLeft_HiddenLifeBoxFallsBackTo220_AndRespectsMoveHistoryFalse()
        {
            var inputs = new ChatLayoutInputs(
                modEnabled: true,
                useBottomLeft: true,
                moveChatHistoryWithInput: false,
                configuredInputWidth: 450f,
                lifeBoxVisible: false,
                lifeBoxHeight: 0f,
                vanilla: CreateVanillaMetrics());

            ChatLayoutPlan plan = ChatLayoutCalculator.ComputeChatLayout(inputs);

            // fallback reservedBottom = 220; fieldY = -(220 + 30) = -250
            Assert.Equal(-250f, plan.FieldPosOffsetY);
            Assert.False(plan.MoveHistoryBottomLeft);
            Assert.Equal(0f, plan.ScrollV2PosScaleY);
            Assert.Equal(10f, plan.ScrollV2PosOffsetY);
            Assert.Equal(630f, plan.ScrollV2Width);
            Assert.True(plan.ExpandSuggestionsUpward);
        }

        [Fact]
        public void VanillaMode_PlansAreValueEqualAcrossFrames_FixingPerFrameReflectionBug()
        {
            var inputs = new ChatLayoutInputs(
                modEnabled: true,
                useBottomLeft: false,
                moveChatHistoryWithInput: true,
                configuredInputWidth: 600f,
                lifeBoxVisible: true,
                lifeBoxHeight: 160f,
                vanilla: CreateVanillaMetrics());

            ChatLayoutPlan frame1 = ChatLayoutCalculator.ComputeChatLayout(inputs);
            ChatLayoutPlan frame2 = ChatLayoutCalculator.ComputeChatLayout(inputs);

            Assert.Equal(frame1, frame2);
            Assert.Equal(0f, frame1.FieldPosScaleY);
            Assert.Equal(170f, frame1.FieldPosOffsetY);
            Assert.Equal(600f, frame1.FieldWidth);
            Assert.False(frame1.ExpandSuggestionsUpward);
            Assert.False(frame1.MoveHistoryBottomLeft);

            // Disabled mod restores exact vanilla 500px width and differs from enabled Vanilla plan
            ChatLayoutPlan disabledPlan = ChatLayoutCalculator.ComputeChatLayout(
                new ChatLayoutInputs(false, false, false, 600f, false, 0f, CreateVanillaMetrics()));
            Assert.NotEqual(frame1, disabledPlan);
            Assert.Equal(500f, disabledPlan.FieldWidth);
        }

        [Fact]
        public void PopupLayout_ComputesUpwardAndDownwardAnchorsAndRowOffsets()
        {
            ChatLayoutPlan bottomLeftPlan = ChatLayoutCalculator.ComputeChatLayout(
                new ChatLayoutInputs(true, true, true, 520f, true, 160f, CreateVanillaMetrics()));
            ChatLayoutPlan vanillaPlan = ChatLayoutCalculator.ComputeChatLayout(
                new ChatLayoutInputs(true, false, false, 520f, false, 0f, CreateVanillaMetrics()));

            // 3 visible rows: rowsHeight = 3*28 + 2*2 = 88; totalHeight = 28 + 4 + 88 = 120
            PopupLayoutPlan upPopup = ChatLayoutCalculator.ComputePopupLayout(bottomLeftPlan, visibleRowCount: 3);
            Assert.Equal(100f, upPopup.PosOffsetX);
            Assert.Equal(1.0f, upPopup.PosScaleY);
            Assert.Equal(520f, upPopup.Width);
            Assert.Equal(120f, upPopup.TotalHeight);
            Assert.Equal(-260f - 120f - 6f, upPopup.PosOffsetY);
            Assert.Equal(32f, upPopup.GetRowOffsetY(0));
            Assert.Equal(62f, upPopup.GetRowOffsetY(1));
            Assert.Equal(92f, upPopup.GetRowOffsetY(2));

            // Vanilla downward: fieldY(170) + fieldHeight(30) + 4 = 204
            PopupLayoutPlan downPopup = ChatLayoutCalculator.ComputePopupLayout(vanillaPlan, visibleRowCount: 3);
            Assert.Equal(0f, downPopup.PosScaleY);
            Assert.Equal(204f, downPopup.PosOffsetY);

            // 0 visible rows: usage bar only = 28px
            PopupLayoutPlan emptyPopup = ChatLayoutCalculator.ComputePopupLayout(bottomLeftPlan, visibleRowCount: 0);
            Assert.Equal(28f, emptyPopup.TotalHeight);
            Assert.Equal(-260f - 28f - 6f, emptyPopup.PosOffsetY);
        }
    }
}
