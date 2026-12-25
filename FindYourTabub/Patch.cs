using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace FindYourTabub {
    public static class Patch {
        private static Type _scrCameraType;
        private static PropertyInfo _scrCameraInstanceProp;
        private static FieldInfo _scrCameraInstanceField;
        private static FieldInfo _userSizeMultiplierField;
        private static FieldInfo _toSizeField;
        private static bool _cameraReflectionInitialized;

        private static void EnsureCameraReflection() {
            if (_cameraReflectionInitialized) return;
            _cameraReflectionInitialized = true;

            _scrCameraType = AccessTools.TypeByName("scrCamera");
            if (_scrCameraType != null) {
                _scrCameraInstanceProp = AccessTools.Property(_scrCameraType, "instance");
                _scrCameraInstanceField = AccessTools.Field(_scrCameraType, "instance");
                _userSizeMultiplierField = AccessTools.Field(_scrCameraType, "userSizeMultiplier");
                _toSizeField = AccessTools.Field(_scrCameraType, "toSize");
            }
        }

        private static object GetCameraInstance() {
            EnsureCameraReflection();
            if (_scrCameraType == null) return null;
            if (_scrCameraInstanceProp != null) return _scrCameraInstanceProp.GetValue(null);
            if (_scrCameraInstanceField != null) return _scrCameraInstanceField.GetValue(null);
            return null;
        }

        public static void ApplyOptionalScrollPatch(Harmony harmony) {
            try {
                MethodInfo getter = AccessTools.PropertyGetter(typeof(Input), "mouseScrollDelta");
                MethodInfo postfix = AccessTools.Method(typeof(Patch), nameof(MouseScrollDeltaPostfix));
                if (getter != null && postfix != null) {
                    harmony.Patch(getter, postfix: new HarmonyMethod(postfix));
                }
            } catch (Exception e) {
                Main.Logger?.Log(e.Message);
            }
        }

        private static void MouseScrollDeltaPostfix(ref Vector2 __result) {
            if (OverlayUI.IsOverlayVisible && !OverlayUI.IsReadingScroll) {
                __result = Vector2.zero;
            }
        }

        [HarmonyPatch(typeof(scnEditor), "OnSelectedFloorChange")]
        public static class OnSelectedFloorChangePatch {
            public static void Postfix(scnEditor __instance) {
                if (OverlayUI.IsOverlayVisible) return;
                if (__instance.selectedFloors == null || __instance.selectedFloors.Count == 0) return;
                int minId = int.MaxValue;
                int maxId = -1;
                foreach (var floor in __instance.selectedFloors) {
                    if (floor.seqID < minId) minId = floor.seqID;
                    if (floor.seqID > maxId) maxId = floor.seqID;
                }
                if (minId != int.MaxValue && maxId != -1) {
                    Main.UpdateTileRange(minId, maxId);
                }
            }
        }

        [HarmonyPatch(typeof(scnEditor), "Update")]
        public static class EditorUpdateZoomLockPatch {
            public struct ZoomState {
                public bool Active;
                public object CameraInstance;
                public bool HasUserSize;
                public float UserSizeMultiplier;
                public bool HasToSize;
                public float ToSize;
                public Camera MainCamera;
                public float OrthoSize;
            }

            public static void Prefix(out ZoomState __state) {
                __state = default;
                if (!OverlayUI.IsOverlayVisible) return;

                __state.Active = true;
                object camInst = GetCameraInstance();
                __state.CameraInstance = camInst;
                if (camInst != null) {
                    if (_userSizeMultiplierField != null && _userSizeMultiplierField.FieldType == typeof(float)) {
                        __state.HasUserSize = true;
                        __state.UserSizeMultiplier = (float)_userSizeMultiplierField.GetValue(camInst);
                    }
                    if (_toSizeField != null && _toSizeField.FieldType == typeof(float)) {
                        __state.HasToSize = true;
                        __state.ToSize = (float)_toSizeField.GetValue(camInst);
                    }
                }

                Camera mainCam = Camera.main;
                if (mainCam != null) {
                    __state.MainCamera = mainCam;
                    __state.OrthoSize = mainCam.orthographicSize;
                }
            }

            public static void Postfix(ZoomState __state) {
                if (!__state.Active) return;

                if (__state.CameraInstance != null) {
                    if (__state.HasUserSize) {
                        _userSizeMultiplierField.SetValue(__state.CameraInstance, __state.UserSizeMultiplier);
                    }
                    if (__state.HasToSize) {
                        _toSizeField.SetValue(__state.CameraInstance, __state.ToSize);
                    }
                }

                if (__state.MainCamera != null) {
                    __state.MainCamera.orthographicSize = __state.OrthoSize;
                }
            }
        }
    }
}