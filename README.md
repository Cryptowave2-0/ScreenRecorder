# ScreenRecord

ScreenRecord is a code mod for Spaceflight Simulator (SFS) on PC that records gameplay to video using FFmpeg. Choose between a clean in-game capture and a capture of the screen as displayed, configure the video output and encoder, and optionally save flight telemetry alongside each recording.

> [!CAUTION]
> **AI-Generated / Vibe-Coded Project:** Built primarily via AI prompting. Expect rough edges, unoptimized logic, and potential security gaps. Do not deploy to production or expose to sensitive data without manual review.

## Requirements

- Spaceflight Simulator v1.5.10.2 or newer on PC
- FFmpeg installed and available on `PATH`, or its executable path configured in `settings.json`

FFmpeg detection supports native Windows, macOS, and Linux executables. On Linux (including Arch), install FFmpeg with your package manager and leave `ffmpegPath` empty to use `PATH`, or set it to the executable, for example `"/usr/bin/ffmpeg"`. On macOS, a typical Homebrew path is `"/opt/homebrew/bin/ffmpeg"` (Apple Silicon) or `"/usr/local/bin/ffmpeg"` (Intel). On Windows, use the full path to `ffmpeg.exe` if it is not on `PATH`. The in-mod FFmpeg download option is Windows-only.

## Installation

Follow the [SFS Modding Guide's code mod installation instructions](https://kojamori.github.io/SFS-Modding-Guide/getting-started/installation/code-mods). Install the released `ScreenRecord.dll` in its own `ScreenRecord` mod folder. To update, replace the existing DLL with the one from the latest release.

## Using the mod

Open the mod window while in a world. Press **F9** to start or stop recording, or use **REC** and **STOP** in the window. The window also shows the current recording status and has an **Open folder** button.

Each recording is saved under `ScreenRecord/Recordings/<world>/<date-time>/` in the mod folder. The folder contains `video.mkv` and `ffmpeg.log`; when telemetry is enabled, it also contains `telemetry.csv`.

### Video and capture options

- **Width** sets the output width (320–7680 pixels); the height is calculated from the game window's aspect ratio.
- **FPS** sets the output frame rate (1–240).
- **Encoder** can be Auto, x264, NVIDIA NVENC, Intel QSV, or AMD AMF. Auto probes the available hardware encoders and falls back to x264.
- **Quality** offers Low, Medium, and High quality levels.
- **Encoder preset** balances encoding speed and compression. Fastest is a good starting point while playing.
- **Bitrate Mbps** accepts `0` for automatic bitrate or a value from `1` to `100`.
- **Queue buffers** controls the number of frames buffered for encoding (3–16). More buffers use more memory and can absorb brief encoder slowdowns.
- In clean mode, the **Background**, **Terrain**, and **Rockets** options control which of those visuals are included.
- **Include UI** records the screen as displayed instead of the clean in-game view. The vertical-flip settings are configurable separately for each capture mode.

### Telemetry

Telemetry is enabled by default and can be turned off in the mod window. When enabled, `telemetry.csv` records frame number and time, rocket mass, total thrust, altitude, rotation, 2D velocity, and aggregate fuel mass, capacity, and tank count. Telemetry values that are unavailable when no rocket is active are left empty.

### FFmpeg setup

The mod first checks a configured `ffmpegPath`, then its own `ffmpeg` folder, and finally `PATH`. Use **Re-detect** in the mod window after installing FFmpeg or changing its path. On Windows, **Download FFmpeg** installs a copy in the mod folder; on macOS and Linux, install FFmpeg with your system package manager.

## Contributing and support

Bug reports and contributions are welcome through the [project's GitHub repository](https://github.com/Cryptowave2-0/ScreenRecorder).

## Author and credits

Created by **planet_edit**. ScreenRecord uses [FFmpeg](https://ffmpeg.org/) to encode recordings.

## License

See the [LICENSE](LICENSE) file for details.
