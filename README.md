# ASCII Video Studio

A tiny native Windows app that turns videos into colored ASCII art and exports the result as MP4. It is one **~60 KB** `.exe` with no installer and no dependencies.

![The app playing a video as ASCII](docs/screenshot.jpg)

![ASCII output: recolored hands with the background removed, and a close-up of an eye](docs/preview.jpg)

## What it does

- Open a video, or drag one onto the window, and it plays as colored ASCII.
- **Columns**: how many characters wide the picture is (60–320).
- **Style**: vivid color, original color, Matrix green, or black & white, with an optional glow behind the letters.
- **Background**: keep it, remove it, or replace it with a solid color. This works on plain backgrounds; the background color is detected from the video borders.
- **Recolor subject**: paint the subject any color while keeping its light and shadow.
- **Duration**: 10 s, 30 s, 1 min, 2 min, 5 min, 10 min, or the whole video.
- **Include audio**: choose whether the exported MP4 keeps the original sound.
- **Export MP4**: H.264 video, AAC audio.

Every new video starts from the default settings. Click the picture or press Space to pause.

## Download

Get `AsciiVideoStudio.exe` from the [Releases](../../releases) page and run it. It needs Windows 10 or 11.

## How it works

- Videos are decoded and encoded with **Media Foundation**, which ships with Windows. The GPU's video decoder is used when one is available, so the app carries no codecs.
- Frames are decoded at 960 px wide and averaged down to one color per character cell. Each cell gets a glyph chosen by brightness, after a per-frame contrast stretch, painted over a soft glow of its own color.
- Playback runs on a background thread and skips late frames, so the window stays responsive even with 4K files.

## Building

The app is compiled with the C# compiler that comes with Windows (.NET Framework 4.x), so there is nothing to install:

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

The build writes `dist\AsciiVideoStudio.exe`.

| File | What it is |
| --- | --- |
| `src/MainForm.cs` | The window and its controls |
| `src/Player.cs` | Background playback thread |
| `src/AsciiRenderer.cs` | Frame → ASCII image |
| `src/VideoIO.cs` | Video reading and MP4 writing |
| `src/MediaFoundation.cs` | Media Foundation interop |
| `tools/make_icon.py` | Draws the app icon |

## Credits

The preview images were made from free [Pexels](https://www.pexels.com) stock footage.

## License

[MIT](LICENSE)
