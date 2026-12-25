using UnityEngine;
using UnityModManagerNet;

namespace FindYourTabub {
    public class Settings : UnityModManager.ModSettings {
        public string Language = "ko";

        public string StartTile = "";
        public string EndTile = "";
        public string BaseAngle = "90";
        public string SpacingInterval = "4";
        public string LineBreakInterval = "4";
        public string BlankLineInterval = "4";
        public bool ApplySpeed = true;
        public bool ColorByHand = true;

        public int OverlayAlignment = 4;
        public bool ShortcutCtrl = true;
        public bool ShortcutAlt = false;
        public bool ShortcutShift = false;
        public KeyCode ShortcutKey = KeyCode.T;

        public override void Save(UnityModManager.ModEntry modEntry) {
            Save(this, modEntry);
        }
    }
}