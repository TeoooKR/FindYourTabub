using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FindYourTabub {
    public class OverlayUI : MonoBehaviour {
        private sealed class ColumnLayout {
            public readonly List<int> SectionIndices = new List<int>();
            public float Width;
            public float Height;
        }

        private sealed class ComputedLayout {
            public bool HasTitle;
            public GUIContent TitleContent;
            public float TitleHeight;

            public GUIContent HeaderContent;
            public float HeaderHeight;

            public GUIContent HintContent;
            public float HintHeight;

            public bool HasError;
            public bool HasResult;
            public GUIContent ErrorContent;

            public List<ColumnLayout> Columns;
            public GUIContent[] DisplayContents;
            public float[] SectionHeights;
            public float SectionGap;
            public float ColumnGap;

            public float PaddingX;
            public float PaddingY;
            public float GapAfterTitle;
            public float GapAfterHeader;
            public float GapBeforeHint;

            public float ContentWidth;
            public float BodyAreaHeight;
            public float PanelWidth;
            public float PanelHeight;

            public bool IsOverflowing;
        }

        private bool _isVisible;
        private int _pendingWheelDelta;

        private Texture2D _bgTexture;
        private Texture2D _borderTexture;
        private Texture2D _dividerTexture;
        private GUIStyle _titleStyle;
        private GUIStyle _headerStyle;
        private GUIStyle _bodyStyle;
        private GUIStyle _bodyMeasureStyle;
        private GUIStyle _errorStyle;
        private GUIStyle _hintStyle;

        private string _cachedPlainRef;
        private string _cachedColoredRef;
        private string[] _plainSections = Array.Empty<string>();
        private string[] _coloredSections = Array.Empty<string>();
        private string[] _plainLines = Array.Empty<string>();
        private string[] _coloredLines = Array.Empty<string>();

        private void Update() {
            if (!CanShowOverlay()) {
                _isVisible = false;
                _pendingWheelDelta = 0;
                return;
            }

            bool isAltHeld = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
            bool isCtrlHeld = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            bool isShiftHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            bool shouldShow = !isAltHeld && isCtrlHeld && !isShiftHeld && Input.GetKey(KeyCode.T);

            if (shouldShow && !_isVisible) {
                _isVisible = true;
                _pendingWheelDelta = 0;
                Main.ExecuteFindTabub();
            } else if (!shouldShow && _isVisible) {
                _isVisible = false;
                _pendingWheelDelta = 0;
            }

            if (_isVisible) {
                float scroll = Input.mouseScrollDelta.y;
                if (scroll > 0f) {
                    _pendingWheelDelta++;
                } else if (scroll < 0f) {
                    _pendingWheelDelta--;
                }
            }
        }

        private static bool CanShowOverlay() {
            if (!Main.IsEnabled) return false;
            if (!ADOBase.isEditingLevel || ADOBase.editor == null) return false;
            if (ADOBase.controller == null || !ADOBase.controller.paused) return false;
            if (!Main.IsAngleDataLevel()) return false;
            if (IsTypingInInputField()) return false;
            return true;
        }

        private static bool IsTypingInInputField() {
            if (EventSystem.current == null) return false;
            GameObject selected = EventSystem.current.currentSelectedGameObject;
            if (selected == null) return false;
            InputField uiInput = selected.GetComponent<InputField>();
            if (uiInput != null && uiInput.isFocused) return true;
            TMP_InputField tmpInput = selected.GetComponent<TMP_InputField>();
            if (tmpInput != null && tmpInput.isFocused) return true;
            return false;
        }

        private void EnsureStyles() {
            if (_bgTexture == null) {
                _bgTexture = CreateSolidTexture(new Color(0.08f, 0.09f, 0.12f, 0.92f));
            }
            if (_borderTexture == null) {
                _borderTexture = CreateSolidTexture(new Color(1f, 1f, 1f, 0.22f));
            }
            if (_dividerTexture == null) {
                _dividerTexture = CreateSolidTexture(new Color(1f, 1f, 1f, 0.22f));
            }

            if (_titleStyle == null) {
                _titleStyle = new GUIStyle(GUI.skin.label) {
                    fontSize = 18,
                    fontStyle = FontStyle.Bold,
                    wordWrap = false,
                    alignment = TextAnchor.UpperLeft,
                    richText = false
                };
                _titleStyle.normal.textColor = Color.white;
            }

            if (_headerStyle == null) {
                _headerStyle = new GUIStyle(GUI.skin.label) {
                    fontSize = 14,
                    fontStyle = FontStyle.Bold,
                    wordWrap = false,
                    alignment = TextAnchor.UpperLeft,
                    richText = false
                };
                _headerStyle.normal.textColor = new Color(0.84f, 0.87f, 0.93f, 1f);
            }

            if (_bodyStyle == null) {
                _bodyStyle = new GUIStyle(GUI.skin.label) {
                    fontSize = 20,
                    fontStyle = FontStyle.Bold,
                    wordWrap = true,
                    alignment = TextAnchor.UpperLeft,
                    richText = true
                };
                _bodyStyle.normal.textColor = Color.white;
            }

            if (_bodyMeasureStyle == null) {
                _bodyMeasureStyle = new GUIStyle(_bodyStyle) {
                    wordWrap = false,
                    richText = false
                };
            }

            if (_errorStyle == null) {
                _errorStyle = new GUIStyle(GUI.skin.label) {
                    fontSize = 16,
                    fontStyle = FontStyle.Bold,
                    wordWrap = true,
                    alignment = TextAnchor.UpperLeft,
                    richText = false
                };
                _errorStyle.normal.textColor = new Color(1f, 1f, 0.53f, 1f);
            }

            if (_hintStyle == null) {
                _hintStyle = new GUIStyle(GUI.skin.label) {
                    fontSize = 12,
                    fontStyle = FontStyle.Normal,
                    wordWrap = false,
                    alignment = TextAnchor.UpperLeft,
                    richText = false
                };
                _hintStyle.normal.textColor = new Color(0.65f, 0.68f, 0.75f, 1f);
            }
        }

        private static Texture2D CreateSolidTexture(Color color) {
            Texture2D tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            tex.SetPixel(0, 0, color);
            tex.Apply();
            return tex;
        }

        private void EnsureSectionCache() {
            string plain = Main.ResultStr ?? "";
            string colored = Main.ColoredResultStr ?? "";
            if (ReferenceEquals(_cachedPlainRef, plain) && ReferenceEquals(_cachedColoredRef, colored)) {
                return;
            }

            _cachedPlainRef = plain;
            _cachedColoredRef = colored;

            if (string.IsNullOrEmpty(plain)) {
                _plainSections = Array.Empty<string>();
                _coloredSections = Array.Empty<string>();
                _plainLines = Array.Empty<string>();
                _coloredLines = Array.Empty<string>();
                return;
            }

            _plainSections = plain.Split(new[] { "\n\n" }, StringSplitOptions.None);
            _coloredSections = colored.Split(new[] { "\n\n" }, StringSplitOptions.None);
            _plainLines = plain.Split('\n');
            _coloredLines = colored.Split('\n');
        }

        private void ProcessPendingWheel() {
            while (_pendingWheelDelta > 0) {
                _pendingWheelDelta--;
                if (Main.IsAllInSingleGrid) {
                    _pendingWheelDelta = 0;
                    break;
                }
                Main.ScaleBaseAngle(2.0);
                Main.ExecuteFindTabub();
                EnsureSectionCache();
            }

            while (_pendingWheelDelta < 0) {
                _pendingWheelDelta++;
                string prevBaseAngle = Main.Settings.BaseAngle;
                Main.ScaleBaseAngle(0.5);
                if (Main.Settings.BaseAngle == prevBaseAngle) {
                    _pendingWheelDelta = 0;
                    break;
                }

                Main.ExecuteFindTabub();
                EnsureSectionCache();
                ComputedLayout candidate = ComputeLayout();
                if (candidate.IsOverflowing) {
                    Main.Settings.BaseAngle = prevBaseAngle;
                    Main.ExecuteFindTabub();
                    EnsureSectionCache();
                    _pendingWheelDelta = 0;
                    break;
                }
            }
        }

        private ComputedLayout ComputeLayout() {
            EnsureSectionCache();

            string titleText = Main.AnalyzedRangeStr;
            bool hasTitle = !string.IsNullOrEmpty(titleText);

            string headerText = Main.T("base_angle") + Main.Settings.BaseAngle + "°";
            if (Main.HasResultMeta) {
                headerText += "  |  " + Main.BuildSummaryText();
            }

            bool hasError = !string.IsNullOrEmpty(Main.ErrorStr);
            bool hasResult = !string.IsNullOrEmpty(Main.ResultStr);
            string hintText = Main.T("overlay_wheel_hint");

            float paddingX = 20f;
            float paddingY = 16f;
            float maxPanelWidth = Screen.width * 0.94f;
            float maxPanelHeight = Screen.height * 0.88f;
            float maxContentWidth = Mathf.Max(320f, maxPanelWidth - (paddingX * 2f));

            GUIContent titleContent = new GUIContent(titleText);
            GUIContent headerContent = new GUIContent(headerText);
            GUIContent hintContent = new GUIContent(hintText);

            _headerStyle.wordWrap = false;
            float titleWidth = hasTitle ? _titleStyle.CalcSize(titleContent).x + 8f : 0f;
            float headerWidth = _headerStyle.CalcSize(headerContent).x + 12f;
            float hintWidth = _hintStyle.CalcSize(hintContent).x + 8f;

            _headerStyle.wordWrap = headerWidth > maxContentWidth;
            float headerMeasureWidth = Mathf.Min(headerWidth, maxContentWidth);

            float titleHeight = hasTitle ? _titleStyle.CalcSize(titleContent).y : 0f;
            float headerHeight = _headerStyle.wordWrap
                ? _headerStyle.CalcHeight(headerContent, headerMeasureWidth)
                : _headerStyle.CalcSize(headerContent).y;
            float hintHeight = _hintStyle.CalcSize(hintContent).y;

            float gapAfterTitle = hasTitle ? 4f : 0f;
            float gapAfterHeader = (hasError || hasResult) ? 12f : 0f;
            float gapBeforeHint = 12f;

            float maxBodyHeight = Mathf.Max(
                80f,
                maxPanelHeight - (paddingY * 2f) - titleHeight - gapAfterTitle - headerHeight - gapAfterHeader - gapBeforeHint - hintHeight
            );

            float bodyAreaWidth = 0f;
            float bodyAreaHeight = 0f;
            bool isOverflowing = hasError;

            GUIContent errorContent = null;
            List<ColumnLayout> columns = null;
            GUIContent[] displayContents = null;
            float[] sectionHeights = null;
            float sectionGap = 14f;
            float columnGap = 28f;

            if (hasError) {
                errorContent = new GUIContent(Main.ErrorStr);
                float errNaturalW = _errorStyle.CalcSize(errorContent).x + 8f;
                bodyAreaWidth = Mathf.Min(errNaturalW, maxContentWidth);
                bodyAreaHeight = Mathf.Min(_errorStyle.CalcHeight(errorContent, bodyAreaWidth), maxBodyHeight);
            } else if (hasResult) {
                _bodyStyle.richText = Main.Settings.ColorByHand;

                bool useLineFallback = false;
                if (_plainSections.Length == 1 && _plainLines.Length > 1) {
                    GUIContent singlePlain = new GUIContent(_plainSections[0]);
                    float singleW = Mathf.Min(_bodyMeasureStyle.CalcSize(singlePlain).x + 8f, maxContentWidth);
                    GUIContent singleDisplay = new GUIContent(Main.Settings.ColorByHand ? _coloredSections[0] : _plainSections[0]);
                    float singleH = _bodyStyle.CalcHeight(singleDisplay, singleW);
                    if (singleH > maxBodyHeight) {
                        useLineFallback = true;
                    }
                }

                string[] activePlain = useLineFallback ? _plainLines : _plainSections;
                string[] activeColored = useLineFallback ? _coloredLines : _coloredSections;
                sectionGap = useLineFallback ? 0f : 14f;

                int count = activePlain.Length;
                displayContents = new GUIContent[count];
                float[] sectionWidths = new float[count];
                sectionHeights = new float[count];

                for (int s = 0; s < count; s++) {
                    string plainText = activePlain[s];
                    string displayText = (Main.Settings.ColorByHand && s < activeColored.Length) ? activeColored[s] : plainText;
                    displayContents[s] = new GUIContent(displayText);

                    float naturalW = _bodyMeasureStyle.CalcSize(new GUIContent(plainText)).x + 8f;
                    float secW = Mathf.Min(naturalW, maxContentWidth);
                    float secH = _bodyStyle.CalcHeight(displayContents[s], secW) + 2f;
                    sectionWidths[s] = secW;
                    sectionHeights[s] = secH;
                }

                columns = new List<ColumnLayout>();
                ColumnLayout currentCol = new ColumnLayout();
                for (int s = 0; s < count; s++) {
                    float secW = sectionWidths[s];
                    float secH = sectionHeights[s];
                    float neededH = currentCol.SectionIndices.Count == 0
                        ? secH
                        : currentCol.Height + sectionGap + secH;

                    if (currentCol.SectionIndices.Count > 0 && neededH > maxBodyHeight) {
                        columns.Add(currentCol);
                        currentCol = new ColumnLayout();
                        neededH = secH;
                    }

                    currentCol.SectionIndices.Add(s);
                    currentCol.Height = neededH;
                    if (secW > currentCol.Width) currentCol.Width = secW;
                }
                if (currentCol.SectionIndices.Count > 0) {
                    columns.Add(currentCol);
                }

                float totalColsW = 0f;
                float tallestColH = 0f;
                for (int c = 0; c < columns.Count; c++) {
                    if (c > 0) totalColsW += columnGap;
                    totalColsW += columns[c].Width;
                    if (columns[c].Height > tallestColH) tallestColH = columns[c].Height;
                }

                bodyAreaWidth = totalColsW;
                bodyAreaHeight = Mathf.Min(tallestColH, maxBodyHeight);
                isOverflowing = (totalColsW > maxContentWidth) || (tallestColH > maxBodyHeight);
            }

            float contentWidth = Mathf.Max(titleWidth, headerWidth, hintWidth, bodyAreaWidth);
            contentWidth = Mathf.Clamp(contentWidth, 320f, maxContentWidth);

            if (_headerStyle.wordWrap) {
                headerHeight = _headerStyle.CalcHeight(headerContent, contentWidth);
            }

            float panelWidth = contentWidth + (paddingX * 2f);
            float panelHeight = (paddingY * 2f) + titleHeight + gapAfterTitle + headerHeight + gapAfterHeader + bodyAreaHeight + gapBeforeHint + hintHeight;
            if (panelHeight > maxPanelHeight) {
                panelHeight = maxPanelHeight;
            }

            return new ComputedLayout {
                HasTitle = hasTitle,
                TitleContent = titleContent,
                TitleHeight = titleHeight,
                HeaderContent = headerContent,
                HeaderHeight = headerHeight,
                HintContent = hintContent,
                HintHeight = hintHeight,
                HasError = hasError,
                HasResult = hasResult,
                ErrorContent = errorContent,
                Columns = columns,
                DisplayContents = displayContents,
                SectionHeights = sectionHeights,
                SectionGap = sectionGap,
                ColumnGap = columnGap,
                PaddingX = paddingX,
                PaddingY = paddingY,
                GapAfterTitle = gapAfterTitle,
                GapAfterHeader = gapAfterHeader,
                GapBeforeHint = gapBeforeHint,
                ContentWidth = contentWidth,
                BodyAreaHeight = bodyAreaHeight,
                PanelWidth = panelWidth,
                PanelHeight = panelHeight,
                IsOverflowing = isOverflowing
            };
        }

        private void OnGUI() {
            if (!_isVisible) return;

            EnsureStyles();
            ProcessPendingWheel();
            ComputedLayout layout = ComputeLayout();

            GUI.depth = -1000;

            float x = (Screen.width - layout.PanelWidth) * 0.5f;
            float y = (Screen.height - layout.PanelHeight) * 0.5f;

            Rect borderRect = new Rect(x - 1f, y - 1f, layout.PanelWidth + 2f, layout.PanelHeight + 2f);
            Rect panelRect = new Rect(x, y, layout.PanelWidth, layout.PanelHeight);

            GUI.DrawTexture(borderRect, _borderTexture);
            GUI.DrawTexture(panelRect, _bgTexture);

            GUI.BeginGroup(panelRect);
            float curY = layout.PaddingY;

            if (layout.HasTitle) {
                GUI.Label(new Rect(layout.PaddingX, curY, layout.ContentWidth, layout.TitleHeight), layout.TitleContent, _titleStyle);
                curY += layout.TitleHeight + layout.GapAfterTitle;
            }

            GUI.Label(new Rect(layout.PaddingX, curY, layout.ContentWidth, layout.HeaderHeight), layout.HeaderContent, _headerStyle);
            curY += layout.HeaderHeight + layout.GapAfterHeader;

            if (layout.HasError) {
                GUI.Label(new Rect(layout.PaddingX, curY, layout.ContentWidth, layout.BodyAreaHeight), layout.ErrorContent, _errorStyle);
                curY += layout.BodyAreaHeight;
            } else if (layout.HasResult && layout.Columns != null) {
                float bodyTopY = curY;
                float colX = layout.PaddingX;
                float rightLimit = layout.PaddingX + layout.ContentWidth;

                for (int c = 0; c < layout.Columns.Count; c++) {
                    ColumnLayout col = layout.Columns[c];
                    if (colX >= rightLimit) break;

                    if (c > 0) {
                        float dividerX = colX - (layout.ColumnGap * 0.5f);
                        GUI.DrawTexture(new Rect(dividerX, bodyTopY, 1f, layout.BodyAreaHeight), _dividerTexture);
                    }

                    float drawColW = Mathf.Min(col.Width, rightLimit - colX);
                    float secY = bodyTopY;
                    for (int k = 0; k < col.SectionIndices.Count; k++) {
                        int sIdx = col.SectionIndices[k];
                        float secH = layout.SectionHeights[sIdx];
                        float availH = (bodyTopY + layout.BodyAreaHeight) - secY;
                        if (availH <= 0f) break;

                        GUI.Label(new Rect(colX, secY, drawColW, Mathf.Min(secH, availH)), layout.DisplayContents[sIdx], _bodyStyle);
                        secY += secH + layout.SectionGap;
                    }

                    colX += col.Width + layout.ColumnGap;
                }

                curY += layout.BodyAreaHeight;
            }

            curY += layout.GapBeforeHint;
            GUI.Label(new Rect(layout.PaddingX, curY, layout.ContentWidth, layout.HintHeight), layout.HintContent, _hintStyle);
            GUI.EndGroup();
        }

        private void OnDestroy() {
            if (_bgTexture != null) {
                Destroy(_bgTexture);
                _bgTexture = null;
            }
            if (_borderTexture != null) {
                Destroy(_borderTexture);
                _borderTexture = null;
            }
            if (_dividerTexture != null) {
                Destroy(_dividerTexture);
                _dividerTexture = null;
            }
        }
    }
}
