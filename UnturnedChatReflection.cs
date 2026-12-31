using System;
using System.Reflection;
using SDG.Unturned;

namespace CommandHelper
{
    /// <summary>
    /// Single internal reflection adapter consolidating every Unturned PlayerLifeUI private static field
    /// and GlazierStringField_uGUI / TMP_InputField handle into one place for update locality.
    /// Deliberately concrete (no mock port) because only one real runtime exists.
    /// </summary>
    internal static class UnturnedChatReflection
    {
        private static readonly FieldInfo ChatScrollV2Field =
            typeof(PlayerLifeUI).GetField("chatScrollViewV2", BindingFlags.Static | BindingFlags.NonPublic);

        private static readonly FieldInfo ChatHistoryV1Field =
            typeof(PlayerLifeUI).GetField("chatHistoryBoxV1", BindingFlags.Static | BindingFlags.NonPublic);

        private static readonly FieldInfo ChatPreviewV1Field =
            typeof(PlayerLifeUI).GetField("chatPreviewLabelsV1", BindingFlags.Static | BindingFlags.NonPublic);

        private static readonly FieldInfo LifeBoxField =
            typeof(PlayerLifeUI).GetField("lifeBox", BindingFlags.Static | BindingFlags.NonPublic);

        private static readonly FieldInfo RepeatChatIndexField =
            typeof(PlayerLifeUI).GetField("repeatChatIndex", BindingFlags.Static | BindingFlags.NonPublic);

        // Cached reflection handles for TMP_InputField caret & focus-selection control (zero Unity.TextMeshPro compile dependency).
        private static FieldInfo fieldComponentField;
        private static PropertyInfo isFocusedProp;
        private static PropertyInfo onFocusSelectAllProp;
        private static PropertyInfo caretPositionProp;
        private static PropertyInfo selectionAnchorProp;
        private static PropertyInfo selectionFocusProp;
        private static PropertyInfo stringPositionProp;
        private static PropertyInfo selectionStringAnchorProp;
        private static PropertyInfo selectionStringFocusProp;
        private static MethodInfo moveTextEndMethod;
        private static bool tmpReflectionResolved;

        public static ISleekScrollView GetChatScrollViewV2()
        {
            try { return ChatScrollV2Field?.GetValue(null) as ISleekScrollView; }
            catch { return null; }
        }

        public static ISleekScrollView GetChatHistoryBoxV1()
        {
            try { return ChatHistoryV1Field?.GetValue(null) as ISleekScrollView; }
            catch { return null; }
        }

        public static SleekChatEntryV1[] GetChatPreviewLabelsV1()
        {
            try { return ChatPreviewV1Field?.GetValue(null) as SleekChatEntryV1[]; }
            catch { return null; }
        }

        public static ISleekBox GetLifeBox()
        {
            try { return LifeBoxField?.GetValue(null) as ISleekBox; }
            catch { return null; }
        }

        public static void ResetVanillaRepeatChatIndex()
        {
            try
            {
                RepeatChatIndexField?.SetValue(null, -1);
            }
            catch
            {
                // Safe to ignore if unavailable.
            }
        }

        public static bool? DisableFocusSelectAll(ISleekField field)
        {
            try
            {
                object tmpInput = GetTmpInputField(field);
                if (tmpInput != null && onFocusSelectAllProp != null)
                {
                    bool original = (bool)onFocusSelectAllProp.GetValue(tmpInput);
                    // Prevents TMP_InputField.LateUpdate() from selecting all text when opening chat with pre-filled '/'.
                    onFocusSelectAllProp.SetValue(tmpInput, false);
                    return original;
                }
            }
            catch
            {
                // Non-uGUI backend; safe to ignore.
            }

            return null;
        }

        public static void RestoreFocusSelectAll(ISleekField field, bool originalValue)
        {
            try
            {
                object tmpInput = GetTmpInputField(field);
                if (tmpInput != null && onFocusSelectAllProp != null)
                {
                    onFocusSelectAllProp.SetValue(tmpInput, originalValue);
                }
            }
            catch
            {
                // Safe to ignore.
            }
        }

        public static void EnsureFieldFocused(ISleekField field)
        {
            if (field == null)
            {
                return;
            }

            try
            {
                object tmpInput = GetTmpInputField(field);
                if (tmpInput != null && isFocusedProp != null && (bool)isFocusedProp.GetValue(tmpInput))
                {
                    // Avoid re-invoking ActivateInputField() when already focused.
                    return;
                }
            }
            catch
            {
                // Fall back to FocusControl below.
            }

            field.FocusControl();
        }

        public static void MoveCaretToEnd(ISleekField field, int length)
        {
            if (field == null)
            {
                return;
            }

            try
            {
                object tmpInput = GetTmpInputField(field);
                if (tmpInput == null)
                {
                    return;
                }

                moveTextEndMethod?.Invoke(tmpInput, new object[] { false });
                stringPositionProp?.SetValue(tmpInput, length);
                selectionStringAnchorProp?.SetValue(tmpInput, length);
                selectionStringFocusProp?.SetValue(tmpInput, length);
                caretPositionProp?.SetValue(tmpInput, length);
                selectionAnchorProp?.SetValue(tmpInput, length);
                selectionFocusProp?.SetValue(tmpInput, length);
            }
            catch
            {
                // Non-uGUI backend (IMGUI/UITK) or layout edge case; safe to ignore.
            }
        }

        private static object GetTmpInputField(ISleekField field)
        {
            if (field == null)
            {
                return null;
            }

            if (!tmpReflectionResolved)
            {
                Type fieldType = field.GetType();
                while (fieldType != null && fieldComponentField == null)
                {
                    fieldComponentField = fieldType.GetField("fieldComponent", BindingFlags.Instance | BindingFlags.NonPublic);
                    fieldType = fieldType.BaseType;
                }

                if (fieldComponentField != null)
                {
                    Type tmpType = fieldComponentField.FieldType;
                    isFocusedProp = tmpType.GetProperty("isFocused", BindingFlags.Instance | BindingFlags.Public);
                    onFocusSelectAllProp = tmpType.GetProperty("onFocusSelectAll", BindingFlags.Instance | BindingFlags.Public);
                    caretPositionProp = tmpType.GetProperty("caretPosition", BindingFlags.Instance | BindingFlags.Public);
                    selectionAnchorProp = tmpType.GetProperty("selectionAnchorPosition", BindingFlags.Instance | BindingFlags.Public);
                    selectionFocusProp = tmpType.GetProperty("selectionFocusPosition", BindingFlags.Instance | BindingFlags.Public);
                    stringPositionProp = tmpType.GetProperty("stringPosition", BindingFlags.Instance | BindingFlags.Public);
                    selectionStringAnchorProp = tmpType.GetProperty("selectionStringAnchorPosition", BindingFlags.Instance | BindingFlags.Public);
                    selectionStringFocusProp = tmpType.GetProperty("selectionStringFocusPosition", BindingFlags.Instance | BindingFlags.Public);
                    moveTextEndMethod = tmpType.GetMethod("MoveTextEnd", BindingFlags.Instance | BindingFlags.Public, null, new[] { typeof(bool) }, null);
                }

                tmpReflectionResolved = true;
            }

            return fieldComponentField?.GetValue(field);
        }
    }
}
