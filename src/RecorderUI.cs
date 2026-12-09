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

        static Label lblOut, lblEncoder, lblQuality, lblFfmpeg, lblStatus;

        public static void SetVisible(bool visible)
        {
            if (holder != null) holder.SetActive(visible);
        }

        public static void Hide()
        {
            if (holder != null) UnityEngine.Object.Destroy(holder);
            holder = null; window = null; rec = null;
            lblOut = lblEncoder = lblQuality = lblFfmpeg = lblStatus = null;
        }

        public static void Show(Recorder recorder)
        {
            if (holder != null) return;
            rec = recorder;

            holder = Builder.CreateHolder(Builder.SceneToAttach.CurrentScene, "ScreenRecordUI");
            holder.AddComponent<UIPoller>();

            window = UIToolsBuilder.CreateClosableWindow(holder.transform, Builder.GetRandomID(),
                560, 760, 300, 100, true, true, 1f, "ScreenRecord", false);
            window.RegisterPermanentSaving("ScreenRecord_Window");
            window.CreateLayoutGroup(Type.Vertical, TextAnchor.UpperCenter, 16f, new RectOffset(6, 6, 6, 6), true);
            window.EnableScrolling(Type.Vertical);

            Container body = Builder.CreateContainer(window, 0, 0);
            body.CreateLayoutGroup(Type.Vertical, TextAnchor.UpperLeft, 10f, new RectOffset(4, 4, 4, 4), true);

            // --- Resolution / FPS
            Container r1 = Row(body);
            Builder.CreateLabel(r1, 110, 44, 0, 0, "Width");
            Builder.CreateTextInput(r1, 150, 44, 0, 0, Settings.Data.width.ToString(), new UnityAction<string>(OnWidth));
            lblOut = Builder.CreateLabel(r1, 230, 44, 0, 0, "");

            Container r2 = Row(body);
            Builder.CreateLabel(r2, 110, 44, 0, 0, "FPS");
            Builder.CreateTextInput(r2, 150, 44, 0, 0, Settings.Data.fps.ToString(), new UnityAction<string>(OnFps));

            // --- Encoder / Quality
            Container r3 = Row(body);
            lblEncoder = Builder.CreateLabel(r3, 340, 44, 0, 0, "");
            Builder.CreateButton(r3, 140, 44, 0, 0, () =>
            {
                Settings.Data.encoder = (Settings.Data.encoder + 1) % 5;
                Settings.Save();
                Refresh();
            }, "Change");

            Container r4 = Row(body);
            lblQuality = Builder.CreateLabel(r4, 340, 44, 0, 0, "");
            Builder.CreateButton(r4, 140, 44, 0, 0, () =>
            {
                Settings.Data.quality = (Settings.Data.quality + 1) % 3;
                Settings.Save();
                Refresh();
            }, "Change");

            // --- Contenu (mode "clean" uniquement)
            Builder.CreateLabel(body, 480, 36, 0, 0, "Visuals (clean mode only)");
            AddToggle(body, "Background (stars, atmosphere)", () => Settings.Data.showBackground, () => Settings.Data.showBackground = !Settings.Data.showBackground);
            AddToggle(body, "Terrain", () => Settings.Data.showTerrain, () => Settings.Data.showTerrain = !Settings.Data.showTerrain);
            AddToggle(body, "Rockets", () => Settings.Data.showRockets, () => Settings.Data.showRockets = !Settings.Data.showRockets);

            Builder.CreateLabel(body, 480, 36, 0, 0, "UI");
            AddToggle(body, "Include UI (screen as displayed)", () => Settings.Data.includeUI, () => Settings.Data.includeUI = !Settings.Data.includeUI);
            AddToggle(body, "Flip video vertically (clean)", () => Settings.Data.flipClean, () => Settings.Data.flipClean = !Settings.Data.flipClean);
            AddToggle(body, "Flip video vertically (UI)", () => Settings.Data.flipUI, () => Settings.Data.flipUI = !Settings.Data.flipUI);

            // --- FFmpeg
            lblFfmpeg = Builder.CreateLabel(body, 500, 44, 0, 0, "");
            Container r5 = Row(body);
            Builder.CreateButton(r5, 220, 46, 0, 0, () =>
            {
                if (!Ffmpeg.Busy) Task.Run(() => Ffmpeg.DownloadAsync());
            }, "Download FFmpeg");
            Builder.CreateButton(r5, 220, 46, 0, 0, () => Ffmpeg.Detect(), "Re-detect");

            // --- Controls
            Container r6 = Row(body);
            Builder.CreateButton(r6, 150, 54, 0, 0, () =>
            {
                string err;
                if (rec != null && !rec.StartRecording(out err))
                    SFS.UI.MsgDrawer.main.Log("ScreenRecord: " + err);
            }, "REC");
            Builder.CreateButton(r6, 150, 54, 0, 0, () => { if (rec != null) rec.StopRecording(); }, "STOP");
            Builder.CreateButton(r6, 180, 54, 0, 0, OpenFolder, "Open folder");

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
            if (lblFfmpeg != null) lblFfmpeg.Text = Ffmpeg.Status;
            if (lblStatus != null) lblStatus.Text = rec.StatusText;
        }
    }
}
