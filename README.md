# ScreenRecord



## Requirements and Dependencies
- SFS v1.6.00.16 on PC 
- FFmpeg available on `PATH`, or its executable path set as `ffmpegPath` in `settings.json`

FFmpeg detection works with native Windows, macOS, and Linux executables. On Linux (including Arch)
install FFmpeg with your package manager and leave `ffmpegPath` empty to use `PATH`, or set it to
the executable, for example `"/usr/bin/ffmpeg"`. On macOS, a typical Homebrew path is
`"/opt/homebrew/bin/ffmpeg"` (Apple Silicon) or `"/usr/local/bin/ffmpeg"` (Intel). On Windows,
use the full path to `ffmpeg.exe` if it is not on `PATH`. The in-mod download option is Windows-only.

## Features and Usage

- Press **F9** or use **REC / STOP** in the mod window to record.
- Choose the output width and frame rate. The output height follows the game window's aspect ratio.
- **Auto** selects a tested hardware encoder when available; otherwise it falls back to x264.
- **Encoder preset** trades encode speed for compression. Fastest is the recommended starting point while gaming.
- **Bitrate Mbps** accepts `0` for automatic bitrate or a value from `1` to `100`.
- **Queue buffers** controls how many encoded frames can be buffered (3-16). Larger values can absorb short encoder slowdowns, at the cost of memory.
- Telemetry can be disabled. When enabled, `telemetry.csv` includes frame timing, rocket mass, thrust, altitude, velocity, aggregate fuel mass/capacity, and fuel tank count.

Updates use the game's built-in mod updater. Publish a GitHub release with the built DLL attached as `ScreenRecord.dll`; the updater checks the release hash, prompts before installing, and offers to restart the game when the update is complete.

## Installation

[Code Mod Installation Guide | SFS Modding Guide](https://kojamori.github.io/SFS-Modding-Guide/getting-started/installation/code-mods)

## Social Media

### Forum Post

TBD

## Authorship and Credits

TBD

# Contributing

TBD

# License

See the [LICENSE](LICENSE) file for details.
# ScreenRecorder
