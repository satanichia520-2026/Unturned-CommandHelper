using System;

namespace CommandHelper.Core
{
    public readonly struct VanillaChatMetrics
    {
        public float FieldPosScaleY { get; }
        public float FieldPosOffsetY { get; }
        public float FieldSizeX { get; }
        public float FieldSizeY { get; }

        public float ScrollV2PosScaleY { get; }
        public float ScrollV2PosOffsetY { get; }
        public float ScrollV2SizeX { get; }
        public float ScrollV2SizeY { get; }

        public float HistoryV1SizeY { get; }
        public int PreviewV1Count { get; }

        public VanillaChatMetrics(
            float fieldPosScaleY,
            float fieldPosOffsetY,
            float fieldSizeX,
            float fieldSizeY,
            float scrollV2PosScaleY,
            float scrollV2PosOffsetY,
            float scrollV2SizeX,
            float scrollV2SizeY,
            float historyV1SizeY = 0f,
            int previewV1Count = 0)
        {
            FieldPosScaleY = fieldPosScaleY;
            FieldPosOffsetY = fieldPosOffsetY;
            FieldSizeX = fieldSizeX;
            FieldSizeY = fieldSizeY > 0f ? fieldSizeY : 30f;
            ScrollV2PosScaleY = scrollV2PosScaleY;
            ScrollV2PosOffsetY = scrollV2PosOffsetY;
            ScrollV2SizeX = scrollV2SizeX;
            ScrollV2SizeY = scrollV2SizeY;
            HistoryV1SizeY = historyV1SizeY;
            PreviewV1Count = Math.Max(0, previewV1Count);
        }
    }

    public readonly struct ChatLayoutInputs
    {
        public bool ModEnabled { get; }
        public bool UseBottomLeft { get; }
        public bool MoveChatHistoryWithInput { get; }
        public float ConfiguredInputWidth { get; }
        public bool LifeBoxVisible { get; }
        public float LifeBoxHeight { get; }
        public VanillaChatMetrics Vanilla { get; }

        public ChatLayoutInputs(
            bool modEnabled,
            bool useBottomLeft,
            bool moveChatHistoryWithInput,
            float configuredInputWidth,
            bool lifeBoxVisible,
            float lifeBoxHeight,
            VanillaChatMetrics vanilla)
        {
            ModEnabled = modEnabled;
            UseBottomLeft = useBottomLeft;
            MoveChatHistoryWithInput = moveChatHistoryWithInput;
            ConfiguredInputWidth = configuredInputWidth;
            LifeBoxVisible = lifeBoxVisible;
            LifeBoxHeight = lifeBoxHeight;
            Vanilla = vanilla;
        }
    }

    public readonly struct ChatLayoutPlan : IEquatable<ChatLayoutPlan>
    {
        public float FieldPosScaleY { get; }
        public float FieldPosOffsetY { get; }
        public float FieldWidth { get; }
        public float FieldHeight { get; }
        public float ClosedFieldOffsetX { get; }

        public bool MoveHistoryBottomLeft { get; }
        public float ScrollV2PosScaleY { get; }
        public float ScrollV2PosOffsetY { get; }
        public float ScrollV2Width { get; }

        public float HistoryV1PosScaleY { get; }
        public float HistoryV1PosOffsetY { get; }

        public float PreviewV1PosScaleY { get; }
        public float PreviewV1BaseOffsetY { get; }
        public float PreviewV1RowStep { get; }

        public bool ExpandSuggestionsUpward { get; }

        public ChatLayoutPlan(
            float fieldPosScaleY,
            float fieldPosOffsetY,
            float fieldWidth,
            float fieldHeight,
            float closedFieldOffsetX,
            bool moveHistoryBottomLeft,
            float scrollV2PosScaleY,
            float scrollV2PosOffsetY,
            float scrollV2Width,
            float historyV1PosScaleY,
            float historyV1PosOffsetY,
            float previewV1PosScaleY,
            float previewV1BaseOffsetY,
            float previewV1RowStep,
            bool expandSuggestionsUpward)
        {
            FieldPosScaleY = fieldPosScaleY;
            FieldPosOffsetY = fieldPosOffsetY;
            FieldWidth = fieldWidth;
            FieldHeight = fieldHeight;
            ClosedFieldOffsetX = closedFieldOffsetX;
            MoveHistoryBottomLeft = moveHistoryBottomLeft;
            ScrollV2PosScaleY = scrollV2PosScaleY;
            ScrollV2PosOffsetY = scrollV2PosOffsetY;
            ScrollV2Width = scrollV2Width;
            HistoryV1PosScaleY = historyV1PosScaleY;
            HistoryV1PosOffsetY = historyV1PosOffsetY;
            PreviewV1PosScaleY = previewV1PosScaleY;
            PreviewV1BaseOffsetY = previewV1BaseOffsetY;
            PreviewV1RowStep = previewV1RowStep;
            ExpandSuggestionsUpward = expandSuggestionsUpward;
        }

        public bool Equals(ChatLayoutPlan other)
        {
            return Approximately(FieldPosScaleY, other.FieldPosScaleY)
                && Approximately(FieldPosOffsetY, other.FieldPosOffsetY)
                && Approximately(FieldWidth, other.FieldWidth)
                && Approximately(FieldHeight, other.FieldHeight)
                && Approximately(ClosedFieldOffsetX, other.ClosedFieldOffsetX)
                && MoveHistoryBottomLeft == other.MoveHistoryBottomLeft
                && Approximately(ScrollV2PosScaleY, other.ScrollV2PosScaleY)
                && Approximately(ScrollV2PosOffsetY, other.ScrollV2PosOffsetY)
                && Approximately(ScrollV2Width, other.ScrollV2Width)
                && Approximately(HistoryV1PosScaleY, other.HistoryV1PosScaleY)
                && Approximately(HistoryV1PosOffsetY, other.HistoryV1PosOffsetY)
                && Approximately(PreviewV1PosScaleY, other.PreviewV1PosScaleY)
                && Approximately(PreviewV1BaseOffsetY, other.PreviewV1BaseOffsetY)
                && Approximately(PreviewV1RowStep, other.PreviewV1RowStep)
                && ExpandSuggestionsUpward == other.ExpandSuggestionsUpward;
        }

        public override bool Equals(object obj)
        {
            return obj is ChatLayoutPlan other && Equals(other);
        }

        public override int GetHashCode()
        {
            return HashCode.Combine(
                Math.Round(FieldPosOffsetY, 2),
                Math.Round(FieldWidth, 2),
                MoveHistoryBottomLeft,
                ExpandSuggestionsUpward,
                Math.Round(ScrollV2PosOffsetY, 2));
        }

        private static bool Approximately(float a, float b)
        {
            return Math.Abs(a - b) <= 0.001f;
        }
    }

    public readonly struct PopupLayoutPlan : IEquatable<PopupLayoutPlan>
    {
        public float PosOffsetX { get; }
        public float PosScaleY { get; }
        public float PosOffsetY { get; }
        public float Width { get; }
        public float TotalHeight { get; }
        public float UsageBarOffsetY { get; }
        public float RowsStartOffsetY { get; }
        public float RowHeight { get; }
        public float RowStride { get; }

        public PopupLayoutPlan(
            float posOffsetX,
            float posScaleY,
            float posOffsetY,
            float width,
            float totalHeight,
            float usageBarOffsetY,
            float rowsStartOffsetY,
            float rowHeight,
            float rowStride)
        {
            PosOffsetX = posOffsetX;
            PosScaleY = posScaleY;
            PosOffsetY = posOffsetY;
            Width = width;
            TotalHeight = totalHeight;
            UsageBarOffsetY = usageBarOffsetY;
            RowsStartOffsetY = rowsStartOffsetY;
            RowHeight = rowHeight;
            RowStride = rowStride;
        }

        public float GetRowOffsetY(int visibleRowIndex)
        {
            return RowsStartOffsetY + (visibleRowIndex * RowStride);
        }

        public bool Equals(PopupLayoutPlan other)
        {
            return Math.Abs(PosOffsetX - other.PosOffsetX) <= 0.001f
                && Math.Abs(PosScaleY - other.PosScaleY) <= 0.001f
                && Math.Abs(PosOffsetY - other.PosOffsetY) <= 0.001f
                && Math.Abs(Width - other.Width) <= 0.001f
                && Math.Abs(TotalHeight - other.TotalHeight) <= 0.001f
                && Math.Abs(UsageBarOffsetY - other.UsageBarOffsetY) <= 0.001f
                && Math.Abs(RowsStartOffsetY - other.RowsStartOffsetY) <= 0.001f
                && Math.Abs(RowHeight - other.RowHeight) <= 0.001f
                && Math.Abs(RowStride - other.RowStride) <= 0.001f;
        }

        public override bool Equals(object obj)
        {
            return obj is PopupLayoutPlan other && Equals(other);
        }

        public override int GetHashCode()
        {
            return HashCode.Combine(
                Math.Round(PosOffsetY, 2),
                Math.Round(Width, 2),
                Math.Round(TotalHeight, 2));
        }
    }

    /// <summary>
    /// Pure in-process geometry calculator unifying Chat Layout (chat input + V2/V1 history)
    /// and Suggestion Popup placement &amp; row coordinates.
    /// </summary>
    public static class ChatLayoutCalculator
    {
        public const float DefaultFallbackReservedBottom = 220f;
        public const float StatusIconsAllowance = 70f;
        public const float HistoryGapAboveInput = 10f;
        public const float PreviewV1RowHeight = 40f;
        public const float ClosedFieldExtraMargin = 50f;
        public const float MinBottomLeftHistoryWidth = 630f;
        public const float HistoryExtraWidthOverInput = 130f;

        public const float PopupOffsetX = 100f;
        public const float UsageBarHeight = 28f;
        public const float RowHeight = 28f;
        public const float RowGap = 2f;
        public const float SectionGap = 4f;
        public const float UpwardPopupGap = 6f;
        public const float DownwardPopupGap = 4f;

        public static ChatLayoutPlan ComputeChatLayout(ChatLayoutInputs inputs)
        {
            VanillaChatMetrics v = inputs.Vanilla;
            float fieldHeight = v.FieldSizeY > 0f ? v.FieldSizeY : 30f;

            if (!inputs.ModEnabled || !inputs.UseBottomLeft)
            {
                float vanillaWidth = inputs.ModEnabled ? inputs.ConfiguredInputWidth : v.FieldSizeX;
                return new ChatLayoutPlan(
                    fieldPosScaleY: v.FieldPosScaleY,
                    fieldPosOffsetY: v.FieldPosOffsetY,
                    fieldWidth: vanillaWidth,
                    fieldHeight: fieldHeight,
                    closedFieldOffsetX: -vanillaWidth - ClosedFieldExtraMargin,
                    moveHistoryBottomLeft: false,
                    scrollV2PosScaleY: v.ScrollV2PosScaleY,
                    scrollV2PosOffsetY: v.ScrollV2PosOffsetY,
                    scrollV2Width: v.ScrollV2SizeX,
                    historyV1PosScaleY: 0f,
                    historyV1PosOffsetY: 0f,
                    previewV1PosScaleY: 0f,
                    previewV1BaseOffsetY: 0f,
                    previewV1RowStep: PreviewV1RowHeight,
                    expandSuggestionsUpward: false);
            }

            float targetWidth = inputs.ConfiguredInputWidth;
            float reservedBottom = (inputs.LifeBoxVisible && inputs.LifeBoxHeight > 0f)
                ? inputs.LifeBoxHeight + StatusIconsAllowance
                : DefaultFallbackReservedBottom;
            float targetFieldY = -(reservedBottom + fieldHeight);

            bool moveHistory = inputs.MoveChatHistoryWithInput;
            float scrollV2ScaleY = moveHistory ? 1.0f : v.ScrollV2PosScaleY;
            float scrollV2OffsetY = moveHistory
                ? targetFieldY - v.ScrollV2SizeY - HistoryGapAboveInput
                : v.ScrollV2PosOffsetY;
            float scrollV2Width = moveHistory
                ? Math.Max(MinBottomLeftHistoryWidth, targetWidth + HistoryExtraWidthOverInput)
                : v.ScrollV2SizeX;

            float historyV1ScaleY = moveHistory ? 1.0f : 0f;
            float historyV1OffsetY = moveHistory
                ? targetFieldY - v.HistoryV1SizeY - HistoryGapAboveInput
                : 0f;

            float previewV1ScaleY = moveHistory ? 1.0f : 0f;
            float previewV1BaseY = moveHistory
                ? targetFieldY - (v.PreviewV1Count * PreviewV1RowHeight) - HistoryGapAboveInput
                : 0f;

            return new ChatLayoutPlan(
                fieldPosScaleY: 1.0f,
                fieldPosOffsetY: targetFieldY,
                fieldWidth: targetWidth,
                fieldHeight: fieldHeight,
                closedFieldOffsetX: -targetWidth - ClosedFieldExtraMargin,
                moveHistoryBottomLeft: moveHistory,
                scrollV2PosScaleY: scrollV2ScaleY,
                scrollV2PosOffsetY: scrollV2OffsetY,
                scrollV2Width: scrollV2Width,
                historyV1PosScaleY: historyV1ScaleY,
                historyV1PosOffsetY: historyV1OffsetY,
                previewV1PosScaleY: previewV1ScaleY,
                previewV1BaseOffsetY: previewV1BaseY,
                previewV1RowStep: PreviewV1RowHeight,
                expandSuggestionsUpward: true);
        }

        public static PopupLayoutPlan ComputePopupLayout(ChatLayoutPlan chatPlan, int visibleRowCount)
        {
            int count = Math.Max(0, visibleRowCount);
            float rowsBlockHeight = count > 0
                ? (count * RowHeight) + ((count - 1) * RowGap)
                : 0f;
            float totalHeight = count > 0
                ? UsageBarHeight + SectionGap + rowsBlockHeight
                : UsageBarHeight;

            float fieldHeight = chatPlan.FieldHeight > 0f ? chatPlan.FieldHeight : 30f;
            float posOffsetY = chatPlan.ExpandSuggestionsUpward
                ? chatPlan.FieldPosOffsetY - totalHeight - UpwardPopupGap
                : chatPlan.FieldPosOffsetY + fieldHeight + DownwardPopupGap;

            return new PopupLayoutPlan(
                posOffsetX: PopupOffsetX,
                posScaleY: chatPlan.FieldPosScaleY,
                posOffsetY: posOffsetY,
                width: chatPlan.FieldWidth,
                totalHeight: totalHeight,
                usageBarOffsetY: 0f,
                rowsStartOffsetY: UsageBarHeight + SectionGap,
                rowHeight: RowHeight,
                rowStride: RowHeight + RowGap);
        }
    }
}
