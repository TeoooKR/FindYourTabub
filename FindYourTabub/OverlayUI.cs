using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FindYourTabub {
    public class OverlayUI : MonoBehaviour {
        private sealed class CellToken {
            public bool IsSpace;
            public bool IsEmpty;
            public bool IsBracket;
            public bool IsCircled;
            public int CellIndex;
            public int PlainStart;
            public int PlainEnd;
            public GUIContent Content;
        }

        private sealed class PlacedCell {
            public float LocalX;
            public float LocalY;
            public float Width;
            public CellToken Token;
        }

        private sealed class SectionLayout {
            public readonly List<PlacedCell> Cells = new List<PlacedCell>();
            public float Width;
            public float Height;
        }

        private sealed class ColumnLayout {
            public readonly List<int> SectionIndices = new List<int>();
            public float Width;
            public float Height;
        }

        private sealed class ComputedLayout {
            public bool HasTitle;
            public GUIContent TitleContent;
            public float TitleHeight;

            public bool HasHeader;
            public GUIContent HeaderContent;
            public float HeaderHeight;

            public bool HasError;
            public bool HasResult;
            public GUIContent ErrorContent;

            public List<SectionLayout> Sections;
            public List<ColumnLayout> Columns;
            public float LineHeight;
            public float SectionGap;
            public float ColumnGap;

            public float PaddingX;
            public float PaddingY;
            public float GapAfterTitle;
            public float GapAfterHeader;

            public float ContentWidth;
            public float BodyAreaHeight;
            public float PanelWidth;
            public float PanelHeight;

            public bool IsOverflowing;
        }

        private const float CopyFlashDuration = 0.2f;

        private static readonly Color OddHandColor = new Color(1f, 0xBD / 255f, 0xBD / 255f, 1f);
        private static readonly Color EvenHandColor = new Color(0xBD / 255f, 0xDC / 255f, 1f, 1f);
        private static readonly KeyCode[] CaptureableKeys = BuildCaptureableKeys();

        public static bool IsOverlayVisible { get; private set; }
        public static bool IsReadingScroll { get; private set; }

        private bool _isVisible;
        private int _pendingWheelDelta;
        private bool _pendingToggleTriplet;
        private bool _waitKeyRelease;
        private bool _baseAngleChangedByWheel;

        private bool _isDraggingSelection;
        private int _selAnchorCell = -1;
        private int _selCurrentCell = -1;

        private bool _flashAll;
        private int _flashMinCell = -1;
        private int _flashMaxCell = -1;
        private float _flashEndTime;

        private GameObject _blockerCanvasObj;
        private RectTransform _blockerPanelRect;

        private Texture2D _bgTexture;
        private Texture2D _dividerTexture;
        private Texture2D _selectionTexture;
        private Texture2D _flashTexture;
        private GUIStyle _titleStyle;
        private GUIStyle _headerStyle;
        private GUIStyle _cellWhiteStyle;
        private GUIStyle _cellOddStyle;
        private GUIStyle _cellEvenStyle;
        private GUIStyle _cellEmptyStyle;
        private GUIStyle _cellCircledWhiteStyle;
        private GUIStyle _cellCircledOddStyle;
        private GUIStyle _cellCircledEvenStyle;
        private GUIStyle _errorStyle;

        private string _cachedPlainRef;
        private List<List<List<CellToken>>> _parsedSections = new List<List<List<CellToken>>>();
        private List<List<CellToken>> _parsedAllLines = new List<List<CellToken>>();
        private List<CellToken> _cellIndexLookup = new List<CellToken>();
        private bool _hasAnyBracket;

        private static KeyCode[] BuildCaptureableKeys() {
            List<KeyCode> list = new List<KeyCode>();
            foreach (KeyCode key in Enum.GetValues(typeof(KeyCode))) {
                if (key == KeyCode.None || key >= KeyCode.Mouse0) continue;
                if (key == KeyCode.Escape || key == KeyCode.Return || key == KeyCode.KeypadEnter) continue;
                if (key == KeyCode.LeftControl || key == KeyCode.RightControl) continue;
                if (key == KeyCode.LeftAlt || key == KeyCode.RightAlt || key == KeyCode.AltGr) continue;
                if (key == KeyCode.LeftShift || key == KeyCode.RightShift) continue;
                if (key == KeyCode.LeftCommand || key == KeyCode.RightCommand) continue;
                if (key == KeyCode.LeftWindows || key == KeyCode.RightWindows) continue;
                if (key == KeyCode.CapsLock || key == KeyCode.Numlock || key == KeyCode.ScrollLock) continue;
                if (key == KeyCode.SysReq || key == KeyCode.Print || key == KeyCode.Break || key == KeyCode.Menu) continue;
                list.Add(key);
            }
            return list.ToArray();
        }

        private void EnsureClickBlocker() {
            if (_blockerCanvasObj != null) return;

            _blockerCanvasObj = new GameObject("FindYourTabub_ClickBlocker");
            _blockerCanvasObj.transform.SetParent(transform, false);

            Canvas canvas = _blockerCanvasObj.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32000;

            _blockerCanvasObj.AddComponent<GraphicRaycaster>();

            GameObject panelObj = new GameObject("Panel");
            panelObj.transform.SetParent(_blockerCanvasObj.transform, false);

            _blockerPanelRect = panelObj.AddComponent<RectTransform>();
            _blockerPanelRect.anchorMin = new Vector2(0f, 1f);
            _blockerPanelRect.anchorMax = new Vector2(0f, 1f);
            _blockerPanelRect.pivot = new Vector2(0f, 1f);

            Image img = panelObj.AddComponent<Image>();
            img.color = Color.clear;
            img.raycastTarget = true;

            _blockerCanvasObj.SetActive(false);
        }

        private void SetClickBlockerVisible(bool visible, Rect panelRect = default) {
            if (!visible) {
                if (_blockerCanvasObj != null && _blockerCanvasObj.activeSelf) {
                    _blockerCanvasObj.SetActive(false);
                }
                return;
            }

            EnsureClickBlocker();
            if (!_blockerCanvasObj.activeSelf) {
                _blockerCanvasObj.SetActive(true);
            }
            _blockerPanelRect.anchoredPosition = new Vector2(panelRect.x, -panelRect.y);
            _blockerPanelRect.sizeDelta = new Vector2(panelRect.width, panelRect.height);
        }

        private void ClearSelection() {
            _isDraggingSelection = false;
            _selAnchorCell = -1;
            _selCurrentCell = -1;
        }

        private void ClearFlash() {
            _flashAll = false;
            _flashMinCell = -1;
            _flashMaxCell = -1;
            _flashEndTime = 0f;
        }

        private void CopySelectionOrAll(bool forceAll) {
            string plain = Main.ResultStr;
            if (string.IsNullOrEmpty(plain)) return;

            if (!forceAll && _selAnchorCell >= 0 && _selCurrentCell >= 0 && _cellIndexLookup.Count > 0) {
                int minIdx = Mathf.Clamp(Math.Min(_selAnchorCell, _selCurrentCell), 0, _cellIndexLookup.Count - 1);
                int maxIdx = Mathf.Clamp(Math.Max(_selAnchorCell, _selCurrentCell), 0, _cellIndexLookup.Count - 1);
                int startPos = _cellIndexLookup[minIdx].PlainStart;
                int endPos = _cellIndexLookup[maxIdx].PlainEnd;
                if (startPos >= 0 && endPos > startPos && endPos <= plain.Length) {
                    GUIUtility.systemCopyBuffer = plain.Substring(startPos, endPos - startPos);
                    _flashAll = false;
                    _flashMinCell = minIdx;
                    _flashMaxCell = maxIdx;
                    _flashEndTime = Time.unscaledTime + CopyFlashDuration;
                    ClearSelection();
                    return;
                }
            }

            GUIUtility.systemCopyBuffer = plain;
            _flashAll = true;
            _flashMinCell = -1;
            _flashMaxCell = -1;
            _flashEndTime = Time.unscaledTime + CopyFlashDuration;
            ClearSelection();
        }

        private void PollShortcutKeyCapture() {
            if (!Input.anyKeyDown) return;

            if (Input.GetKeyDown(KeyCode.Escape)) {
                Main.CancelShortcutKeyListening();
                return;
            }

            for (int i = 0; i < CaptureableKeys.Length; i++) {
                KeyCode key = CaptureableKeys[i];
                if (Input.GetKeyDown(key)) {
                    Main.SetShortcutKey(key);
                    _waitKeyRelease = true;
                    return;
                }
            }
        }

        private void HideOverlay() {
            if (_baseAngleChangedByWheel) {
                _baseAngleChangedByWheel = false;
                Main.SaveSettings();
            }
            _isVisible = false;
            IsOverlayVisible = false;
            _pendingWheelDelta = 0;
            _pendingToggleTriplet = false;
            ClearSelection();
            ClearFlash();
            SetClickBlockerVisible(false);
        }

        private void Update() {
            if (Main.IsListeningShortcutKey) {
                HideOverlay();
                PollShortcutKeyCapture();
                return;
            }

            if (_waitKeyRelease) {
                if (Main.Settings.ShortcutKey == KeyCode.None || !Input.GetKey(Main.Settings.ShortcutKey)) {
                    _waitKeyRelease = false;
                } else {
                    return;
                }
            }

            if (!CanShowOverlay()) {
                if (_isVisible) HideOverlay();
                return;
            }

            bool isAltHeld = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
            bool isCtrlHeld = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            bool isShiftHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);

            bool modifiersMatch =
                isCtrlHeld == Main.Settings.ShortcutCtrl &&
                isAltHeld == Main.Settings.ShortcutAlt &&
                isShiftHeld == Main.Settings.ShortcutShift;

            bool shouldShow = modifiersMatch
                && Main.Settings.ShortcutKey != KeyCode.None
                && Input.GetKey(Main.Settings.ShortcutKey);

            if (shouldShow && !_isVisible) {
                _isVisible = true;
                IsOverlayVisible = true;
                _pendingWheelDelta = 0;
                _pendingToggleTriplet = false;
                ClearSelection();
                ClearFlash();
                Main.ExecuteFindTabub();
            } else if (!shouldShow && _isVisible) {
                HideOverlay();
            }

            if (_isVisible) {
                IsReadingScroll = true;
                float scroll = Input.mouseScrollDelta.y;
                IsReadingScroll = false;

                if (scroll > 0f) {
                    _pendingWheelDelta++;
                } else if (scroll < 0f) {
                    _pendingWheelDelta--;
                }

                if (Input.GetMouseButtonDown(2)) {
                    _pendingToggleTriplet = true;
                }
            }
        }

        private static bool CanShowOverlay() {
            if (!Main.IsEnabled) return false;
            if (Main.IsListeningShortcutKey) return false;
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
                _bgTexture = CreateSolidTexture(new Color(0f, 0f, 0f, 0.80f));
            }
            if (_dividerTexture == null) {
                _dividerTexture = CreateSolidTexture(new Color(1f, 1f, 1f, 0.16f));
            }
            if (_selectionTexture == null) {
                _selectionTexture = CreateSolidTexture(new Color(0.28f, 0.56f, 0.95f, 0.40f));
            }
            if (_flashTexture == null) {
                _flashTexture = CreateSolidTexture(Color.white);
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
                _headerStyle.normal.textColor = new Color(0.82f, 0.82f, 0.82f, 1f);
            }

            if (_cellWhiteStyle == null) {
                _cellWhiteStyle = new GUIStyle(GUI.skin.label) {
                    fontSize = 20,
                    fontStyle = FontStyle.Bold,
                    wordWrap = false,
                    alignment = TextAnchor.MiddleCenter,
                    richText = false,
                    padding = new RectOffset(0, 0, 0, 0),
                    margin = new RectOffset(0, 0, 0, 0)
                };
                _cellWhiteStyle.normal.textColor = Color.white;
            }

            if (_cellOddStyle == null) {
                _cellOddStyle = new GUIStyle(_cellWhiteStyle);
                _cellOddStyle.normal.textColor = OddHandColor;
            }

            if (_cellEvenStyle == null) {
                _cellEvenStyle = new GUIStyle(_cellWhiteStyle);
                _cellEvenStyle.normal.textColor = EvenHandColor;
            }

            if (_cellEmptyStyle == null) {
                _cellEmptyStyle = new GUIStyle(_cellWhiteStyle) {
                    fontSize = 20
                };
                _cellEmptyStyle.normal.textColor = Color.white;
            }

            if (_cellCircledWhiteStyle == null) {
                _cellCircledWhiteStyle = new GUIStyle(_cellWhiteStyle) {
                    fontSize = 16
                };
                _cellCircledWhiteStyle.normal.textColor = Color.white;
            }

            if (_cellCircledOddStyle == null) {
                _cellCircledOddStyle = new GUIStyle(_cellCircledWhiteStyle);
                _cellCircledOddStyle.normal.textColor = OddHandColor;
            }

            if (_cellCircledEvenStyle == null) {
                _cellCircledEvenStyle = new GUIStyle(_cellCircledWhiteStyle);
                _cellCircledEvenStyle.normal.textColor = EvenHandColor;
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
        }

        private static Texture2D CreateSolidTexture(Color color) {
            Texture2D tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            tex.SetPixel(0, 0, color);
            tex.Apply();
            return tex;
        }

        private void EnsureSectionCache() {
            string plain = Main.ResultStr ?? "";
            if (ReferenceEquals(_cachedPlainRef, plain)) {
                return;
            }

            _cachedPlainRef = plain;
            _parsedSections = new List<List<List<CellToken>>>();
            _parsedAllLines = new List<List<CellToken>>();
            _cellIndexLookup = new List<CellToken>();
            _hasAnyBracket = false;

            if (string.IsNullOrEmpty(plain)) {
                return;
            }

            string[] rawSections = plain.Split(new[] { "\n\n" }, StringSplitOptions.None);
            int globalCellIndex = 0;
            int plainCursor = 0;

            for (int s = 0; s < rawSections.Length; s++) {
                if (s > 0) plainCursor += 2;
                string[] rawLines = rawSections[s].Split('\n');
                List<List<CellToken>> sectionLines = new List<List<CellToken>>(rawLines.Length);

                for (int l = 0; l < rawLines.Length; l++) {
                    if (l > 0) plainCursor += 1;
                    string line = rawLines[l];
                    List<CellToken> tokens = new List<CellToken>(line.Length);

                    int pos = 0;
                    while (pos < line.Length) {
                        char ch = line[pos];
                        int tokenStart = plainCursor + pos;
                        if (ch == ' ') {
                            tokens.Add(new CellToken { IsSpace = true });
                            pos++;
                        } else if (ch == '[') {
                            _hasAnyBracket = true;
                            int closeIdx = line.IndexOf(']', pos + 1);
                            string text;
                            if (closeIdx > pos) {
                                text = line.Substring(pos, closeIdx - pos + 1);
                                pos = closeIdx + 1;
                            } else {
                                text = ch.ToString();
                                pos++;
                            }
                            CellToken tok = new CellToken {
                                IsBracket = true,
                                CellIndex = globalCellIndex++,
                                PlainStart = tokenStart,
                                PlainEnd = plainCursor + pos,
                                Content = new GUIContent(text)
                            };
                            tokens.Add(tok);
                            _cellIndexLookup.Add(tok);
                        } else {
                            bool isEmpty = (ch == '\u2013' || ch == '-');
                            bool isCircled = (ch >= '\u2469' && ch <= '\u2473');
                            pos++;
                            CellToken tok = new CellToken {
                                IsEmpty = isEmpty,
                                IsCircled = isCircled,
                                CellIndex = globalCellIndex++,
                                PlainStart = tokenStart,
                                PlainEnd = plainCursor + pos,
                                Content = new GUIContent(ch.ToString())
                            };
                            tokens.Add(tok);
                            _cellIndexLookup.Add(tok);
                        }
                    }

                    plainCursor += line.Length;
                    sectionLines.Add(tokens);
                    _parsedAllLines.Add(tokens);
                }

                _parsedSections.Add(sectionLines);
            }
        }

        private void ProcessPendingWheel() {
            if (Main.HitCount <= 1) {
                _pendingWheelDelta = 0;
                return;
            }

            while (_pendingWheelDelta > 0) {
                _pendingWheelDelta--;
                if (Main.IsAllInSingleGrid) {
                    _pendingWheelDelta = 0;
                    break;
                }
                string prevBaseAngle = Main.Settings.BaseAngle;
                ClearSelection();
                ClearFlash();
                Main.ScaleBaseAngle(2.0);
                if (Main.Settings.BaseAngle != prevBaseAngle) {
                    _baseAngleChangedByWheel = true;
                }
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
                _baseAngleChangedByWheel = true;
                ClearSelection();
                ClearFlash();
            }
        }

        private void ProcessPendingTripletToggle() {
            _pendingToggleTriplet = false;
            if (Main.HitCount <= 1) return;

            string prevBaseAngle = Main.Settings.BaseAngle;
            bool shrinks = Main.ToggleTripletBaseAngle();
            if (Main.Settings.BaseAngle == prevBaseAngle) return;

            Main.ExecuteFindTabub();
            EnsureSectionCache();
            if (shrinks) {
                ComputedLayout candidate = ComputeLayout();
                if (candidate.IsOverflowing) {
                    Main.Settings.BaseAngle = prevBaseAngle;
                    Main.ExecuteFindTabub();
                    EnsureSectionCache();
                    return;
                }
            }

            _baseAngleChangedByWheel = true;
            ClearSelection();
            ClearFlash();
        }

        private SectionLayout BuildSectionLayout(List<List<CellToken>> lines, float cellW, float spaceW, float lineH, float maxContentWidth, bool useUniformWidth) {
            SectionLayout layout = new SectionLayout();
            float curY = 0f;
            float maxX = 0f;

            for (int l = 0; l < lines.Count; l++) {
                List<CellToken> tokens = lines[l];
                float curX = 0f;

                for (int t = 0; t < tokens.Count; t++) {
                    CellToken tok = tokens[t];
                    if (tok.IsSpace) {
                        if (curX > 0f) {
                            curX += spaceW;
                        }
                        continue;
                    }

                    float tokW;
                    if (useUniformWidth) {
                        tokW = cellW;
                    } else if (tok.IsEmpty) {
                        tokW = _cellEmptyStyle.CalcSize(tok.Content).x;
                    } else if (tok.IsCircled) {
                        tokW = _cellCircledWhiteStyle.CalcSize(tok.Content).x;
                    } else {
                        tokW = _cellWhiteStyle.CalcSize(tok.Content).x;
                    }

                    if (curX > 0f && curX + tokW > maxContentWidth) {
                        curY += lineH;
                        curX = 0f;
                    }

                    layout.Cells.Add(new PlacedCell {
                        LocalX = curX,
                        LocalY = curY,
                        Width = tokW,
                        Token = tok
                    });

                    curX += tokW;
                    if (curX > maxX) maxX = curX;
                }

                curY += lineH;
            }

            layout.Width = maxX;
            layout.Height = curY;
            return layout;
        }

        private ComputedLayout ComputeLayout() {
            EnsureSectionCache();

            bool isSingleHit = Main.HitCount <= 1;

            string titleText = Main.AnalyzedRangeStr;
            bool hasTitle = !string.IsNullOrEmpty(titleText);

            string headerText;
            if (isSingleHit) {
                headerText = Main.HasResultMeta ? Main.BuildSummaryText() : "";
            } else {
                string speedState = Main.Settings.ApplySpeed ? "ON" : "OFF";
                headerText = Main.T("base_angle") + Main.Settings.BaseAngle + "° / " + Main.T("apply_speed") + ": " + speedState;
                if (Main.HasResultMeta) {
                    headerText += "\n" + Main.BuildSummaryText();
                }
            }
            bool hasHeader = !string.IsNullOrEmpty(headerText);

            bool hasError = !string.IsNullOrEmpty(Main.ErrorStr);
            bool hasResult = !string.IsNullOrEmpty(Main.ResultStr);

            float paddingX = 20f;
            float paddingY = 16f;
            float maxPanelWidth = Screen.width * 0.94f;
            float maxPanelHeight = Screen.height * 0.88f;
            float maxContentWidth = Mathf.Max(320f, maxPanelWidth - (paddingX * 2f));

            GUIContent titleContent = new GUIContent(titleText);
            GUIContent headerContent = new GUIContent(headerText);

            _headerStyle.wordWrap = false;
            float titleWidth = hasTitle ? _titleStyle.CalcSize(titleContent).x + 8f : 0f;
            float headerWidth = hasHeader ? _headerStyle.CalcSize(headerContent).x + 12f : 0f;

            _headerStyle.wordWrap = hasHeader && headerWidth > maxContentWidth;
            float headerMeasureWidth = Mathf.Min(headerWidth, maxContentWidth);

            float titleHeight = hasTitle ? _titleStyle.CalcSize(titleContent).y : 0f;
            float headerHeight = !hasHeader
                ? 0f
                : (_headerStyle.wordWrap
                    ? _headerStyle.CalcHeight(headerContent, headerMeasureWidth)
                    : _headerStyle.CalcSize(headerContent).y);

            float gapAfterTitle = (hasTitle && (hasHeader || hasError || hasResult)) ? (hasHeader ? 4f : 10f) : 0f;
            float gapAfterHeader = (hasHeader && (hasError || hasResult)) ? 12f : 0f;

            float maxBodyHeight = Mathf.Max(
                80f,
                maxPanelHeight - (paddingY * 2f) - titleHeight - gapAfterTitle - headerHeight - gapAfterHeader
            );

            float bodyAreaWidth = 0f;
            float bodyAreaHeight = 0f;
            bool isOverflowing = hasError;

            GUIContent errorContent = null;
            List<SectionLayout> builtSections = null;
            List<ColumnLayout> columns = null;
            float lineHeight = 24f;
            float sectionGap = 10f;
            float columnGap = 20f;

            if (hasError) {
                errorContent = new GUIContent(Main.ErrorStr);
                float errNaturalW = _errorStyle.CalcSize(errorContent).x + 8f;
                bodyAreaWidth = Mathf.Min(errNaturalW, maxContentWidth);
                bodyAreaHeight = Mathf.Min(_errorStyle.CalcHeight(errorContent, bodyAreaWidth), maxBodyHeight);
            } else if (hasResult && _parsedSections.Count > 0) {
                Vector2 digitSize = _cellWhiteStyle.CalcSize(new GUIContent("0"));

                bool useUniformWidth = !_hasAnyBracket;
                float cellW = digitSize.x;
                float spaceW = Mathf.Max(6f, cellW * 0.5f);
                lineHeight = digitSize.y;

                bool useLineFallback = false;
                if (_parsedSections.Count == 1 && _parsedAllLines.Count > 1) {
                    SectionLayout probe = BuildSectionLayout(_parsedSections[0], cellW, spaceW, lineHeight, maxContentWidth, useUniformWidth);
                    if (probe.Height > maxBodyHeight) {
                        useLineFallback = true;
                    }
                }

                sectionGap = useLineFallback ? 0f : 10f;
                builtSections = new List<SectionLayout>();

                if (useLineFallback) {
                    for (int l = 0; l < _parsedAllLines.Count; l++) {
                        List<List<CellToken>> singleLine = new List<List<CellToken>>(1) { _parsedAllLines[l] };
                        builtSections.Add(BuildSectionLayout(singleLine, cellW, spaceW, lineHeight, maxContentWidth, useUniformWidth));
                    }
                } else {
                    for (int s = 0; s < _parsedSections.Count; s++) {
                        builtSections.Add(BuildSectionLayout(_parsedSections[s], cellW, spaceW, lineHeight, maxContentWidth, useUniformWidth));
                    }
                }

                columns = new List<ColumnLayout>();
                ColumnLayout currentCol = new ColumnLayout();
                for (int s = 0; s < builtSections.Count; s++) {
                    SectionLayout sec = builtSections[s];
                    float neededH = currentCol.SectionIndices.Count == 0
                        ? sec.Height
                        : currentCol.Height + sectionGap + sec.Height;

                    if (currentCol.SectionIndices.Count > 0 && neededH > maxBodyHeight) {
                        columns.Add(currentCol);
                        currentCol = new ColumnLayout();
                        neededH = sec.Height;
                    }

                    currentCol.SectionIndices.Add(s);
                    currentCol.Height = neededH;
                    if (sec.Width > currentCol.Width) currentCol.Width = sec.Width;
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

            float contentWidth = Mathf.Max(titleWidth, headerWidth, bodyAreaWidth);
            contentWidth = Mathf.Clamp(contentWidth, 240f, maxContentWidth);

            if (hasHeader && _headerStyle.wordWrap) {
                headerHeight = _headerStyle.CalcHeight(headerContent, contentWidth);
            }

            float panelWidth = contentWidth + (paddingX * 2f);
            float panelHeight = (paddingY * 2f) + titleHeight + gapAfterTitle + headerHeight + gapAfterHeader + bodyAreaHeight;
            if (panelHeight > maxPanelHeight) {
                panelHeight = maxPanelHeight;
            }

            return new ComputedLayout {
                HasTitle = hasTitle,
                TitleContent = titleContent,
                TitleHeight = titleHeight,
                HasHeader = hasHeader,
                HeaderContent = headerContent,
                HeaderHeight = headerHeight,
                HasError = hasError,
                HasResult = hasResult,
                ErrorContent = errorContent,
                Sections = builtSections,
                Columns = columns,
                LineHeight = lineHeight,
                SectionGap = sectionGap,
                ColumnGap = columnGap,
                PaddingX = paddingX,
                PaddingY = paddingY,
                GapAfterTitle = gapAfterTitle,
                GapAfterHeader = gapAfterHeader,
                ContentWidth = contentWidth,
                BodyAreaHeight = bodyAreaHeight,
                PanelWidth = panelWidth,
                PanelHeight = panelHeight,
                IsOverflowing = isOverflowing
            };
        }

        private static Rect ComputePanelRect(ComputedLayout layout) {
            float edgeMargin = 24f;
            int align = Mathf.Clamp(Main.Settings.OverlayAlignment, 0, 8);
            int colAlign = align % 3;
            int rowAlign = align / 3;

            float x;
            if (colAlign == 0) {
                x = edgeMargin;
            } else if (colAlign == 2) {
                x = Screen.width - layout.PanelWidth - edgeMargin;
            } else {
                x = (Screen.width - layout.PanelWidth) * 0.5f;
            }

            float y;
            if (rowAlign == 0) {
                y = edgeMargin;
            } else if (rowAlign == 2) {
                y = Screen.height - layout.PanelHeight - edgeMargin;
            } else {
                y = (Screen.height - layout.PanelHeight) * 0.5f;
            }

            x = Mathf.Clamp(x, 0f, Mathf.Max(0f, Screen.width - layout.PanelWidth));
            y = Mathf.Clamp(y, 0f, Mathf.Max(0f, Screen.height - layout.PanelHeight));

            return new Rect(x, y, layout.PanelWidth, layout.PanelHeight);
        }

        private static float GetBodyTopY(ComputedLayout layout) {
            float y = layout.PaddingY;
            if (layout.HasTitle) y += layout.TitleHeight + layout.GapAfterTitle;
            if (layout.HasHeader) y += layout.HeaderHeight + layout.GapAfterHeader;
            return y;
        }

        private static int FindCellAtLocalPoint(Vector2 localPos, ComputedLayout layout) {
            if (!layout.HasResult || layout.Columns == null || layout.Sections == null || layout.Columns.Count == 0) {
                return -1;
            }

            float bodyTopY = GetBodyTopY(layout);
            float bodyBottomY = bodyTopY + layout.BodyAreaHeight;
            float rightLimit = layout.PaddingX + layout.ContentWidth;

            int bestCol = -1;
            float bestColDist = float.MaxValue;
            float bestColX = layout.PaddingX;

            float colX = layout.PaddingX;
            for (int c = 0; c < layout.Columns.Count; c++) {
                ColumnLayout col = layout.Columns[c];
                if (colX >= rightLimit) break;

                float colLeft = colX;
                float colRight = Mathf.Min(colX + col.Width, rightLimit);
                float dist;
                if (localPos.x < colLeft) dist = colLeft - localPos.x;
                else if (localPos.x > colRight) dist = localPos.x - colRight;
                else dist = 0f;

                if (dist < bestColDist) {
                    bestColDist = dist;
                    bestCol = c;
                    bestColX = colX;
                }

                colX += col.Width + layout.ColumnGap;
            }

            if (bestCol < 0) return -1;

            ColumnLayout targetCol = layout.Columns[bestCol];
            int bestCellIdx = -1;
            float bestRowDist = float.MaxValue;
            float bestXDist = float.MaxValue;

            float secY = bodyTopY;
            for (int k = 0; k < targetCol.SectionIndices.Count; k++) {
                SectionLayout sec = layout.Sections[targetCol.SectionIndices[k]];
                for (int p = 0; p < sec.Cells.Count; p++) {
                    PlacedCell cell = sec.Cells[p];
                    float drawX = bestColX + cell.LocalX;
                    float drawY = secY + cell.LocalY;
                    if (drawX + cell.Width > rightLimit + 1f || drawY + layout.LineHeight > bodyBottomY + 1f) continue;

                    float rowCenterY = drawY + (layout.LineHeight * 0.5f);
                    float cellCenterX = drawX + (cell.Width * 0.5f);
                    float rowDist = Mathf.Abs(localPos.y - rowCenterY);
                    float xDist = Mathf.Abs(localPos.x - cellCenterX);

                    if (rowDist < bestRowDist - 0.5f || (Mathf.Abs(rowDist - bestRowDist) <= 0.5f && xDist < bestXDist)) {
                        bestRowDist = rowDist;
                        bestXDist = xDist;
                        bestCellIdx = cell.Token.CellIndex;
                    }
                }
                secY += sec.Height + layout.SectionGap;
            }

            return bestCellIdx;
        }

        private void HandleMouseSelection(ComputedLayout layout, Rect panelRect) {
            Event evt = Event.current;
            if (evt == null) return;

            if (evt.button == 2 && panelRect.Contains(evt.mousePosition)) {
                evt.Use();
                return;
            }

            if (evt.type == EventType.MouseDown && evt.button == 1 && panelRect.Contains(evt.mousePosition)) {
                ClearSelection();
                CopySelectionOrAll(forceAll: true);
                evt.Use();
                return;
            }

            if (evt.type == EventType.MouseDown && evt.button == 0) {
                if (panelRect.Contains(evt.mousePosition)) {
                    Vector2 localPos = evt.mousePosition - panelRect.position;
                    float bodyTopY = GetBodyTopY(layout);
                    if (localPos.y >= bodyTopY - 4f && localPos.y <= bodyTopY + layout.BodyAreaHeight + 4f) {
                        int hitIdx = FindCellAtLocalPoint(localPos, layout);
                        if (hitIdx >= 0) {
                            ClearFlash();
                            _isDraggingSelection = true;
                            _selAnchorCell = hitIdx;
                            _selCurrentCell = hitIdx;
                            evt.Use();
                            return;
                        }
                    }
                    ClearSelection();
                    evt.Use();
                } else {
                    ClearSelection();
                }
                return;
            }

            if (evt.type == EventType.MouseDrag && evt.button == 0 && _isDraggingSelection) {
                Vector2 localPos = evt.mousePosition - panelRect.position;
                int hitIdx = FindCellAtLocalPoint(localPos, layout);
                if (hitIdx >= 0) {
                    _selCurrentCell = hitIdx;
                }
                evt.Use();
                return;
            }

            if (evt.type == EventType.MouseUp && evt.button == 0 && _isDraggingSelection) {
                _isDraggingSelection = false;
                CopySelectionOrAll(forceAll: false);
                evt.Use();
            }
        }

        private void OnGUI() {
            if (!_isVisible) return;

            EnsureStyles();
            if (_pendingWheelDelta != 0) {
                ProcessPendingWheel();
            }
            if (_pendingToggleTriplet) {
                ProcessPendingTripletToggle();
            }

            EventType evtType = Event.current.type;
            bool isMouseEvt = evtType == EventType.MouseDown || evtType == EventType.MouseDrag || evtType == EventType.MouseUp;
            if (evtType != EventType.Repaint && !isMouseEvt) return;

            ComputedLayout layout = ComputeLayout();
            Rect panelRect = ComputePanelRect(layout);

            if (isMouseEvt) {
                HandleMouseSelection(layout, panelRect);
                return;
            }

            SetClickBlockerVisible(true, panelRect);
            GUI.depth = -1000;

            GUI.DrawTexture(panelRect, _bgTexture);

            GUI.BeginGroup(panelRect);
            float curY = layout.PaddingY;

            if (layout.HasTitle) {
                GUI.Label(new Rect(layout.PaddingX, curY, layout.ContentWidth, layout.TitleHeight), layout.TitleContent, _titleStyle);
                curY += layout.TitleHeight + layout.GapAfterTitle;
            }

            if (layout.HasHeader) {
                GUI.Label(new Rect(layout.PaddingX, curY, layout.ContentWidth, layout.HeaderHeight), layout.HeaderContent, _headerStyle);
                curY += layout.HeaderHeight + layout.GapAfterHeader;
            }

            if (layout.HasError) {
                GUI.Label(new Rect(layout.PaddingX, curY, layout.ContentWidth, layout.BodyAreaHeight), layout.ErrorContent, _errorStyle);
            } else if (layout.HasResult && layout.Columns != null && layout.Sections != null) {
                float bodyTopY = curY;
                float bodyBottomY = bodyTopY + layout.BodyAreaHeight;
                float colX = layout.PaddingX;
                float rightLimit = layout.PaddingX + layout.ContentWidth;
                bool colorByHand = Main.Settings.ColorByHand;

                bool hasSelection = _selAnchorCell >= 0 && _selCurrentCell >= 0;
                int selMin = hasSelection ? Math.Min(_selAnchorCell, _selCurrentCell) : -1;
                int selMax = hasSelection ? Math.Max(_selAnchorCell, _selCurrentCell) : -1;

                float flashAlpha = 0f;
                if (Time.unscaledTime < _flashEndTime) {
                    flashAlpha = 0.50f * Mathf.Clamp01((_flashEndTime - Time.unscaledTime) / CopyFlashDuration);
                }

                for (int c = 0; c < layout.Columns.Count; c++) {
                    ColumnLayout col = layout.Columns[c];
                    if (colX >= rightLimit) break;

                    if (c > 0) {
                        float dividerX = colX - (layout.ColumnGap * 0.5f);
                        GUI.DrawTexture(new Rect(dividerX, bodyTopY, 1f, layout.BodyAreaHeight), _dividerTexture);
                    }

                    float secY = bodyTopY;
                    for (int k = 0; k < col.SectionIndices.Count; k++) {
                        SectionLayout sec = layout.Sections[col.SectionIndices[k]];
                        for (int p = 0; p < sec.Cells.Count; p++) {
                            PlacedCell cell = sec.Cells[p];
                            float drawX = colX + cell.LocalX;
                            float drawY = secY + cell.LocalY;
                            if (drawX + cell.Width > rightLimit + 1f || drawY + layout.LineHeight > bodyBottomY + 1f) continue;

                            int cellIdx = cell.Token.CellIndex;
                            if (hasSelection && cellIdx >= selMin && cellIdx <= selMax) {
                                GUI.DrawTexture(new Rect(drawX, drawY, cell.Width, layout.LineHeight), _selectionTexture);
                            } else if (flashAlpha > 0f && (_flashAll || (cellIdx >= _flashMinCell && cellIdx <= _flashMaxCell))) {
                                Color prevColor = GUI.color;
                                GUI.color = new Color(1f, 1f, 1f, flashAlpha);
                                GUI.DrawTexture(new Rect(drawX, drawY, cell.Width, layout.LineHeight), _flashTexture);
                                GUI.color = prevColor;
                            }

                            GUIStyle cellStyle;
                            if (cell.Token.IsEmpty) {
                                cellStyle = _cellEmptyStyle;
                            } else if (cell.Token.IsCircled) {
                                if (!colorByHand) {
                                    cellStyle = _cellCircledWhiteStyle;
                                } else {
                                    cellStyle = (cellIdx % 2 == 0) ? _cellCircledOddStyle : _cellCircledEvenStyle;
                                }
                            } else if (!colorByHand) {
                                cellStyle = _cellWhiteStyle;
                            } else {
                                cellStyle = (cellIdx % 2 == 0) ? _cellOddStyle : _cellEvenStyle;
                            }

                            GUI.Label(new Rect(drawX, drawY, cell.Width, layout.LineHeight), cell.Token.Content, cellStyle);
                        }
                        secY += sec.Height + layout.SectionGap;
                    }

                    colX += col.Width + layout.ColumnGap;
                }
            }
            GUI.EndGroup();
        }

        private void OnDestroy() {
            if (_baseAngleChangedByWheel) {
                _baseAngleChangedByWheel = false;
                Main.SaveSettings();
            }
            IsOverlayVisible = false;
            IsReadingScroll = false;

            if (_blockerCanvasObj != null) {
                Destroy(_blockerCanvasObj);
                _blockerCanvasObj = null;
                _blockerPanelRect = null;
            }
            if (_bgTexture != null) {
                Destroy(_bgTexture);
                _bgTexture = null;
            }
            if (_dividerTexture != null) {
                Destroy(_dividerTexture);
                _dividerTexture = null;
            }
            if (_selectionTexture != null) {
                Destroy(_selectionTexture);
                _selectionTexture = null;
            }
            if (_flashTexture != null) {
                Destroy(_flashTexture);
                _flashTexture = null;
            }
        }
    }
}
