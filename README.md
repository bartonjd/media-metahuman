# Media Metahuman

Metadata editing for regular humans.

A Windows utility for editing MKV, MP4, M4A, M4B, and MP3 files. Both editions process media locally through FFmpeg.

## Getting started

1. Choose the [standalone EXE](https://github.com/bartonjd/media-metahuman/releases/latest/download/MediaMetadataEditor.exe) to run directly or the [Windows x64 installer](https://github.com/bartonjd/media-metahuman/releases/latest/download/MediaMetahuman-x64.msi) for a Start menu shortcut and removal through Windows Settings. The installer runs for the current user. Both editions share your preferences and require FFmpeg and FFprobe.
2. In **Settings**, select **Set up FFmpeg**, then choose **Install with WinGet**. Windows asks for administrator approval, and the editor finds both tools after installation. If you already have FFmpeg, paste its `bin` folder path (including `%LOCALAPPDATA%` paths), use **Browse AppData**, or get a [Windows build](https://ffmpeg.org/download.html#build-windows).
3. Drop one file into Simple Mode. Choose **Advanced** to queue multiple files.

## Editing media

**Simple Mode** opens by default. Edit one file at a time in **Basic tags** and **Cover art**. Drop a JPG or PNG onto **Cover art** to add it, or confirm replacement if an image already exists. Use **Reset** to revert edits or close the file. **Settings → Appearance** groups the accent colors and theme options. New users follow the Windows app theme. Existing light or dark preferences are preserved.

### Batch editing

1. In **Advanced**, open at least two files. Use **Ctrl+click** to select individual queue entries or **Shift+click** for a range. You can also select files inside **Batch edit**.
2. Enter shared values and check the fields to apply. **Author / artist** writes the artist field. **Author tag** writes the separate author field. Drop a JPG or PNG on the cover button to add or replace the first cover.
3. Choose **Review changes**. Confirm to save separate `.edited` copies beside the originals. The editor preserves existing filenames, skips matching tag-only edits, and adds successful copies to the queue. Canceling leaves completed copies in place.

Batch saves check other source tags reported by FFprobe, excluding technical container fields such as the encoder, brand and duration. They also check chapter titles and timing. Files that fail verification are reported and skipped. Proprietary metadata that FFmpeg cannot read may not survive a remux. Always keep the originals.

![Selecting shared fields and files in Advanced mode](batch-edit.png)

### Editing tools

- **Queue** shows a cover thumbnail when available, a media type badge and the file format. Drag a file to the insertion line to reorder the queue without opening it. With the sidebar queue focused, **Alt+Up** and **Alt+Down** move the selected file. Advanced Mode shows the tabs that apply to the selected file. Use **Ctrl+Tab** to cycle through them.
- **Edits** have an accent mark beside the field name. Hover over the name to see the original value. Click the mark or press **Alt+Backspace** on a selected row to restore that field. Use **Ctrl+Z** and **Ctrl+Y** or the **Reset** menu to undo and redo. The last 50 steps are held in memory for the current file. Opening another file, saving successfully or disabling **Settings → Undo history** clears that history.
- **Review changes** shows the destination, old and new field values, chapter edits and track changes before saving. Choose **Back to editing** to keep working. Replacing a file requires checking the acknowledgment box.
- **Save progress** shows the current step and an estimated time remaining when timing data is available. Estimates can change as the editor moves from writing to verification.
- **Chapters** appears in Advanced Mode when the file has chapters. Select a chapter and edit its title below the list. Press **Enter** to advance or **Restore title** to undo the selected edit. Changes stay pending until you save. The editor checks the saved titles and timing. It does not add, remove or retime chapters.
- **Tags** has audiobook, movie and TV, and music presets. Use **All tags** to see the fields read from the source or add a custom key. Hover over a truncated value to read it or click it to open the resizable editor.
- **Subtitles** accepts drag-and-drop files. A filename like `movie.en-US.srt` produces an English track. Duplicate names prompt you to replace the existing track, keep both, or skip the incoming track. Drag rows to change playback order.
- **Audio** lets you remove or restore audio tracks before saving. **Artwork** displays the selected cover at its original aspect ratio. Choose **Extract** to save it or **Replace** to select a new image. Confirm **Remove** to clear a cover in either mode. Use **Extract** on the subtitle tab to export a subtitle track.
- **Save copy** writes to a new filename. Select a compatible output format in the save dialog. The editor warns before lossy audio conversion. For an additional check, enable **Full decode on copy** in Advanced mode. This reads and decodes the entire output and can take several minutes on long books. In either mode, **Replace original** asks for confirmation, writes a temporary copy, compares the encoded audio and video with the source, decodes the output, then replaces the original and keeps a dated backup. Both save modes check the stream plan, packet counts, edited tag values, and chapter count.

MP3 does not carry subtitle tracks. MP4-family files use timed text for new text subtitles, which can drop formatting, and MKV can carry bitmap subtitles supported by FFmpeg. MP4 extended fields such as narrator use QuickTime mdta metadata alongside standard MP4 tags. Player support for extended fields varies. When saving, FFmpeg's support for a source's codec and container-specific features determines what can be carried forward.

## Screenshots

These screenshots show v1.0.8 in light and dark mode. The main media title uses Rosario Bold, embedded under the [SIL Open Font License](Rosario-OFL.txt).

### Simple Mode

![Simple Mode in light mode with the audiobook title, M4B format chip and editable tags](simple-tags.png)

![Simple Mode in dark mode with cover preview and Replace, Extract and Remove controls](simple-cover.png)

### Advanced Mode

![Advanced Mode in light mode with the audiobook tag preset and a mixed media queue](advanced-tags.png)

![Advanced Mode in dark mode with chapter timestamps, an edited title and Restore title](advanced-chapters.png)

![Advanced Mode in dark mode with artwork, queue thumbnails and save options](advanced-cover.png)

## Build

Run `build.ps1` in Windows PowerShell with the 64-bit .NET Framework compiler installed for a standalone build. To build both editions, install WiX Toolset 4 and run `.\package.ps1` with `wix` on PATH, or supply `-WixDll` with the path to `wix.dll` and a compatible .NET runtime. The script reads the version from `AssemblyInfo.cs` and writes the EXE, MSI and one SHA-256 checksum per download to `release\v<version>`. Publish those four files. Both downloads are unsigned.
