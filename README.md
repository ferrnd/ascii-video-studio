# ASCII

**ASCII** is a tiny app that turns videos, GIFs and images into colored ASCII art and exports the result as MP4, GIF or PNG. It is one **~130 KB** `.exe` with no installer. The same file runs on Windows 7, 8, 10 and 11, and on Linux.

![The app playing a video as ASCII](docs/app.jpg)

![ASCII output: red hands with the background removed, a vivid eye, a blue ASCII close-up and Matrix green](docs/styles2.jpg)

![Two hands reaching for each other, rendered as colored ASCII](docs/hands.jpg)

## What it does

- Open a video, an animated GIF or an image (PNG, JPEG, BMP, TIFF), or drag one onto the window, and it shows as colored ASCII. GIFs play like videos.
- Images export as PNG. Videos and GIFs can also export as an animated GIF (videos at up to 15 fps).
- **Columns**: how many characters wide the picture is (60–320).
- **Style**: vivid color, original color, Matrix green, black & white, or **Custom** (a two-color ink); every style can use your own characters, with an optional glow behind the letters.
- **Seek bar**: jump anywhere in the video.
- A black Windows XP look with a terminal-style preview, drawn by the app itself so it looks the same everywhere.
- **Background**: keep it, remove it, or replace it with a solid color. This works on plain backgrounds; the background color is detected from the video borders.
- **Recolor subject**: paint the subject any color while keeping its light and shadow.
- **Duration**: 10 s, 30 s, 1 min, 2 min, 5 min, 10 min, or the whole video.
- **Include audio**: choose whether the exported MP4 keeps the original sound.
- **Speed**: 0.25x to 3x, for videos and GIFs. The preview and the export both use it. At other speeds than 1x the Windows exporter leaves the audio out; with FFmpeg and on the web the audio is sped up or slowed down too.
- **Format**: MP4 (H.264 video, AAC audio) or GIF animation.

Every new video starts from the default settings. Click the picture or press Space to pause.

## Try it online

**[ascii-video-studio-seven.vercel.app](https://ascii-video-studio-seven.vercel.app)** is the same app in the browser. Videos never leave your computer. The web version records video in real time (MP4 in Chrome and Edge, WebM elsewhere) and also exports GIFs.

## Download

Get `ASCII.exe` from the [Releases](../../releases) page.

**Windows 7, 8, 8.1, 10 and 11**: run it. It needs .NET Framework 4, which Windows 8 and later include and Windows 7 gets from Windows Update. On "N" editions of Windows, install the Media Feature Pack or put `ffmpeg.exe` next to the app.

**Linux**: install Mono and FFmpeg, then run the same file with Mono:

```sh
sudo apt install mono-complete ffmpeg     # Debian, Ubuntu, Mint
sudo dnf install mono-complete ffmpeg     # Fedora
sudo pacman -S mono ffmpeg                # Arch
mono ASCII.exe
```

## How it works

- On Windows, videos are decoded and encoded with **Media Foundation**, which ships with Windows. The GPU's video decoder is used when one is available, so the app carries no codecs. Windows 7 has no GPU video path for apps like this one, so it decodes on the CPU, and exports larger than 1920×1088 are scaled down to fit its H.264 encoder.
- On Linux (and on Windows when Media Foundation can't open a file), the app runs the **ffmpeg** command and passes raw frames through pipes.
- Frames are decoded at 960 px wide and averaged down to one color per character cell. Each cell gets a glyph chosen by brightness, after a per-frame contrast stretch, painted over a soft glow of its own color.
- Playback runs on a background thread and skips late frames, so the window stays responsive even with 4K files.

## Building

The app is compiled with the C# compiler that comes with Windows (.NET Framework 4.x), so there is nothing to install:

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

The build writes `dist\ASCII.exe`.

| File | What it is |
| --- | --- |
| `src/MainForm.cs` | The window and its controls |
| `src/Player.cs` | Background playback thread |
| `src/AsciiRenderer.cs` | Frame → ASCII image |
| `src/VideoSource.cs` | Picks Media Foundation or FFmpeg |
| `src/VideoIO.cs` | Video reading and MP4 writing (Media Foundation) |
| `src/Export.cs` | MP4 export (Media Foundation) |
| `src/FFmpeg.cs` | Video reading and MP4 export through ffmpeg |
| `src/Gif.cs` | Animated GIF playback and GIF export |
| `src/MediaFoundation.cs` | Media Foundation interop |
| `web/index.html` | The web version, in one file |
| `tools/make_icon.py` | Draws the app icon |

## Credits

The preview images were made from free [Pexels](https://www.pexels.com) stock footage.

## License

[MIT](LICENSE)
