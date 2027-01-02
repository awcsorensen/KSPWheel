using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace KSPWheel
{
    /// <summary>
    /// Links the KSPWheel section of the difficulty menu to settings.cfg, as KSP would otherwise store separate values in each save.<para/>
    /// Created once, when the game starts, which also creates settings.cfg right away on a new install.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Instantly, true)]
    public class KSPWheelSettingsMenu : MonoBehaviour
    {
        public void Awake()
        {
            DontDestroyOnLoad(this);
            KSPWheelGlobalSettings.load();
            GameEvents.OnDifficultySettingsShown.Add(onMenuShown);
            GameEvents.OnDifficultySettingsDismiss.Add(onMenuClosed);
        }

        public void OnDestroy()
        {
            GameEvents.OnDifficultySettingsShown.Remove(onMenuShown);
            GameEvents.OnDifficultySettingsDismiss.Remove(onMenuClosed);
        }

        /// <summary>
        /// Load settings.cfg, and show its values in the difficulty menu of the current save
        /// </summary>
        internal static void reload()
        {
            KSPWheelGlobalSettings.load();
            if (HighLogic.CurrentGame != null) { fillAll(HighLogic.CurrentGame.Parameters); }
        }

        /// <summary>
        /// Called by the nodes of the menu when they are created or loaded, so that values stored in a save are not used
        /// </summary>
        internal static void fill(GameParameters.CustomParameterNode node)
        {
            KSPWheelSettingsWriter.fill(node, typeof(KSPWheelGlobalSettings));
        }

        private void onMenuShown(DifficultyOptionsMenu menu)
        {
            KSPWheelGlobalSettings.load();//the file may have been edited since the scene was loaded
            fillAll(getParameters(menu));
        }

        private void onMenuClosed(DifficultyOptionsMenu menu, bool accepted)
        {
            if (accepted)
            {
                Dictionary<string, object> changes = new Dictionary<string, object>();
                foreach (var node in getNodes(getParameters(menu))) { KSPWheelSettingsWriter.getChanges(node, typeof(KSPWheelGlobalSettings), changes); }
                KSPWheelGlobalSettings.update(changes);
            }
            //also needed if canceled, as the menu changes the values of the current save while it is open
            if (HighLogic.CurrentGame != null) { fillAll(HighLogic.CurrentGame.Parameters); }
        }

        private static void fillAll(GameParameters parameters)
        {
            foreach (var node in getNodes(parameters)) { fill(node); }
        }

        private static IEnumerable<GameParameters.CustomParameterNode> getNodes(GameParameters parameters)
        {
            if (parameters == null) { yield break; }
            yield return parameters.CustomParams<KSPWheelSettings>();
            yield return parameters.CustomParams<KSPWheelWearSettings>();
            yield return parameters.CustomParams<KSPWheelScaleSettings>();
        }

        /// <summary>
        /// Returns the values that the menu is editing.  These are not those of the current game if the menu was opened while creating a new game.
        /// </summary>
        private static GameParameters getParameters(DifficultyOptionsMenu menu)
        {
            FieldInfo field = typeof(DifficultyOptionsMenu).GetField("gPars", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            GameParameters parameters = field == null || menu == null ? null : field.GetValue(menu) as GameParameters;
            if (parameters == null && HighLogic.CurrentGame != null) { parameters = HighLogic.CurrentGame.Parameters; }
            return parameters;
        }
    }

    /// <summary>
    /// Compares the values of the menu to the global settings, and saves the differences.  Values are matched by the names of the fields.
    /// </summary>
    internal static class KSPWheelSettingsWriter
    {
        internal static void fill(object node, Type settings)
        {
            foreach (FieldInfo field in getFields(node)) { field.SetValue(node, settings.GetField(field.Name).GetValue(null)); }
        }

        internal static void getChanges(object node, Type settings, Dictionary<string, object> changes)
        {
            foreach (FieldInfo field in getFields(node))
            {
                object current = settings.GetField(field.Name).GetValue(null);
                object value = field.GetValue(node);
                if (current is float)
                {
                    float oldValue = (float)current;
                    float newValue = (float)value;
                    if (Mathf.Abs(oldValue - newValue) < 0.0001f) { continue; }
                    //the slider moves to its end if the value in the file is outside of its range, do not save that
                    var range = (GameParameters.CustomFloatParameterUI)field.GetCustomAttributes(typeof(GameParameters.CustomFloatParameterUI), true)[0];
                    if (oldValue > range.maxValue && newValue >= range.maxValue) { continue; }
                    if (oldValue < range.minValue && newValue <= range.minValue) { continue; }
                }
                else if (current.Equals(value)) { continue; }
                changes[field.Name] = value;
            }
        }

        private static IEnumerable<FieldInfo> getFields(object node)
        {
            return node.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public).Where(m => m.IsDefined(typeof(GameParameters.CustomParameterUI), true));
        }

        internal static string toText(object value)
        {
            return value is float ? ((float)value).ToString("0.####", CultureInfo.InvariantCulture) : value.ToString();
        }

        /// <summary>
        /// Returns null if the text is not a valid value of the input type (bool, float, or enum)
        /// </summary>
        internal static object fromText(string text, Type type)
        {
            if (type == typeof(bool))
            {
                bool result;
                return bool.TryParse(text, out result) ? (object)result : null;
            }
            if (type == typeof(float))
            {
                float result;
                return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out result) ? (object)result : null;
            }
            string name = Enum.GetNames(type).FirstOrDefault(m => m.Equals(text.Trim(), StringComparison.OrdinalIgnoreCase));
            return name == null ? null : Enum.Parse(type, name);
        }

        internal static void updateFile(string path, string nodeName, Dictionary<string, string> values)
        {
            byte[] data = File.ReadAllBytes(path);
            bool bom = data.Length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF;
            File.WriteAllText(path, updateText(File.ReadAllText(path), nodeName, values), new UTF8Encoding(bom));
        }

        /// <summary>
        /// Returns the text of a config file with new values.  Values that are not in the node yet are added at its end.
        /// </summary>
        internal static string updateText(string text, string nodeName, Dictionary<string, string> values)
        {
            string newLine = text.Contains("\r\n") ? "\r\n" : "\n";
            Match node = Regex.Match(text, @"^[ \t]*" + nodeName + @"[ \t]*(//[^\r\n]*)?\r?\n?\s*\{", RegexOptions.Multiline);
            if (!node.Success)
            {
                text = text.TrimEnd() + newLine + nodeName + newLine + "{" + newLine + "}" + newLine;
                node = Regex.Match(text, nodeName + @"\s*\{\s*\}\s*$");
            }
            int start = text.IndexOf('{', node.Index + node.Length - (node.Value.EndsWith("{") ? 1 : node.Length)) + 1;
            foreach (var value in values)
            {
                Match end = Regex.Match(text.Substring(start), @"^[ \t]*\}", RegexOptions.Multiline);
                int length = end.Success ? end.Index : text.Length - start;
                string body = text.Substring(start, length);
                //the name has to be the first thing in the line, so this does not match comments
                Regex line = new Regex(@"^([ \t]*" + value.Key + @"[ \t]*=[ \t]*)([^\r\n]*?)([ \t]*(?://[^\r\n]*)?)(?=\r?$)", RegexOptions.Multiline);
                if (line.IsMatch(body)) { body = line.Replace(body, m => m.Groups[1].Value + value.Value + m.Groups[3].Value, 1); }
                else { body = body.TrimEnd() + newLine + "\t" + value.Key + " = " + value.Value + newLine; }
                text = text.Substring(0, start) + body + text.Substring(start + length);
            }
            return text;
        }
    }
}
