using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;

namespace ScreenRecord
{
    // Envoie les frames RGBA brutes à FFmpeg depuis un thread séparé.
    // Le nombre de buffers est borné : si FFmpeg ne suit pas, Acquire() bloque le thread principal
    // (le jeu ralentit, mais aucune frame n'est perdue et la mémoire reste bornée).
    public sealed class VideoWriter
    {
        readonly Process proc;
        readonly Stream stdin;
        readonly Thread thread;
        readonly BlockingCollection<byte[]> queue = new BlockingCollection<byte[]>();
        readonly ConcurrentQueue<byte[]> pool = new ConcurrentQueue<byte[]>();
        readonly SemaphoreSlim free;
        readonly int frameBytes;
        readonly StringBuilder log = new StringBuilder();
        readonly string logPath;

        public volatile bool Failed;
        public volatile string Error;
        public int Capacity { get; private set; }
        public int Queued { get { return queue.Count; } }
        public int FramesWritten;

        public VideoWriter(string exe, string args, int frameBytes, int capacity, string logPath)
        {
            this.frameBytes = frameBytes;
            this.logPath = logPath;
            Capacity = capacity;
            free = new SemaphoreSlim(capacity, capacity);

            ProcessStartInfo psi = new ProcessStartInfo(exe, args)
            {
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            log.AppendLine("> " + exe + " " + args);
            proc = Process.Start(psi);
            proc.ErrorDataReceived += (s, e) =>
            {
                if (e.Data != null) lock (log) log.AppendLine(e.Data);
            };
            proc.BeginErrorReadLine();
            stdin = proc.StandardInput.BaseStream;

            thread = new Thread(WriteLoop) { IsBackground = true, Name = "ScreenRecord writer" };
            thread.Start();
        }

        // Appelé depuis le thread principal. Retourne null en cas d'échec/timeout.
        public byte[] Acquire(int timeoutMs)
        {
            if (Failed) return null;
            if (!free.Wait(timeoutMs)) return null;
            byte[] b;
            if (!pool.TryDequeue(out b)) b = new byte[frameBytes];
            return b;
        }

        public void Submit(byte[] buffer)
        {
            queue.Add(buffer);
        }

        void WriteLoop()
        {
            foreach (byte[] b in queue.GetConsumingEnumerable())
            {
                try
                {
                    if (!Failed)
                    {
                        stdin.Write(b, 0, b.Length);
                        Interlocked.Increment(ref FramesWritten);
                    }
                }
                catch (Exception e)
                {
                    Failed = true;
                    Error = e.Message;
                }
                finally
                {
                    pool.Enqueue(b);
                    free.Release();
                }
            }
            try { stdin.Flush(); } catch { }
            try { stdin.Close(); } catch { }
        }

        // À appeler depuis un thread d'arrière-plan : attend la fin de l'encodage.
        public void Finish()
        {
            queue.CompleteAdding();
            thread.Join(120000);
            try
            {
                if (!proc.WaitForExit(60000)) proc.Kill();
                lock (log) log.AppendLine("exit code: " + proc.ExitCode);
            }
            catch { }
            lock (log)
            {
                try { File.WriteAllText(logPath, log.ToString()); } catch { }
            }
            try { proc.Dispose(); } catch { }
        }
    }
}
