using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace KSPWheel
{
    /// <summary>
    /// Global settings for the mod, read from GameData/KSPWheel/settings.cfg.  These are the values used by all of the modules.<para/>
    /// The file is re-read from disk on every scene load (see KSPWheelLauncher), so edits do not require a game restart.<para/>
    /// The difficulty menu (see KSPWheelSettings) shows the values from here, and changes made in it are saved to the file.<para/>
    /// Any value that is missing or cannot be parsed uses the value from the copy of settings.cfg that is embedded in the DLL when it is built.<para/>
    /// If the file does not exist, it is created from that copy.  Each of the fields needs to have a value with the same name in it.
    /// </summary>
    public static class KSPWheelGlobalSettings
    {
        private const string FILE_PATH = "GameData/KSPWheel/settings.cfg";
        private const string NODE_NAME = "KSPWHEELSETTINGS";
        private const string RESOURCE_NAME = "KSPWheel.settings.cfg";

        //basic options
        public static bool manualGearing;
        public static bool wheelDustEffects;
        public static float wheelDustPower;
        public static KSPWheelWearType wearType;
        public static bool debugMode;
        public static bool enableFrictionControl;
        public static float globalFrictionAdjustment;
        public static float powerConversion;

        //damage options
        public static float stressDamageMultiplier;
        public static float speedDamageMultiplier;
        public static float slipDamageMultiplier;
        public static float motorDamageMultiplier;
        public static float motorHeatMultiplier;

        //scaling options
        public static float partMassScalingPower;
        public static float partCostScalingPower;
        public static float wheelMassScalingPower;
        public static float wheelMaxSpeedScalingPower;
        public static float wheelMaxLoadScalingPower;
        public static float rollingResistanceScalingPower;
        public static float motorTorqueScalingPower;
        public static float motorPowerScalingPower;
        public static float motorMaxRPMScalingPower;

        //guarantees that settings are populated before first use, regardless of scene
        static KSPWheelGlobalSettings()
        {
            load();
        }

        public static void load()
        {
            string path = KSPUtil.ApplicationRootPath + FILE_PATH;
            if (!File.Exists(path)) { writeDefaultFile(path); }
            ConfigNode file = ConfigNode.Load(path);
            ConfigNode node = file == null ? null : file.GetNode(NODE_NAME);
            if (node == null)
            {
                MonoBehaviour.print("KSPWheel: No " + NODE_NAME + " node found in " + FILE_PATH + ", using default settings.");
            }
            apply(node, ConfigNode.Parse(getDefaultFile()).GetNode(NODE_NAME));
        }

        /// <summary>
        /// Sets all of the fields from the node, or from the default values if that is not possible
        /// </summary>
        private static void apply(ConfigNode node, ConfigNode defaults)
        {
            foreach (FieldInfo field in typeof(KSPWheelGlobalSettings).GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                string text = node == null ? null : node.GetValue(field.Name);
                string defaultText = defaults.GetValue(field.Name);
                object value = text == null ? null : KSPWheelSettingsWriter.fromText(text, field.FieldType);
                if (text != null && value == null)
                {
                    MonoBehaviour.print("KSPWheel: Invalid value '" + text + "' for " + field.Name + " in " + FILE_PATH + ", using default: " + defaultText);
                }
                field.SetValue(null, value ?? KSPWheelSettingsWriter.fromText(defaultText, field.FieldType));
            }
        }

        private static string getDefaultFile()
        {
            using (StreamReader reader = new StreamReader(typeof(KSPWheelGlobalSettings).Assembly.GetManifestResourceStream(RESOURCE_NAME))) { return reader.ReadToEnd(); }
        }

        /// <summary>
        /// Uses new values for the settings with the given names, and saves them to settings.cfg.  The rest of the file, including comments, is not changed.
        /// </summary>
        internal static void update(Dictionary<string, object> changes)
        {
            if (changes.Count == 0) { return; }
            Dictionary<string, string> text = new Dictionary<string, string>();
            foreach (var change in changes)
            {
                typeof(KSPWheelGlobalSettings).GetField(change.Key).SetValue(null, change.Value);
                text[change.Key] = KSPWheelSettingsWriter.toText(change.Value);
            }
            try
            {
                string path = KSPUtil.ApplicationRootPath + FILE_PATH;
                if (!File.Exists(path)) { writeDefaultFile(path); }
                KSPWheelSettingsWriter.updateFile(path, NODE_NAME, text);
                MonoBehaviour.print("KSPWheel: Saved to " + FILE_PATH + ": " + string.Join(", ", text.Select(m => m.Key + " = " + m.Value).ToArray()));
            }
            catch (Exception e)//e.g. file is read-only or open in another program
            {
                MonoBehaviour.print("KSPWheel: Could not save settings to " + FILE_PATH + ", changes will be lost on the next scene change: " + e.Message);
            }
        }

        /// <summary>
        /// Create settings.cfg with the default values.  Only called if the file does not exist; never overwrites.
        /// </summary>
        private static void writeDefaultFile(string path)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, getDefaultFile());
                MonoBehaviour.print("KSPWheel: Created default settings file " + FILE_PATH);
            }
            catch (Exception e)//e.g. read-only install folder; not critical, as default settings will be used
            {
                MonoBehaviour.print("KSPWheel: Could not create " + FILE_PATH + ": " + e.Message);
            }
        }
    }
}
