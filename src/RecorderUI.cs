using System;
using System.Threading.Tasks;
using SFS.UI.ModGUI;
using UITools;
using UnityEngine;
using UnityEngine.Events;
using Type = SFS.UI.ModGUI.Type;

namespace ScreenRecord
{
    public class UIPoller : MonoBehaviour
    {
        float next;
        void Update()
        {
            if (Time.unscaledTime < next) return;
            next = Time.unscaledTime + 0.25f;
            RecorderUI.Refresh();
        }
    }

    public static class RecorderUI
    {
        static GameObject holder;
        static ClosableWindow window;
        static Recorder rec;

        static Label lblOut, lblEncoder, lblQuality, lblPreset, lblFfmpeg, lblStatus;

        public static void SetVisible(bool visible)
        {
            if (holder != null) holder.SetActive(visible);
        }

        public static void Hide()
        {
            if (holder != null) UnityEngine.Object.Destroy(holder);
            holder = null; window = null; rec = null;
            lblOut = lblEncoder = lblQuality = lblPreset = lblFfmpeg = lblStatus = null;
        }

        public static void Show(Recorder recorder)
        {
            if (holder != null) return;
            rec = recorder;

            holder = Builder.CreateHolder(Builder.SceneToAttach.CurrentScene, "ScreenRecordUI");
            holder.AddComponent<UIPoller>();

            window = UIToolsBuilder.CreateClosableWindow(holder.transform, Builder.GetRandomID(),
                580, 820, 300, 100, true, true, 1f, "ScreenRecord", false);
            window.RegisterPermanentSaving("ScreenRecord_Window");
            window.CreateLayoutGroup(Type.Vertical, TextAnchor.UpperCenter, 10f, new RectOffset(8, 8, 8, 8), true);
            window.EnableScrolling(Type.Vertical);

            Container body = Builder.CreateContainer(window, 0, 0);
            body.CreateLayoutGroup(Type.Vertical, TextAnchor.UpperLeft, 7f, new RectOffset(6, 6, 6, 6), true);

            Section(body, "VIDEO");
            Container r1 = Row(body);
            Builder.CreateLabel(r1, 110, 44, 0, 0, "Width");
            Builder.CreateTextInput(r1, 150, 44, 0, 0, Settings.Data.width.ToString(), new UnityAction<string>(OnWidth));
            lblOut = Builder.CreateLabel(r1, 230, 44, 0, 0, "");

            Container r2 = Row(body);
            Builder.CreateLabel(r2, 110, 44, 0, 0, "FPS");
            Builder.CreateTextInput(r2, 150, 44, 0, 0, Settings.Data.fps.ToString(), new UnityAction<string>(OnFps));

            Section(body, "ENCODER");
            Container r3 = Row(body);
            lblEncoder = Builder.CreateLabel(r3, 340, 44, 0, 0, "");
            Builder.CreateButton(r3, 140, 44, 0, 0, () =>
            {
                Settings.Data.encoder = (Settings.Data.encoder + 1) % 5;
                Settings.Save();
                Refresh();
            }, "Change");

            Container r4 = Row(body);
            lblPreset = Builder.CreateLabel(r4, 340, 44, 0, 0, "");
            Builder.CreateButton(r4, 140, 44, 0, 0, () =>
            {
                Settings.Data.encoderPreset = (Settings.Data.encoderPreset + 1) % 3;
                Settings.Save();
                Refresh();
            }, "Change");

            Container rQuality = Row(body);
            lblQuality = Builder.CreateLabel(rQuality, 340, 44, 0, 0, "");
            Builder.CreateButton(rQuality, 140, 44, 0, 0, () =>
            {
                Settings.Data.quality = (Settings.Data.quality + 1) % 3;
                Settings.Save();
                Refresh();
            }, "Change");

            Container r5 = Row(body);
            Builder.CreateLabel(r5, 170, 44, 0, 0, "Bitrate Mbps (0 = auto)");
            Builder.CreateTextInput(r5, 150, 44, 0, 0, Settings.Data.bitrateMbps.ToString(), new UnityAction<string>(OnBitrate));

            Container r6 = Row(body);
            Builder.CreateLabel(r6, 170, 44, 0, 0, "Queue buffers (3-16)");
            Builder.CreateTextInput(r6, 150, 44, 0, 0, Settings.Data.queueFrames.ToString(), new UnityAction<string>(OnQueueFrames));

            Section(body, "CAPTURE");
            Builder.CreateLabel(body, 500, 36, 0, 0, "Visual filters apply in clean mode");
            AddToggle(body, "Background (stars, atmosphere)", () => Settings.Data.showBackground, () => Settings.Data.showBackground = !Settings.Data.showBackground);
            AddToggle(body, "Terrain", () => Settings.Data.showTerrain, () => Settings.Data.showTerrain = !Settings.Data.showTerrain);
            AddToggle(body, "Rockets", () => Settings.Data.showRockets, () => Settings.Data.showRockets = !Settings.Data.showRockets);

            Section(body, "DISPLAY");
            AddToggle(body, "Include UI (screen as displayed)", () => Settings.Data.includeUI, () => Settings.Data.includeUI = !Settings.Data.includeUI);
            AddToggle(body, "Flip video vertically (clean)", () => Settings.Data.flipClean, () => Settings.Data.flipClean = !Settings.Data.flipClean);
            AddToggle(body, "Flip video vertically (UI)", () => Settings.Data.flipUI, () => Settings.Data.flipUI = !Settings.Data.flipUI);

            Section(body, "TELEMETRY");
            AddToggle(body, "Write telemetry.csv (fuel, thrust, altitude...)", () => Settings.Data.telemetry, () => Settings.Data.telemetry = !Settings.Data.telemetry);

            Section(body, "FFMPEG");
            lblFfmpeg = Builder.CreateLabel(body, 500, 44, 0, 0, "");
            Container r7 = Row(body);
            Builder.CreateButton(r7, 220, 46, 0, 0, () =>
            {
                if (!Ffmpeg.Busy) Task.Run(() => Ffmpeg.DownloadAsync());
            }, "Download FFmpeg");
            Builder.CreateButton(r7, 220, 46, 0, 0, () => Ffmpeg.Detect(), "Re-detect");

            Section(body, "UPDATES");
            Builder.CreateLabel(body, 500, 52, 0, 0, "Updates are checked by the game's mod updater.");

            Section(body, "RECORDING");
            Container r9 = Row(body);
            Builder.CreateButton(r9, 150, 54, 0, 0, () =>
            {
                string err;
                if (rec != null && !rec.StartRecording(out err))
                    SFS.UI.MsgDrawer.main.Log("ScreenRecord: " + err);
            }, "REC");
            Builder.CreateButton(r9, 150, 54, 0, 0, () => { if (rec != null) rec.StopRecording(); }, "STOP");
            Builder.CreateButton(r9, 180, 54, 0, 0, OpenFolder, "Open folder");

            lblStatus = Builder.CreateLabel(body, 500, 80, 0, 0, "");
            Builder.CreateLabel(body, 500, 40, 0, 0, "Hotkey: F9 start/stop");

            Refresh();
        }

        // ---------------------------------------------------------------- helpers

        static Container Row(Container parent)
        {
            Container c = Builder.CreateContainer(parent, 0, 0);
            c.CreateLayoutGroup(Type.Horizontal, TextAnchor.MiddleLeft, 10f, null, true);
            return c;
        }

        static void Section(Container parent, string title)
        {
            Builder.CreateLabel(parent, 500, 40, 0, 0, title);
        }

        static void AddToggle(Container parent, string label, Func<bool> get, Action flip)
        {
            Builder.CreateToggleWithLabel(parent, 400, 40, get, () => { flip(); Settings.Save(); }, 0, 0, label);
        }

        static void OnWidth(string v)
        {
            int n;
            if (int.TryParse(v, out n)) { Settings.Data.width = Mathf.Clamp(n, 320, 7680); Settings.Save(); }
        }

        static void OnFps(string v)
        {
            int n;
            if (int.TryParse(v, out n)) { Settings.Data.fps = Mathf.Clamp(n, 1, 240); Settings.Save(); }
        }

        static void OnBitrate(string v)
        {
            int n;
            if (int.TryParse(v, out n)) { Settings.Data.bitrateMbps = Mathf.Clamp(n, 0, 100); Settings.Save(); }
        }

        static void OnQueueFrames(string v)
        {
            int n;
            if (int.TryParse(v, out n)) { Settings.Data.queueFrames = Mathf.Clamp(n, 3, 16); Settings.Save(); }
        }

        static void OpenFolder()
        {
            try
            {
                string path = System.IO.Path.Combine(Entrypoint.ModFolderPath, "Recordings");
                System.IO.Directory.CreateDirectory(path);
                Application.OpenURL("file:///" + path.Replace('\\', '/'));
            }
            catch { }
        }

        public static void Refresh()
        {
            if (holder == null || rec == null) return;

            int w, h;
            Recorder.ComputeSize(out w, out h);
            if (lblOut != null) lblOut.Text = "Output: " + w + "x" + h;

            if (lblEncoder != null)
            {
                EncoderChoice ch = (EncoderChoice)Settings.Data.encoder;
                string t = "Encoder: " + ch;
                if (ch == EncoderChoice.Auto)
                    t += " -> " + Ffmpeg.Name(Ffmpeg.Resolve(0)) + (Ffmpeg.ProbeDone ? "" : " (testing...)");
                lblEncoder.Text = t;
            }
            if (lblQuality != null) lblQuality.Text = "Quality: " + (QualityLevel)Settings.Data.quality;
            if (lblPreset != null) lblPreset.Text = "Encoder preset: " + PresetName(Settings.Data.encoderPreset);
            if (lblFfmpeg != null) lblFfmpeg.Text = Ffmpeg.Status;
            if (lblStatus != null) lblStatus.Text = rec.StatusText;
        }

        static string PresetName(int value)
        {
            switch ((EncoderPreset)value)
            {
                case EncoderPreset.Balanced: return "Balanced";
                case EncoderPreset.BetterCompression: return "Better compression";
                default: return "Fastest";
            }
        }
    }
}
