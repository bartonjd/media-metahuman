# Media Metahuman

Metadata editing for regular humans.

A portable Windows utility for editing MKV, MP4, M4A, M4B, and MP3 files. It uses the Windows desktop runtime and processes media locally through FFmpeg.

## Getting started

1. Download `MediaMetadataEditor.exe` from [Releases](https://github.com/bartonjd/media-metahuman/releases/latest).
2. In **Settings**, select **Set up FFmpeg**, then choose **Install with WinGet**. Windows asks for administrator approval, and the editor finds both tools after installation. If you already have FFmpeg, paste its `bin` folder path (including `%LOCALAPPDATA%` paths), use **Browse AppData**, or get a [Windows build](https://ffmpeg.org/download.html#build-windows).
3. Drop one file into Simple Mode. Choose **Advanced** to queue multiple files.

## Editing media

**Simple Mode** opens by default. Edit one file at a time in **Basic tags** and **Cover art**. Drop a JPG or PNG onto **Cover art** to add it, or confirm replacement if an image already exists. Use **Reset** to revert edits or close the file. Use **Settings** to switch dark mode on or off and choose an accent color. Icons follow the selected accent in light and dark mode. Switch to **Advanced** for the queue, full tag presets and track tools.

- **Tags** has audiobook, movie and TV, and music presets. Use **All tags** to see the fields read from the source or add a custom key. Hover over a truncated value to read it or click it to open the resizable editor.
- **Subtitles** accepts drag-and-drop files. A filename like `movie.en-US.srt` produces an English track. Duplicate names prompt you to replace the existing track, keep both, or skip the incoming track. Drag rows to change playback order.
- **Audio** lets you remove or restore audio tracks before saving. **Artwork** displays the selected cover at its original aspect ratio. Choose **Extract** to save it or **Replace** to select a new image. Confirm **Remove** to clear a cover in either mode. Use **Extract** on the subtitle tab to export a subtitle track.
- **Save copy** writes to a new filename. Select a compatible output format in the save dialog. The editor warns before lossy audio conversion. For an additional check, enable **Full decode on copy** in Advanced mode. This reads and decodes the entire output and can take several minutes on long books. In either mode, **Replace original** asks for confirmation, writes a temporary copy, compares the encoded audio and video with the source, decodes the output, then replaces the original and keeps a dated backup. Both save modes check the stream plan, packet counts, edited tag values, and chapter count.

MP3 does not carry subtitle tracks. MP4-family files use timed text for new text subtitles, which can drop formatting, and MKV can carry bitmap subtitles supported by FFmpeg. MP4 extended fields such as narrator use QuickTime mdta metadata alongside standard MP4 tags. Player support for extended fields varies. When saving, FFmpeg's support for a source's codec and container-specific features determines what can be carried forward.

## Screenshots

### Simple Mode

![Cover art with icon tabs and Replace, Extract and Remove controls](simple-cover.png)

![Editing a single audiobook in Basic tags](simple-tags.png)

### Advanced Mode

![Artwork preview with the queue and save options](advanced-cover.png)

![Audiobook metadata fields in Advanced Mode](advanced-tags.png)

## Build

Run `build.ps1` in Windows PowerShell with the 64-bit .NET Framework compiler installed. The output is a single x64 executable. The release includes a SHA-256 checksum for the unsigned binary.
