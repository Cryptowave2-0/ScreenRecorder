using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using SFS;
using SFS.Cameras;
using SFS.Parts.Modules;
using SFS.UI;
using SFS.World;
using SFS.World.Terrain;
using SFS.WorldBase;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ScreenRecord
{
    public class Recorder : MonoBehaviour
    {
        const int MaxInFlight = 3;

        readonly Queue<AsyncGPUReadbackRequest> inflight = new Queue<AsyncGPUReadbackRequest>();
        readonly SceneFilter filter = new SceneFilter();

        public bool IsRecording { get; private set; }
        public bool Finalizing { get { return finalizing; } }
        public string LastError = "";
        public string OutputFolder = "";
        public bool HotkeyWorks { get { return !hotkeyBroken; } }

        volatile bool finalizing;
        bool hotkeyBroken;
        bool uiMode;
        int fps, outW, outH, frameIndex;
        string drainError;

        Camera worldCam, recCam;
        RenderTexture rt, rtScreen;
        VideoWriter writer;
        StreamWriter csv;
        Rocket telemetryRocket;
        ThrustBase[] telemetryThrusters;
        ResourceModule[] telemetryResources;
        float nextTelemetryModuleRefresh;
        MethodInfo telemetryThrustMethod;
        PropertyInfo telemetryThrustProperty;
        bool telemetryThrustApiResolved;
        bool telemetryThrustApiFailed;
        bool telemetryThrustWarningLogged;

        // ------------------------------------------------------------------ public API

        public static void ComputeSize(out int w, out int h)
        {
            int maxTex = Mathf.Max(SystemInfo.maxTextureSize, 2048);
            w = Mathf.Clamp(Settings.Data.width, 320, Mathf.Min(maxTex, 7680)) & ~1;
            h = Mathf.Max(2, Mathf.RoundToInt(w * (float)Screen.height / Mathf.Max(1, Screen.width))) & ~1;
        }

        public string StatusText
        {
            get
            {
                if (finalizing) return "Finalizing video...";
                if (IsRecording)
                {
                    int sec = frameIndex / Mathf.Max(1, fps);
                    return "REC " + (sec / 60).ToString("00") + ":" + (sec % 60).ToString("00")
                         + " | frames " + frameIndex
                         + " | queue " + (writer != null ? writer.Queued : 0) + "/" + (writer != null ? writer.Capacity : 0);
                }
                if (!string.IsNullOrEmpty(LastError)) return "Error: " + LastError;
                if (!string.IsNullOrEmpty(OutputFolder)) return "Saved in: " + OutputFolder;
                return "Idle";
            }
        }

        public void Toggle()
        {
            if (IsRecording)
            {
                StopRecording();
                return;
            }
            string err;
            if (!StartRecording(out err)) Notify("ScreenRecord: " + err);
        }

        public bool StartRecording(out string error)
        {
            error = null;
            if (IsRecording) return true;
            if (finalizing) { error = "Previous recording is still being finalized"; return false; }
            if (Ffmpeg.ExePath == null) { error = "FFmpeg not found (install it or set ffmpegPath in settings.json; see README)"; return false; }
            if (!SystemInfo.supportsAsyncGPUReadback) { error = "AsyncGPUReadback not supported by this GPU/graphics API"; return false; }

            worldCam = GetWorldCamera();
            if (worldCam == null) { error = "World camera not found (are you in a world?)"; return false; }

            SettingsData s = Settings.Data;
            fps = Mathf.Clamp(s.fps, 1, 240);
            ComputeSize(out outW, out outH);
            uiMode = s.includeUI;
            EncoderChoice enc = Ffmpeg.Resolve(s.encoder);
            bool flip = uiMode ? s.flipUI : s.flipClean;

            string folder = System.IO.Path.Combine(Entrypoint.ModFolderPath, "Recordings",
                Sanitize(WorldName()), DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss"));
            try { Directory.CreateDirectory(folder); }
            catch (Exception e) { error = "Cannot create output folder: " + e.Message; return false; }

            string videoPath = System.IO.Path.Combine(folder, "video.mkv");
            string args = Ffmpeg.BuildArgs(enc, outW, outH, fps, (QualityLevel)s.quality,
                (EncoderPreset)s.encoderPreset, Mathf.Clamp(s.bitrateMbps, 0, 100), flip, videoPath);
            int frameBytes = outW * outH * 4;
            int maxQueueFrames = Mathf.Clamp(s.queueFrames, 3, 16);
            int capacity = Mathf.Clamp((256 * 1024 * 1024) / frameBytes, 3, maxQueueFrames);

            try
            {
                writer = new VideoWriter(Ffmpeg.ExePath, args, frameBytes, capacity,
                    System.IO.Path.Combine(folder, "ffmpeg.log"));
            }
            catch (Exception e)
            {
                error = "Cannot start FFmpeg: " + e.Message;
                return false;
            }

            csv = null;
            if (s.telemetry)
            {
                try
                {
                    csv = new StreamWriter(System.IO.Path.Combine(folder, "telemetry.csv"), false, new UTF8Encoding(false), 65536);
                    csv.WriteLine("frame,time_s,mass,thrust_sum,altitude,rotation_deg,rb2d_vx,rb2d_vy,fuel_mass_kg,fuel_capacity_kg,fuel_tank_count");
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[ScreenRecord] Telemetry CSV disabled: " + e.Message);
                }
            }

            rt = new RenderTexture(outW, outH, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };
            rt.Create();

            if (!uiMode)
            {
                GameObject go = new GameObject("ScreenRecord_Camera") { hideFlags = HideFlags.DontSave };
                recCam = go.AddComponent<Camera>();
                recCam.enabled = false;
                recCam.allowMSAA = false;
                recCam.allowHDR = false;
            }
            else if (!hotkeyBroken)
            {
                RecorderUI.SetVisible(false); // la fenêtre ne doit pas apparaître dans la vidéo ; F9 pour arrêter
            }

            inflight.Clear();
            drainError = null;
            frameIndex = 0;
            LastError = "";
            OutputFolder = folder;
            IsRecording = true;

            // Cœur de la cadence fixe : le temps de jeu avance de 1/fps par frame rendue,
            // quelle que soit la vitesse réelle -> la vidéo n'a jamais l'air ralentie.
            Time.captureFramerate = fps;

            StartCoroutine(CaptureLoop());
            return true;
        }

        public void StopRecording()
        {
            if (!IsRecording) return;
            IsRecording = false;
            Time.captureFramerate = 0;

            // Termine les lectures GPU en cours
            while (inflight.Count > 0) Drain(true);

            VideoWriter w = writer;
            writer = null;
            if (csv != null) { try { csv.Flush(); csv.Close(); } catch { } csv = null; }

            Cleanup();
            RecorderUI.SetVisible(true);

            if (w != null)
            {
                finalizing = true;
                Task.Run(() =>
                {
                    try { w.Finish(); }
                    finally { finalizing = false; }
                });
            }
            if (!string.IsNullOrEmpty(LastError)) Notify("ScreenRecord: " + LastError);
        }

        // ------------------------------------------------------------------ unity

        void Update()
        {
            if (hotkeyBroken) return;
            try
            {
                if (Input.GetKeyDown(KeyCode.F9)) Toggle();
            }
            catch
            {
                hotkeyBroken = true; // ancien Input Manager indisponible
            }
        }

        void OnDestroy()
        {
            if (IsRecording) StopRecording();
        }

        // ------------------------------------------------------------------ capture

        IEnumerator CaptureLoop()
        {
            WaitForEndOfFrame eof = new WaitForEndOfFrame();
            while (IsRecording)
            {
                yield return eof;
                if (!IsRecording) yield break;

                string err = CaptureFrame();
                if (err != null)
                {
                    LastError = err;
                    StopRecording();
                    yield break;
                }
            }
        }

        string CaptureFrame()
        {
            Drain(false);
            while (inflight.Count >= MaxInFlight) Drain(true);
            if (drainError != null) return drainError;
            if (writer == null || writer.Failed)
                return "FFmpeg failed: " + (writer != null ? writer.Error : "?") + " (see ffmpeg.log)";

            if (uiMode)
            {
                RenderWithUI();
            }
            else if (!RenderClean())
            {
                return "World camera lost";
            }

            inflight.Enqueue(AsyncGPUReadback.Request(rt, 0, TextureFormat.RGBA32));
            WriteTelemetry(frameIndex);
            frameIndex++;
            return null;
        }

        bool RenderClean()
        {
            if (worldCam == null || recCam == null) return false;
            SettingsData s = Settings.Data;

            recCam.CopyFrom(worldCam);
            Transform src = worldCam.transform;
            Transform dst = recCam.transform;
            dst.SetPositionAndRotation(src.position, src.rotation);
            dst.localScale = src.localScale;

            recCam.enabled = false;
            recCam.targetTexture = rt;
            recCam.rect = new Rect(0f, 0f, 1f, 1f);
            recCam.clearFlags = CameraClearFlags.Color;
            recCam.backgroundColor = Color.black;
            recCam.allowMSAA = false;
            recCam.allowHDR = false;

            int mask = worldCam.cullingMask;
            if (!s.showBackground)
            {
                int stars = LayerMask.GetMask("Stars");
                if (stars != 0) mask &= ~stars;
            }
            recCam.cullingMask = mask;

            filter.Hide(s.showBackground, s.showTerrain, s.showRockets);
            try { recCam.Render(); }
            finally { filter.Restore(); }
            return true;
        }

        void RenderWithUI()
        {
            int sw = Screen.width, sh = Screen.height;
            if (rtScreen == null || rtScreen.width != sw || rtScreen.height != sh)
            {
                if (rtScreen != null) { rtScreen.Release(); Object.Destroy(rtScreen); }
                rtScreen = new RenderTexture(sw, sh, 0, RenderTextureFormat.ARGB32);
                rtScreen.Create();
            }
            UnityEngine.ScreenCapture.CaptureScreenshotIntoRenderTexture(rtScreen);
            Graphics.Blit(rtScreen, rt); // mise à l'échelle vers la résolution choisie
        }

        // Récupère les lectures GPU terminées (dans l'ordre) et les envoie au writer
        void Drain(bool forceOldest)
        {
            while (inflight.Count > 0)
            {
                AsyncGPUReadbackRequest req = inflight.Peek();
                if (!req.done)
                {
                    if (!forceOldest) break;
                    req.WaitForCompletion();
                    forceOldest = false;
                }
                inflight.Dequeue();

                if (req.hasError) { drainError = "GPU readback failed"; continue; }
                if (writer == null) continue;

                byte[] buf = writer.Acquire(30000);
                if (buf == null) { drainError = "Encoder too slow or stopped (" + (writer.Failed ? writer.Error : "timeout") + ")"; continue; }
                req.GetData<byte>().CopyTo(buf);
                writer.Submit(buf);
            }
        }

        // ------------------------------------------------------------------ telemetry

        void WriteTelemetry(int frame)
        {
            if (csv == null) return;
            CultureInfo ci = CultureInfo.InvariantCulture;
            double t = frame / (double)fps;

            Rocket r = null;
            try { r = PlayerController.main.player.Value as Rocket; } catch { }
            if (r == null)
            {
                telemetryRocket = null;
                telemetryThrusters = null;
                telemetryResources = null;
                csv.Write(frame.ToString(ci));
                csv.Write(',');
                csv.Write(t.ToString("F4", ci));
                csv.WriteLine(",,,,,,,,,");
                return;
            }

            if (r != telemetryRocket || Time.unscaledTime >= nextTelemetryModuleRefresh)
            {
                telemetryRocket = r;
                telemetryThrusters = r.partHolder.GetModules<ThrustBase>();
                telemetryResources = r.partHolder.GetModules<ResourceModule>();
                nextTelemetryModuleRefresh = Time.unscaledTime + 2f;
            }

            float thrust = 0f;
            foreach (ThrustBase tb in telemetryThrusters)
            {
                if (tb != null && tb.ThrottleOut.Value != 0f && tb.isActiveAndEnabled)
                    thrust += GetThrustMagnitude(tb);
            }

            double altitude = r.location.Value.Radius - r.location.planet.Value.Radius;
            Vector2 v = r.rb2d.linearVelocity;
            double fuelMass = 0d;
            double fuelCapacity = 0d;
            int fuelTankCount = 0;
            foreach (ResourceModule resource in telemetryResources)
            {
                if (resource == null || resource.resourceType == null
                    || resource.resourceType.name.IndexOf("fuel", StringComparison.OrdinalIgnoreCase) < 0)
                    continue;

                if (resource.parent == null)
                {
                    fuelMass += resource.ResourceAmount * resource.resourceType.resourceMass;
                    fuelCapacity += resource.TotalResourceCapacity * resource.resourceType.resourceMass;
                    if (resource.children == null || resource.children.Count == 0)
                        fuelTankCount++;
                }
                else if (resource.children == null || resource.children.Count == 0)
                {
                    fuelTankCount++;
                }
            }

            csv.Write(frame.ToString(ci));
            csv.Write(',');
            csv.Write(t.ToString("F4", ci));
            csv.Write(',');
            csv.Write(r.rb2d.mass.ToString("R", ci));
            csv.Write(',');
            csv.Write(thrust.ToString("R", ci));
            csv.Write(',');
            csv.Write(altitude.ToString("R", ci));
            csv.Write(',');
            csv.Write(r.GetRotation().ToString("R", ci));
            csv.Write(',');
            csv.Write(v.x.ToString("R", ci));
            csv.Write(',');
            csv.Write(v.y.ToString("R", ci));
            csv.Write(',');
            csv.Write(fuelMass.ToString("R", ci));
            csv.Write(',');
            csv.Write(fuelCapacity.ToString("R", ci));
            csv.Write(',');
            csv.WriteLine(fuelTankCount.ToString(ci));
        }

        float GetThrustMagnitude(ThrustBase thruster)
        {
            if (telemetryThrustApiFailed) return 0f;

            if (!telemetryThrustApiResolved)
            {
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                Type type = thruster.GetType();
                telemetryThrustMethod = type.GetMethod("GetThrustForce", flags, null, Type.EmptyTypes, null)
                    ?? type.GetMethod("GetThrust", flags, null, Type.EmptyTypes, null);
                if (telemetryThrustMethod == null)
                {
                    telemetryThrustProperty = type.GetProperty("Thrust", flags);
                    if (telemetryThrustProperty != null && telemetryThrustProperty.GetIndexParameters().Length != 0)
                        telemetryThrustProperty = null;
                }
                telemetryThrustApiResolved = true;
            }

            try
            {
                object value = telemetryThrustMethod != null
                    ? telemetryThrustMethod.Invoke(thruster, null)
                    : (telemetryThrustProperty != null ? telemetryThrustProperty.GetValue(thruster, null) : null);

                if (value is Vector2) return ((Vector2)value).magnitude;
                if (value != null) return Convert.ToSingle(value, CultureInfo.InvariantCulture);
                throw new MissingMemberException("No supported thrust measurement API was found.");
            }
            catch (Exception e)
            {
                telemetryThrustApiFailed = true;
                if (!telemetryThrustWarningLogged)
                {
                    Exception cause = e is TargetInvocationException && e.InnerException != null ? e.InnerException : e;
                    Debug.LogWarning("[ScreenRecord] Could not read thrust telemetry: " + cause.Message);
                    telemetryThrustWarningLogged = true;
                }
                return 0f;
            }
        }

        // ------------------------------------------------------------------ helpers

        void Cleanup()
        {
            if (recCam != null) { Object.Destroy(recCam.gameObject); recCam = null; }
            if (rt != null) { rt.Release(); Object.Destroy(rt); rt = null; }
            if (rtScreen != null) { rtScreen.Release(); Object.Destroy(rtScreen); rtScreen = null; }
            telemetryRocket = null;
            telemetryThrusters = null;
            telemetryResources = null;
            nextTelemetryModuleRefresh = 0f;
            filter.Clear();
        }

        static Camera GetWorldCamera()
        {
            GameCamerasManager m = GameCamerasManager.main;
            return (m != null && m.world_Camera != null) ? m.world_Camera.camera : null;
        }

        static string WorldName()
        {
            WorldBaseManager wb = Base.worldBase;
            string n = (wb != null && wb.paths != null) ? wb.paths.worldName : null;
            return string.IsNullOrWhiteSpace(n) ? "Unknown" : n;
        }

        static string Sanitize(string name)
        {
            StringBuilder sb = new StringBuilder();
            char[] bad = System.IO.Path.GetInvalidFileNameChars();
            foreach (char c in name) if (Array.IndexOf(bad, c) < 0) sb.Append(c);
            return sb.Length == 0 ? "Unknown" : sb.ToString();
        }

        static void Notify(string msg)
        {
            try { MsgDrawer.main.Log(msg); } catch { Debug.Log("[ScreenRecord] " + msg); }
        }

        // ------------------------------------------------------------------ scene filter (cached)

        sealed class SceneFilter
        {
            readonly List<Renderer> background = new List<Renderer>();
            readonly List<Renderer> terrain = new List<Renderer>();
            readonly List<Renderer> rockets = new List<Renderer>();
            readonly List<Renderer> toggled = new List<Renderer>();
            int lastRocketCount = -1;
            float lastRefresh = -100f;

            public void Clear()
            {
                background.Clear(); terrain.Clear(); rockets.Clear(); toggled.Clear();
                lastRocketCount = -1; lastRefresh = -100f;
            }

            void RefreshIfNeeded()
            {
                // Peu coûteux : on ne relance le scan complet que si le nombre de fusées change
                // (séparation d'étage, débris...) ou toutes les 2 s.
                Rocket[] allRockets = Object.FindObjectsByType<Rocket>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                bool stale = allRockets.Length != lastRocketCount || Time.unscaledTime - lastRefresh > 2f;
                if (!stale) return;

                lastRocketCount = allRockets.Length;
                lastRefresh = Time.unscaledTime;
                background.Clear(); terrain.Clear(); rockets.Clear();

                Renderer[] all = Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                foreach (Renderer r in all)
                {
                    if (r == null) continue;
                    if (r.GetComponentInParent<RectTransform>() != null) continue; // éléments d'UI

                    GameObject go = r.gameObject;
                    if (r.GetComponentInParent<Rocket>() != null) { rockets.Add(r); continue; }

                    string layer = LayerMask.LayerToName(go.layer) ?? string.Empty;
                    if (IsBackground(go, layer)) background.Add(r);
                    else if (IsTerrain(go)) terrain.Add(r);
                }
            }

            // Même logique de détection que le mod ScreenCapture
            static bool IsBackground(GameObject go, string layerName)
            {
                return string.Equals(layerName, "Stars", StringComparison.OrdinalIgnoreCase)
                    || go.name.IndexOf("star", StringComparison.OrdinalIgnoreCase) >= 0
                    || go.GetComponent<Atmosphere>() != null
                    || go.name.IndexOf("atmosphere", StringComparison.OrdinalIgnoreCase) >= 0;
            }

            static bool IsTerrain(GameObject go)
            {
                return go.GetComponentInParent<StaticWorldObject>() != null
                    || go.GetComponentInParent<DynamicTerrain>() != null;
            }

            public void Hide(bool showBackground, bool showTerrain, bool showRockets)
            {
                toggled.Clear();
                if (showBackground && showTerrain && showRockets) return;
                RefreshIfNeeded();
                if (!showBackground) DisableAll(background);
                if (!showTerrain) DisableAll(terrain);
                if (!showRockets) DisableAll(rockets);
            }

            void DisableAll(List<Renderer> list)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    Renderer r = list[i];
                    if (r != null && r.enabled) { r.enabled = false; toggled.Add(r); }
                }
            }

            public void Restore()
            {
                for (int i = 0; i < toggled.Count; i++)
                    if (toggled[i] != null) toggled[i].enabled = true;
                toggled.Clear();
            }
        }
    }
}
