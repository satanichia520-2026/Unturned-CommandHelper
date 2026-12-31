using System;
using CommandHelper.Core;
using SDG.Unturned;
using UnityEngine;

namespace CommandHelper
{
    /// <summary>
    /// Passive native Glazier renderer for Suggestion Popup &amp; inline ghost preview.
    /// Owns zero selection/scroll state, zero layout math, and zero Provider/Config dependencies.
    /// </summary>
    internal sealed class CommandSuggestionUI
    {
        private const int MaxRowPoolSize = 15;
        private static readonly Color SelectedHighlightColor = new Color(1.0f, 0.92f, 0.45f);

        private sealed class SuggestionRowWidget
        {
            public ISleekButton Button;
            public ISleekLabel MarkerLabel;
            public ISleekImage IconImage;
            public ISleekLabel TitleLabel;
            public ISleekLabel SubtitleLabel;
            public int IconRequestVersion;
        }

        private readonly SleekFullscreenBox parentContainer;
        private readonly ISleekField attachedChatField;
        private readonly System.Action<int> onVisibleRowClicked;
        private readonly System.Action<AssetIconKey, ISleekImage, Func<bool>> requestItemIcon;

        private readonly ISleekElement popupRoot;
        private readonly ISleekBox usageBox;
        private readonly ISleekLabel usageLabel;
        private readonly ISleekLabel counterLabel;
        private readonly ISleekLabel cheatWarnLabel;
        private readonly SuggestionRowWidget[] rowPool = new SuggestionRowWidget[MaxRowPoolSize];
        private readonly ISleekLabel ghostPreviewLabel;

        private bool isDisposed;

        public CommandSuggestionUI(
            SleekFullscreenBox parentContainer,
            ISleekField chatField,
            System.Action<int> onVisibleRowClicked,
            System.Action<AssetIconKey, ISleekImage, Func<bool>> requestItemIcon)
        {
            this.parentContainer = parentContainer;
            this.attachedChatField = chatField;
            this.onVisibleRowClicked = onVisibleRowClicked;
            this.requestItemIcon = requestItemIcon;

            popupRoot = Glazier.Get().CreateFrame();
            popupRoot.PositionOffset_X = ChatLayoutCalculator.PopupOffsetX;
            popupRoot.SizeOffset_X = chatField.SizeOffset_X;
            popupRoot.IsVisible = false;
            this.parentContainer.AddChild(popupRoot);

            float usageBarHeight = ChatLayoutCalculator.UsageBarHeight;
            float rowHeight = ChatLayoutCalculator.RowHeight;

            // Native usage / syntax banner
            usageBox = Glazier.Get().CreateBox();
            usageBox.SizeScale_X = 1f;
            usageBox.SizeOffset_Y = usageBarHeight;
            popupRoot.AddChild(usageBox);

            usageLabel = Glazier.Get().CreateLabel();
            usageLabel.PositionOffset_X = 10f;
            usageLabel.SizeScale_X = 1f;
            usageLabel.SizeOffset_X = -150f;
            usageLabel.SizeOffset_Y = usageBarHeight;
            usageLabel.TextAlignment = TextAnchor.MiddleLeft;
            usageLabel.FontSize = ESleekFontSize.Small;
            usageBox.AddChild(usageLabel);

            cheatWarnLabel = Glazier.Get().CreateLabel();
            cheatWarnLabel.PositionScale_X = 1f;
            cheatWarnLabel.PositionOffset_X = -148f;
            cheatWarnLabel.SizeOffset_X = 94f;
            cheatWarnLabel.SizeOffset_Y = usageBarHeight;
            cheatWarnLabel.TextAlignment = TextAnchor.MiddleRight;
            cheatWarnLabel.FontSize = ESleekFontSize.Tiny;
            cheatWarnLabel.TextColor = ESleekTint.BAD;
            cheatWarnLabel.Text = "未开作弊";
            cheatWarnLabel.IsVisible = false;
            usageBox.AddChild(cheatWarnLabel);

            counterLabel = Glazier.Get().CreateLabel();
            counterLabel.PositionScale_X = 1f;
            counterLabel.PositionOffset_X = -52f;
            counterLabel.SizeOffset_X = 44f;
            counterLabel.SizeOffset_Y = usageBarHeight;
            counterLabel.TextAlignment = TextAnchor.MiddleRight;
            counterLabel.FontSize = ESleekFontSize.Tiny;
            counterLabel.TextColor = new SleekColor(ESleekTint.FONT, 0.65f);
            usageBox.AddChild(counterLabel);

            // Pre-allocate pooled suggestion rows (zero allocation during typing)
            for (int i = 0; i < MaxRowPoolSize; i++)
            {
                int capturedRowIndex = i;
                SuggestionRowWidget row = new SuggestionRowWidget();

                row.Button = Glazier.Get().CreateButton();
                row.Button.SizeScale_X = 1f;
                row.Button.SizeOffset_Y = rowHeight;
                row.Button.IsVisible = false;
                row.Button.OnClicked += _ => OnClickedRow(capturedRowIndex);
                popupRoot.AddChild(row.Button);

                row.MarkerLabel = Glazier.Get().CreateLabel();
                row.MarkerLabel.PositionOffset_X = 4f;
                row.MarkerLabel.SizeOffset_X = 16f;
                row.MarkerLabel.SizeOffset_Y = rowHeight;
                row.MarkerLabel.TextAlignment = TextAnchor.MiddleCenter;
                row.MarkerLabel.FontSize = ESleekFontSize.Default;
                row.MarkerLabel.FontStyle = FontStyle.Bold;
                row.MarkerLabel.TextColor = new SleekColor(SelectedHighlightColor);
                row.MarkerLabel.Text = ">";
                row.MarkerLabel.IsVisible = false;
                row.Button.AddChild(row.MarkerLabel);

                row.IconImage = Glazier.Get().CreateImage();
                row.IconImage.PositionOffset_X = 22f;
                row.IconImage.PositionOffset_Y = 2f;
                row.IconImage.SizeOffset_X = 24f;
                row.IconImage.SizeOffset_Y = 24f;
                row.IconImage.ShouldDestroyTexture = false;
                row.IconImage.IsVisible = false;
                row.Button.AddChild(row.IconImage);

                row.TitleLabel = Glazier.Get().CreateLabel();
                row.TitleLabel.PositionOffset_X = 22f;
                row.TitleLabel.SizeScale_X = 0.56f;
                row.TitleLabel.SizeOffset_X = -24f;
                row.TitleLabel.SizeOffset_Y = rowHeight;
                row.TitleLabel.TextAlignment = TextAnchor.MiddleLeft;
                row.TitleLabel.FontSize = ESleekFontSize.Default;
                row.Button.AddChild(row.TitleLabel);

                row.SubtitleLabel = Glazier.Get().CreateLabel();
                row.SubtitleLabel.PositionScale_X = 0.56f;
                row.SubtitleLabel.SizeScale_X = 0.44f;
                row.SubtitleLabel.SizeOffset_X = -10f;
                row.SubtitleLabel.SizeOffset_Y = rowHeight;
                row.SubtitleLabel.TextAlignment = TextAnchor.MiddleRight;
                row.SubtitleLabel.FontSize = ESleekFontSize.Small;
                row.SubtitleLabel.TextColor = new SleekColor(ESleekTint.FONT, 0.65f);
                row.Button.AddChild(row.SubtitleLabel);

                rowPool[i] = row;
            }

            // Inline right-aligned ghost hint inside chatField
            ghostPreviewLabel = Glazier.Get().CreateLabel();
            ghostPreviewLabel.PositionScale_X = 0.45f;
            ghostPreviewLabel.SizeScale_X = 0.55f;
            ghostPreviewLabel.SizeOffset_X = -8f;
            ghostPreviewLabel.SizeScale_Y = 1f;
            ghostPreviewLabel.TextAlignment = TextAnchor.MiddleRight;
            ghostPreviewLabel.FontSize = ESleekFontSize.Small;
            ghostPreviewLabel.TextColor = new SleekColor(ESleekTint.FONT, 0.45f);
            ghostPreviewLabel.IsVisible = false;
            attachedChatField.AddChild(ghostPreviewLabel);
        }

        public void Render(PopupSnapshot snapshot, PopupLayoutPlan layout, bool showItemIcons)
        {
            if (isDisposed)
            {
                return;
            }

            if (snapshot == null || !snapshot.IsVisible)
            {
                Hide();
                return;
            }

            popupRoot.PositionOffset_X = layout.PosOffsetX;
            popupRoot.PositionScale_Y = layout.PosScaleY;
            popupRoot.PositionOffset_Y = layout.PosOffsetY;
            popupRoot.SizeOffset_X = layout.Width;
            popupRoot.SizeOffset_Y = layout.TotalHeight;
            usageBox.PositionOffset_Y = layout.UsageBarOffsetY;

            usageLabel.Text = snapshot.UsageLine;
            cheatWarnLabel.IsVisible = snapshot.ShowCheatsWarning;
            usageLabel.SizeOffset_X = snapshot.ShowCheatsWarning ? -156f : -62f;
            counterLabel.Text = snapshot.CounterText;

            int visibleCount = Math.Min(snapshot.VisibleRowCount, MaxRowPoolSize);
            for (int rowIdx = 0; rowIdx < MaxRowPoolSize; rowIdx++)
            {
                SuggestionRowWidget row = rowPool[rowIdx];
                if (rowIdx >= visibleCount)
                {
                    row.IconRequestVersion++;
                    row.Button.IsVisible = false;
                    row.IconImage.Texture = null;
                    row.IconImage.IsVisible = false;
                    continue;
                }

                PopupRowSnapshot rowData = snapshot.VisibleRows[rowIdx];
                Suggestion item = rowData.Item;
                bool isSelected = rowData.IsSelected;

                row.Button.PositionOffset_Y = layout.GetRowOffsetY(rowIdx);
                row.Button.IsVisible = true;
                row.Button.BackgroundColor = isSelected
                    ? new SleekColor(ESleekTint.BACKGROUND, 1.0f)
                    : new SleekColor(ESleekTint.BACKGROUND, 0.72f);

                row.MarkerLabel.IsVisible = isSelected;

                bool hasIcon = showItemIcons && item.IconKey.HasValue && requestItemIcon != null;
                if (hasIcon)
                {
                    row.TitleLabel.PositionOffset_X = 50f;
                    row.TitleLabel.SizeOffset_X = -52f;
                    row.IconImage.Texture = null;
                    row.IconImage.IsVisible = false;

                    int requestVersion = ++row.IconRequestVersion;
                    requestItemIcon(
                        item.IconKey.Value,
                        row.IconImage,
                        () => !isDisposed && row.IconRequestVersion == requestVersion && row.Button.IsVisible);
                }
                else
                {
                    row.IconRequestVersion++;
                    row.IconImage.Texture = null;
                    row.IconImage.IsVisible = false;
                    row.TitleLabel.PositionOffset_X = 22f;
                    row.TitleLabel.SizeOffset_X = -24f;
                }

                row.TitleLabel.Text = item.DisplayTitle;
                row.TitleLabel.FontStyle = isSelected ? FontStyle.Bold : FontStyle.Normal;
                row.TitleLabel.TextColor = item.Rarity.HasValue
                    ? new SleekColor(UnturnedWorldAdapter.GetRarityColor(item.Rarity.Value))
                    : (isSelected ? new SleekColor(SelectedHighlightColor) : new SleekColor(ESleekTint.FONT));

                row.SubtitleLabel.Text = item.DisplaySubtitle;
                row.SubtitleLabel.TextColor = isSelected
                    ? new SleekColor(ESleekTint.FONT, 0.9f)
                    : new SleekColor(ESleekTint.FONT, 0.62f);
            }

            if (ghostPreviewLabel != null)
            {
                ghostPreviewLabel.IsVisible = snapshot.ShowGhostPreview;
                if (snapshot.ShowGhostPreview)
                {
                    ghostPreviewLabel.Text = snapshot.GhostPreviewText;
                }
            }

            popupRoot.IsVisible = true;
        }

        public void Hide()
        {
            if (isDisposed)
            {
                return;
            }

            if (popupRoot != null)
            {
                popupRoot.IsVisible = false;
            }

            if (ghostPreviewLabel != null)
            {
                ghostPreviewLabel.IsVisible = false;
            }

            for (int i = 0; i < rowPool.Length; i++)
            {
                if (rowPool[i]?.Button != null)
                {
                    rowPool[i].IconRequestVersion++;
                    rowPool[i].Button.IsVisible = false;
                    rowPool[i].IconImage.Texture = null;
                    rowPool[i].IconImage.IsVisible = false;
                }
            }
        }

        public void Dispose()
        {
            if (isDisposed)
            {
                return;
            }

            isDisposed = true;

            try
            {
                for (int i = 0; i < rowPool.Length; i++)
                {
                    if (rowPool[i]?.IconImage != null)
                    {
                        rowPool[i].IconImage.Texture = null;
                    }
                }

                if (attachedChatField != null && ghostPreviewLabel != null)
                {
                    attachedChatField.RemoveChild(ghostPreviewLabel);
                }

                if (parentContainer != null && popupRoot != null)
                {
                    parentContainer.RemoveChild(popupRoot);
                }
            }
            catch
            {
                // Underlying PlayerLifeUI may already be tearing down on level exit.
            }
        }

        private void OnClickedRow(int visibleRowIndex)
        {
            if (!isDisposed)
            {
                onVisibleRowClicked?.Invoke(visibleRowIndex);
            }
        }
    }
}
