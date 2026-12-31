# Media Metahuman

Metadata editing for regular humans.

A portable Windows utility for editing MKV, MP4, M4A, M4B, and MP3 files. It uses the Windows desktop runtime and processes media locally through FFmpeg.

## Getting started

1. Download `MediaMetadataEditor.exe` from [Releases](../../releases/latest).
2. Open **Set up FFmpeg** and choose **Install with WinGet**. Windows asks for administrator approval, and the editor finds both tools after installation. If you already have FFmpeg, paste its `bin` folder path (including `%LOCALAPPDATA%` paths), use **Browse AppData**, or get a [Windows build](https://ffmpeg.org/download.html#build-windows).
3. Open the editor and drop media files onto the window. Use the left-hand queue to switch files.

## Editing media

**Simple Mode** opens by default. Edit one file at a time in **Basic tags** and **Cover art**. Drop a JPG or PNG onto **Cover art** to add it, or confirm replacement if an image already exists. Choose **Advanced** for the queue, full tag presets, track tools, and original-replacement options.

- **Tags** has audiobook, movie and TV, and music presets. Use **All tags** to see the fields read from the source or add a custom key. Double-click a cell to edit longer text.
- **Subtitles** accepts drag-and-drop files. A filename like `movie.en-US.srt` produces an English track. Duplicate names prompt you to replace the existing track, keep both, or skip the incoming track. Drag rows to change playback order.
- **Audio** lets you remove or restore audio tracks before saving. **Artwork** exports embedded images. Use **Extract** on the subtitle tab to export a subtitle track.
- **Save copy** writes to a new filename. **Replace original** compares the encoded audio and video with the source, decodes the output, then replaces the original and keeps a dated backup. Both save modes check the stream plan, packet counts, edited tag values, and chapter count.

MP3 does not carry subtitle tracks. MP4-family files use timed text for new text subtitles, which can drop formatting, and MKV can carry bitmap subtitles supported by FFmpeg. MP4 extended fields such as narrator use QuickTime mdta metadata alongside standard MP4 tags. Player support for extended fields varies. Saving remuxes the file, so FFmpeg's support for a source's codec and container-specific features determines what can be carried forward.

## Screenshots

![The drop area and file queue](welcome.png)

![Subtitles, with track order and extraction controls](subtitles.png)

![Audiobook tags and save options](audiobook.png)

![Compact layout at 225% Windows scaling](compact.png)

## Build

Run `build.ps1` in Windows PowerShell with the 64-bit .NET Framework compiler installed. The output is a single x64 executable. The release includes a SHA-256 checksum for the unsigned binary.


