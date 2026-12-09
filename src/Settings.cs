using System;
using System.IO;
using UnityEngine;

namespace ScreenRecord
{
    public enum EncoderChoice { Auto = 0, X264 = 1, Nvenc = 2, Qsv = 3, Amf = 4 }
    public enum QualityLevel { Low = 0, Medium = 1, High = 2 }

    [Serializable]
    public class SettingsData
    {
        public int width = 1920;          // height is derived from the screen aspect ratio
        public int fps = 60;
        public int encoder = 0;           // EncoderChoice
        public int quality = 1;           // QualityLevel
        public bool showBackground = true;
        public bool showTerrain = true;
        public bool showRockets = true;
        public bool includeUI = false;    // true = capture the screen as displayed (UI included)
        public bool flipClean = true;     // vertical flip of the video (clean mode)
        public bool flipUI = false;       // vertical flip of the video (UI mode)
        public string ffmpegPath = "";    // optional custom path to ffmpeg
    }

    public static class Settings
    {
        public static SettingsData Data = new SettingsData();

        static string FilePath
        {
            get { return System.IO.Path.Combine(Entrypoint.ModFolderPath, "settings.json"); }
        }

        public static void Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    SettingsData d = JsonUtility.FromJson<SettingsData>(File.ReadAllText(FilePath));
                    if (d != null) Data = d;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[ScreenRecord] Could not read settings: " + e.Message);
            }
            Save();
        }

        public static void Save()
        {
            try
            {
                File.WriteAllText(FilePath, JsonUtility.ToJson(Data, true));
            }
            catch (Exception e)
            {
                Debug.LogWarning("[ScreenRecord] Could not save settings: " + e.Message);
            }
        }
    }
}
