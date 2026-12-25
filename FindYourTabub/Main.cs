using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using ADOFAI;
using HarmonyLib;
using Newtonsoft.Json;
using UnityEngine;
using UnityModManagerNet;

namespace FindYourTabub {
    public static class Main {
        public static UnityModManager.ModEntry.ModLogger Logger;
        public static Settings Settings;
        public static bool IsEnabled;

        private const string BaseAngleControlName = "FindYourTabub_BaseAngle";
        private const string SpacingIntervalControlName = "FindYourTabub_SpacingInterval";
        private const string LineBreakIntervalControlName = "FindYourTabub_LineBreakInterval";
        private const string BlankLineIntervalControlName = "FindYourTabub_BlankLineInterval";
        private const string OddHandColor = "#FFBDBD";
        private const string EvenHandColor = "#BDDCFF";
        private const int MaxGridCells = 500000;

        private static Harmony _harmony;
        private static string _language = "ko";
        private static Dictionary<string, Dictionary<string, string>> _translations;

        private static string _lastFocusedControl = "";
        private static string _resultStr = "";
        private static string _coloredResultStr = "";
        private static string _errorStr = "";
        private static string _analyzedRangeStr = "";
        private static bool _copiedFeedback;

        private static bool _hasResultMeta;
        private static bool _showSpeedInSummary;
        private static bool _isAllInSingleGrid;
        private static string _gridBpmStr = "";
        private static string _gridKpsStr = "";
        private static int _maxOddCount;
        private static int _maxEvenCount;

        private static GUIStyle _resultTextAreaStyle;
        private static GUIStyle _resultTransparentTextAreaStyle;
        private static GUIStyle _resultColorOverlayStyle;
        private static GameObject _overlayObject;

        public static string ResultStr => _resultStr;
        public static string ColoredResultStr => _coloredResultStr;
        public static string ErrorStr => _errorStr;
        public static string AnalyzedRangeStr => _analyzedRangeStr;
        public static bool HasResultMeta => _hasResultMeta;
        public static bool IsAllInSingleGrid => _isAllInSingleGrid;

        public static void Setup(UnityModManager.ModEntry modEntry) {
            Logger = modEntry.Logger;
            Settings = UnityModManager.ModSettings.Load<Settings>(modEntry);
            LoadTranslations(modEntry.Path);

            _language = Settings.Language;
            ValidateAllInputs();

            modEntry.OnToggle = OnToggle;
            modEntry.OnGUI = OnGUI;
            modEntry.OnSaveGUI = OnSaveGUI;
        }

        private static bool OnToggle(UnityModManager.ModEntry modEntry, bool value) {
            IsEnabled = value;
            if (value) {
                _harmony = new Harmony(modEntry.Info.Id);
                _harmony.PatchAll(Assembly.GetExecutingAssembly());
                if (_overlayObject == null) {
                    _overlayObject = new GameObject("FindYourTabub_Overlay");
                    _overlayObject.AddComponent<OverlayUI>();
                    UnityEngine.Object.DontDestroyOnLoad(_overlayObject);
                }
            } else {
                _harmony?.UnpatchAll(modEntry.Info.Id);
                if (_overlayObject != null) {
                    UnityEngine.Object.Destroy(_overlayObject);
                    _overlayObject = null;
                }
            }
            return true;
        }

        private static void LoadTranslations(string modPath) {
            try {
                string path = Path.Combine(modPath, "translations.json");
                if (File.Exists(path)) {
                    string json = File.ReadAllText(path);
                    _translations = JsonConvert.DeserializeObject<Dictionary<string, Dictionary<string, string>>>(json);
                }
            } catch (Exception e) {
                Logger.Log(e.Message);
            }
            if (_translations == null)
                _translations = new Dictionary<string, Dictionary<string, string>>();
        }

        public static string T(string key) {
            if (_translations.TryGetValue(key, out var entry)) {
                if (entry.TryGetValue(_language, out string val) && !string.IsNullOrEmpty(val))
                    return val;
                if (entry.TryGetValue("en", out string enVal) && !string.IsNullOrEmpty(enVal))
                    return enVal;
                if (entry.TryGetValue("ko", out string koVal) && !string.IsNullOrEmpty(koVal))
                    return koVal;
            }
            return key;
        }

        public static bool IsAngleDataLevel() {
            if (!ADOBase.isEditingLevel) return false;
            var levelData = ADOBase.editor.levelData;
            if (!string.IsNullOrEmpty(levelData.pathData) && (levelData.angleData == null || levelData.angleData.Count == 0))
                return false;
            return true;
        }

        public static double GetFloorRelativeAngle(int floorID) {
            var editor = ADOBase.editor;
            if (editor == null || floorID < 0 || floorID >= editor.floors.Count - 1) return 0;
            var floor = editor.floors[floorID];
            return floor.angleLength * Mathf.Rad2Deg;
        }

        public static void UpdateTileRange(int startTile, int endTile) {
            if (Settings == null) return;
            Settings.StartTile = startTile.ToString(CultureInfo.InvariantCulture);
            Settings.EndTile = endTile.ToString(CultureInfo.InvariantCulture);
        }

        private static double ValidateBaseAngle() {
            if (string.IsNullOrWhiteSpace(Settings.BaseAngle)
                || !double.TryParse(Settings.BaseAngle, NumberStyles.Float, CultureInfo.InvariantCulture, out double val)
                || double.IsNaN(val) || double.IsInfinity(val) || val <= 0.0) {
                Settings.BaseAngle = "90";
                return 90.0;
            }
            return val;
        }

        public static void ScaleBaseAngle(double factor) {
            double current = ValidateBaseAngle();
            double next = current * factor;
            if (double.IsNaN(next) || double.IsInfinity(next) || next <= 0.0) {
                next = current;
            }
            Settings.BaseAngle = next.ToString("G15", CultureInfo.InvariantCulture);
        }

        private static int ValidateNonNegativeInt(ref string field, int defaultValue) {
            if (string.IsNullOrWhiteSpace(field)
                || !int.TryParse(field, NumberStyles.Integer, CultureInfo.InvariantCulture, out int val)
                || val < 0) {
                field = defaultValue.ToString(CultureInfo.InvariantCulture);
                return defaultValue;
            }
            field = val.ToString(CultureInfo.InvariantCulture);
            return val;
        }

        private static int ValidateSpacingInterval() => ValidateNonNegativeInt(ref Settings.SpacingInterval, 4);
        private static int ValidateLineBreakInterval() => ValidateNonNegativeInt(ref Settings.LineBreakInterval, 4);
        private static int ValidateBlankLineInterval() => ValidateNonNegativeInt(ref Settings.BlankLineInterval, 4);

        private static void ValidateAllInputs() {
            ValidateBaseAngle();
            ValidateSpacingInterval();
            ValidateLineBreakInterval();
            ValidateBlankLineInterval();
        }

        private static void ValidateControlByName(string controlName) {
            if (controlName == BaseAngleControlName) {
                ValidateBaseAngle();
            } else if (controlName == SpacingIntervalControlName) {
                ValidateSpacingInterval();
            } else if (controlName == LineBreakIntervalControlName) {
                ValidateLineBreakInterval();
            } else if (controlName == BlankLineIntervalControlName) {
                ValidateBlankLineInterval();
            }
        }

        private static bool IsValidatedControl(string controlName) {
            return controlName == BaseAngleControlName
                || controlName == SpacingIntervalControlName
                || controlName == LineBreakIntervalControlName
                || controlName == BlankLineIntervalControlName;
        }

        private static void HandleFocusAndEnterValidation() {
            Event currentEvent = Event.current;
            if (currentEvent == null) return;

            string currentFocused = GUI.GetNameOfFocusedControl();

            if (currentEvent.type == EventType.KeyDown
                && (currentEvent.keyCode == KeyCode.Return || currentEvent.keyCode == KeyCode.KeypadEnter)) {
                if (IsValidatedControl(currentFocused)) {
                    ValidateControlByName(currentFocused);
                    GUI.FocusControl(null);
                    _lastFocusedControl = "";
                }
            } else if (currentEvent.type == EventType.Repaint || currentEvent.type == EventType.MouseDown) {
                if (_lastFocusedControl != currentFocused) {
                    ValidateControlByName(_lastFocusedControl);
                    _lastFocusedControl = currentFocused;
                }
            }
        }

        private static void EnsureResultStyles() {
            if (_resultTextAreaStyle == null) {
                _resultTextAreaStyle = new GUIStyle(GUI.skin.textArea) {
                    wordWrap = true,
                    alignment = TextAnchor.UpperLeft,
                    richText = false,
                    fontSize = 18,
                    fontStyle = FontStyle.Bold,
                    padding = new RectOffset(8, 8, 6, 6)
                };
            }

            if (_resultTransparentTextAreaStyle == null) {
                _resultTransparentTextAreaStyle = new GUIStyle(_resultTextAreaStyle);
                _resultTransparentTextAreaStyle.normal.textColor = Color.clear;
                _resultTransparentTextAreaStyle.hover.textColor = Color.clear;
                _resultTransparentTextAreaStyle.active.textColor = Color.clear;
                _resultTransparentTextAreaStyle.focused.textColor = Color.clear;
                _resultTransparentTextAreaStyle.onNormal.textColor = Color.clear;
                _resultTransparentTextAreaStyle.onHover.textColor = Color.clear;
                _resultTransparentTextAreaStyle.onActive.textColor = Color.clear;
                _resultTransparentTextAreaStyle.onFocused.textColor = Color.clear;
            }

            if (_resultColorOverlayStyle == null) {
                _resultColorOverlayStyle = new GUIStyle(_resultTextAreaStyle) {
                    richText = true
                };
                ClearStyleBackground(_resultColorOverlayStyle.normal);
                ClearStyleBackground(_resultColorOverlayStyle.hover);
                ClearStyleBackground(_resultColorOverlayStyle.active);
                ClearStyleBackground(_resultColorOverlayStyle.focused);
                ClearStyleBackground(_resultColorOverlayStyle.onNormal);
                ClearStyleBackground(_resultColorOverlayStyle.onHover);
                ClearStyleBackground(_resultColorOverlayStyle.onActive);
                ClearStyleBackground(_resultColorOverlayStyle.onFocused);
                _resultColorOverlayStyle.normal.textColor = Color.white;
                _resultColorOverlayStyle.hover.textColor = Color.white;
                _resultColorOverlayStyle.active.textColor = Color.white;
                _resultColorOverlayStyle.focused.textColor = Color.white;
            }
        }

        private static void ClearStyleBackground(GUIStyleState state) {
            state.background = null;
        }

        public static string BuildSummaryText() {
            int totalKeys = _maxOddCount + _maxEvenCount;
            if (_showSpeedInSummary) {
                return string.Format(T("summary_speed_and_keys"), _gridBpmStr, _gridKpsStr, totalKeys, _maxOddCount, _maxEvenCount);
            }
            return string.Format(T("summary_keys_only"), totalKeys, _maxOddCount, _maxEvenCount);
        }

        private static void OnGUI(UnityModManager.ModEntry modEntry) {
            HandleFocusAndEnterValidation();

            GUILayout.BeginHorizontal();
            GUILayout.Label("Language / 언어 설정:", GUILayout.ExpandWidth(false));
            GUILayout.Space(10f);
            string[] langNames = { "한국어", "English", "中文" };
            string[] langCodes = { "ko", "en", "zh" };
            int langIdx = Array.IndexOf(langCodes, _language);
            if (langIdx < 0) langIdx = 0;
            int nextLangIdx = GUILayout.Toolbar(langIdx, langNames, GUILayout.Width(300f));
            if (langIdx != nextLangIdx) {
                _language = langCodes[nextLangIdx];
                Settings.Language = _language;
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            bool isAngleData = IsAngleDataLevel();
            if (ADOBase.isEditingLevel && !isAngleData) {
                GUILayout.Label("<color=#ffff88>" + T("pathdata_not_supported") + "</color>");
            }
            GUI.enabled = !ADOBase.isEditingLevel || isAngleData;

            GUILayout.Space(8);

            GUILayout.BeginHorizontal();
            GUILayout.Label(T("tile_range"), GUILayout.ExpandWidth(false));
            Settings.StartTile = GUILayout.TextField(Settings.StartTile, GUILayout.Width(50));
            GUILayout.Label(" ~ ", GUILayout.ExpandWidth(false));
            Settings.EndTile = GUILayout.TextField(Settings.EndTile, GUILayout.Width(50));
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label(T("base_angle"), GUILayout.ExpandWidth(false));
            GUI.SetNextControlName(BaseAngleControlName);
            Settings.BaseAngle = GUILayout.TextField(Settings.BaseAngle, GUILayout.Width(80));
            if (GUILayout.Button("▲", GUILayout.Width(28))) {
                GUI.FocusControl(null);
                _lastFocusedControl = "";
                ScaleBaseAngle(2.0);
            }
            if (GUILayout.Button("▼", GUILayout.Width(28))) {
                GUI.FocusControl(null);
                _lastFocusedControl = "";
                ScaleBaseAngle(0.5);
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label(T("spacing_interval"), GUILayout.ExpandWidth(false));
            GUI.SetNextControlName(SpacingIntervalControlName);
            Settings.SpacingInterval = GUILayout.TextField(Settings.SpacingInterval, GUILayout.Width(50));
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label(T("line_break_interval"), GUILayout.ExpandWidth(false));
            GUI.SetNextControlName(LineBreakIntervalControlName);
            Settings.LineBreakInterval = GUILayout.TextField(Settings.LineBreakInterval, GUILayout.Width(50));
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label(T("blank_line_interval"), GUILayout.ExpandWidth(false));
            GUI.SetNextControlName(BlankLineIntervalControlName);
            Settings.BlankLineInterval = GUILayout.TextField(Settings.BlankLineInterval, GUILayout.Width(50));
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            Settings.ApplySpeed = GUILayout.Toggle(Settings.ApplySpeed, T("apply_speed"));
            Settings.ColorByHand = GUILayout.Toggle(Settings.ColorByHand, T("color_by_hand"));

            GUILayout.Space(6);

            GUILayout.BeginHorizontal();
            GUI.enabled = isAngleData && ADOBase.isEditingLevel;
            if (GUILayout.Button(T("execute"), GUILayout.Width(100))) {
                GUI.FocusControl(null);
                _lastFocusedControl = "";
                ExecuteFindTabub();
            }

            GUI.enabled = !string.IsNullOrEmpty(_resultStr);
            if (GUILayout.Button(T("copy"), GUILayout.Width(80))) {
                GUIUtility.systemCopyBuffer = _resultStr;
                _copiedFeedback = true;
            }
            if (_copiedFeedback) {
                GUILayout.Label("<color=#88ff88>" + T("copied") + "</color>", GUILayout.ExpandWidth(false));
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            GUI.enabled = true;

            if (!string.IsNullOrEmpty(_errorStr)) {
                GUILayout.Space(4);
                GUILayout.Label("<color=#ffff88>" + _errorStr + "</color>");
            }

            if (_hasResultMeta) {
                GUILayout.Space(6);
                GUILayout.Label(BuildSummaryText());
            }

            if (!string.IsNullOrEmpty(_resultStr)) {
                if (!_hasResultMeta) GUILayout.Space(6);
                EnsureResultStyles();
                if (Settings.ColorByHand) {
                    GUILayout.TextArea(_resultStr, _resultTransparentTextAreaStyle, GUILayout.ExpandWidth(true));
                    Rect resultRect = GUILayoutUtility.GetLastRect();
                    if (Event.current.type == EventType.Repaint) {
                        GUI.Label(resultRect, _coloredResultStr, _resultColorOverlayStyle);
                    }
                } else {
                    GUILayout.TextArea(_resultStr, _resultTextAreaStyle, GUILayout.ExpandWidth(true));
                }
            }
        }

        private static void OnSaveGUI(UnityModManager.ModEntry modEntry) {
            ValidateAllInputs();
            Settings.Save(modEntry);
        }

        public static void ExecuteFindTabub() {
            _copiedFeedback = false;
            _errorStr = "";
            _resultStr = "";
            _coloredResultStr = "";
            _analyzedRangeStr = "";
            _hasResultMeta = false;
            _isAllInSingleGrid = false;

            scnEditor editor = ADOBase.editor;
            if (editor == null || editor.floors == null || editor.floors.Count < 2) return;

            double baseAngle = ValidateBaseAngle();
            int spacingInterval = ValidateSpacingInterval();
            int lineBreakInterval = ValidateLineBreakInterval();
            int blankLineInterval = ValidateBlankLineInterval();

            int maxTileIndex = editor.floors.Count - 1;

            if (string.IsNullOrEmpty(Settings.StartTile) || !int.TryParse(Settings.StartTile, NumberStyles.Integer, CultureInfo.InvariantCulture, out int startTile))
                startTile = 1;
            if (string.IsNullOrEmpty(Settings.EndTile) || !int.TryParse(Settings.EndTile, NumberStyles.Integer, CultureInfo.InvariantCulture, out int endTile))
                endTile = maxTileIndex;

            startTile = Mathf.Clamp(startTile, 1, maxTileIndex);
            endTile = Mathf.Clamp(endTile, 1, maxTileIndex);

            if (startTile > endTile) {
                int temp = startTile;
                startTile = endTile;
                endTile = temp;
            }

            _analyzedRangeStr = $"{startTile} ~ {endTile}";

            List<double> hitAngles = new List<double>();
            double cumulativeAngle = 0.0;
            double baseSpeed = 1.0;
            bool hasFirstHit = false;
            bool hasSpeedChange = false;

            for (int i = startTile; i <= endTile; i++) {
                var floor = editor.floors[i];
                var prevHoldEvents = i > 0 ? editor.GetFloorEvents(i - 1, LevelEventType.Hold) : null;
                bool isHoldRelease = prevHoldEvents != null && prevHoldEvents.Count > 0;

                if (!floor.midSpin && !isHoldRelease) {
                    if (!hasFirstHit) {
                        hasFirstHit = true;
                        baseSpeed = floor.speed > 0f ? floor.speed : 1.0;
                        cumulativeAngle = 0.0;
                    }
                    hitAngles.Add(cumulativeAngle);
                }

                if (i < endTile && hasFirstHit) {
                    double relAngle = Math.Round(GetFloorRelativeAngle(i), 3);

                    double pauseBeats = 0.0;
                    var pauseEvents = editor.GetFloorEvents(i, LevelEventType.Pause);
                    if (pauseEvents != null && pauseEvents.Count > 0) {
                        foreach (var pauseEvent in pauseEvents) {
                            var data = pauseEvent.GetData();
                            if (data != null && data.TryGetValue("duration", out object durObj) && durObj != null) {
                                pauseBeats += Convert.ToDouble(durObj);
                            }
                        }
                    }

                    double freeRoamBeats = 0.0;
                    var freeRoamEvents = editor.GetFloorEvents(i, LevelEventType.FreeRoam);
                    bool hasFreeRoam = freeRoamEvents != null && freeRoamEvents.Count > 0;
                    if (hasFreeRoam) {
                        foreach (var freeRoamEvent in freeRoamEvents) {
                            var data = freeRoamEvent.GetData();
                            if (data != null && data.TryGetValue("duration", out object durObj) && durObj != null) {
                                freeRoamBeats += Convert.ToDouble(durObj);
                            }
                        }
                    }

                    double stepAngle = (hasFreeRoam ? (freeRoamBeats * 180.0) : relAngle) + (pauseBeats * 180.0);
                    double currentSpeed = floor.speed > 0f ? floor.speed : 1.0;

                    if (Math.Abs(currentSpeed - baseSpeed) > 0.0001) {
                        hasSpeedChange = true;
                    }

                    if (Settings.ApplySpeed) {
                        stepAngle *= baseSpeed / currentSpeed;
                    }

                    cumulativeAngle += stepAngle;
                }
            }

            if (hitAngles.Count == 0) return;

            double startBpm = editor.levelData.bpm * baseSpeed;
            double gridBpm = startBpm * (180.0 / baseAngle);

            List<int> gridIndices = new List<int>(hitAngles.Count);
            int maxGridIndex = 0;

            foreach (double hitAngle in hitAngles) {
                double ratio = Math.Round(hitAngle / baseAngle, 5);
                double floored = Math.Floor(ratio);
                if (floored < 0.0) floored = 0.0;
                if (floored >= MaxGridCells) {
                    _errorStr = T("result_too_large");
                    return;
                }
                int gridIndex = (int)floored;
                gridIndices.Add(gridIndex);
                if (gridIndex > maxGridIndex) maxGridIndex = gridIndex;
            }

            _isAllInSingleGrid = maxGridIndex == 0;

            int[] result = new int[maxGridIndex + 1];
            foreach (int gridIndex in gridIndices) {
                result[gridIndex]++;
            }

            int maxOdd = 0;
            int maxEven = 0;
            for (int idx = 0; idx < result.Length; idx++) {
                int count = result[idx];
                if (idx % 2 == 0) {
                    if (count > maxOdd) maxOdd = count;
                } else {
                    if (count > maxEven) maxEven = count;
                }
            }

            int totalCells = result.Length;
            if (spacingInterval > 0) {
                int remainder = totalCells % spacingInterval;
                if (remainder != 0) {
                    totalCells += spacingInterval - remainder;
                }
            }

            int unitSize = spacingInterval > 0 ? spacingInterval : 1;
            int unitCount = totalCells / unitSize;

            StringBuilder plainSb = new StringBuilder();
            StringBuilder coloredSb = new StringBuilder();

            for (int u = 0; u < unitCount; u++) {
                if (u > 0) {
                    string separator = "";
                    if (lineBreakInterval > 0 && u % lineBreakInterval == 0) {
                        int lineIndex = u / lineBreakInterval;
                        separator = (blankLineInterval > 0 && lineIndex % blankLineInterval == 0) ? "\n\n" : "\n";
                    } else if (spacingInterval > 0) {
                        separator = " ";
                    }
                    if (separator.Length > 0) {
                        plainSb.Append(separator);
                        coloredSb.Append(separator);
                    }
                }

                int cellStart = u * unitSize;
                for (int offset = 0; offset < unitSize; offset++) {
                    int idx = cellStart + offset;
                    int count = idx < result.Length ? result[idx] : 0;

                    if (count == 0) {
                        plainSb.Append('-');
                        coloredSb.Append('-');
                    } else {
                        string token = count >= 10 ? "[" + count + "]" : count.ToString(CultureInfo.InvariantCulture);
                        string colorHex = (idx % 2 == 0) ? OddHandColor : EvenHandColor;
                        plainSb.Append(token);
                        coloredSb.Append("<color=").Append(colorHex).Append('>').Append(token).Append("</color>");
                    }
                }
            }

            _resultStr = plainSb.ToString();
            _coloredResultStr = coloredSb.ToString();

            double gridKps = gridBpm / 60.0;

            _gridBpmStr = Math.Round(gridBpm, 2).ToString("0.##", CultureInfo.InvariantCulture);
            _gridKpsStr = Math.Round(gridKps, 1).ToString("0.0", CultureInfo.InvariantCulture);
            _showSpeedInSummary = Settings.ApplySpeed || !hasSpeedChange;
            _maxOddCount = maxOdd;
            _maxEvenCount = maxEven;
            _hasResultMeta = true;
        }
    }
}