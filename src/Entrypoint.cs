using System;
using ModLoader;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ScreenRecord
{
    public class Entrypoint : Mod
    {
        public static Entrypoint Instance { get; private set; }
        public Entrypoint()
        {
            Instance = this;
        }
        
        public override string ModNameID => "ScreenRecord";
        public override string DisplayName => "ScreenRecord";
        public override string Author => "planet_edit";
        public override string MinimumGameVersionNecessary => "1.5.10.2";
        public override string ModVersion => "1.0.0";
        public override string Description => "Record SFS gameplay to video with FFmpeg, configurable capture options, and optional flight telemetry.";
        public override string IconLink => null;
        public override Action LoadKeybindings => null;

        public static string ModFolderPath;
        static Recorder recorder;
 
        public override void Load()
        {
            ModFolderPath = ModFolder;
            Settings.Load();
            Ffmpeg.Detect();
 
            if (recorder == null)
            {
                GameObject go = new GameObject("ScreenRecord_Persistent");
                recorder = go.AddComponent<Recorder>();
                UnityEngine.Object.DontDestroyOnLoad(go);
            }
 
            SceneManager.sceneLoaded += OnSceneLoaded;
        }
 
        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            // Même nom de scène que celui utilisé par le mod ScreenCapture
            bool isWorld = string.Equals(scene.name ?? string.Empty, "World_PC", StringComparison.Ordinal);
            if (recorder == null) return;
 
            if (isWorld)
            {
                RecorderUI.Show(recorder);
            }
            else
            {
                recorder.StopRecording();
                RecorderUI.Hide();
            }
        }
    }
}
 