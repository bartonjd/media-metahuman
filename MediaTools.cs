using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace MediaMetadataEditor
{
    internal sealed class Track
    {
        public int Index;
        public string Kind, Codec, Name, Language, External, AttachmentName, Mime;
        public bool ChapterCarrier;
        public Media ArtworkSource;
        public long Packets = -1;
        public bool Cover, Removed;
        public string[] Flags = new string[0];
        public Track Copy()
        {
            var copy=(Track)MemberwiseClone();
            copy.Flags=(string[])Flags.Clone();
            return copy;
        }
        public override string ToString()
        {
            string name = String.IsNullOrWhiteSpace(Name) ? (Kind == "subtitle" ? LanguageNames.Display(Language) : "") : Name;
            if (String.IsNullOrWhiteSpace(name)) name = Kind == "audio" ? "Audio " + (Index + 1) : "Subtitle " + (Index + 1);
            return name + "    ·    " + Codec + (External != null ? "    ·    new" : "") +
                (Flags.Contains("default") ? "    ·    default" : "") + (Flags.Contains("forced") ? "    ·    forced" : "");
        }
    }

    internal sealed class Chapter
    {
        public double Start, End;
        public string Original, Title;
        public bool Changed { get { return Title != Original; } }
    }

    internal sealed class Media
    {
        public string Path;
        public double Duration;
        public readonly List<Chapter> ChapterList = new List<Chapter>();
        public int Chapters { get { return ChapterList.Count; } }
        public long Length;
        public DateTime WriteTime;
        public List<Track> Tracks = new List<Track>();
        public Dictionary<string, string> Tags = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    internal static class LanguageNames
    {
        private static readonly CultureInfo[] Cultures = CultureInfo.GetCultures(CultureTypes.NeutralCultures)
            .Where(c => c.Name.Length == 2).ToArray();
        private static readonly Dictionary<string, string> Aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            {"fre","fra"},{"ger","deu"},{"chi","zho"},{"dut","nld"},{"cze","ces"},{"gre","ell"},
            {"rum","ron"},{"slo","slk"},{"per","fas"},{"baq","eus"},{"wel","cym"},{"alb","sqi"},
            {"arm","hye"},{"geo","kat"},{"ice","isl"},{"mac","mkd"},{"may","msa"},{"tib","bod"}
        };
        private static CultureInfo Find(string code)
        {
            if (String.IsNullOrWhiteSpace(code)) return null;
            code = code.Split('-')[0];
            if (Aliases.ContainsKey(code)) code = Aliases[code];
            return Cultures.FirstOrDefault(c => c.Name.Equals(code, StringComparison.OrdinalIgnoreCase) ||
                c.ThreeLetterISOLanguageName.Equals(code, StringComparison.OrdinalIgnoreCase));
        }
        public static string Display(string code)
        {
            var culture = Find(code);
            return culture == null ? (code == "und" ? "" : code) : culture.EnglishName;
        }
        public static string Iso(string code)
        {
            var culture = Find(code);
            return culture == null ? "und" : culture.ThreeLetterISOLanguageName;
        }
        public static string FromFile(string path)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            var tokens = Regex.Split(name, @"[. _\[\]()]+").Where(t => t.Length > 0).ToList();
            while (tokens.Count > 0 && Regex.IsMatch(tokens.Last(), @"^(forced|sdh|cc|hi|default|signs)$", RegexOptions.IgnoreCase))
                tokens.RemoveAt(tokens.Count - 1);
            for (int i = tokens.Count - 1; i >= 0; i--)
            {
                string token = tokens[i];
                if ((i == tokens.Count - 1 || Regex.IsMatch(token, @"^[a-z]{2,3}-[a-z]{2,4}(-[a-z]{2})?$", RegexOptions.IgnoreCase)) &&
                    Regex.IsMatch(token, @"^[a-z]{2,3}(-[a-z]{2,4})?(-[a-z]{2})?$", RegexOptions.IgnoreCase) && Find(token) != null)
                    return Iso(token);
            }
            var suffix = Regex.Match(name, @"-(?<language>[a-z]{2,3})(?:-(?:[A-Z]{2}|[A-Z][a-z]{3}))?$");
            return suffix.Success ? Iso(suffix.Groups["language"].Value) : "und";
        }
    }

    internal sealed class FfmpegNotFoundException : InvalidOperationException
    {
        public FfmpegNotFoundException() : base("FFmpeg and FFprobe were not found together.") { }
    }

    internal sealed class MediaTools
    {
        public readonly string Ffmpeg, Ffprobe;
        public static readonly string[] MediaExtensions = { ".mkv", ".mp4", ".m4a", ".m4b", ".mp3" };
        public static readonly string[] SubtitleExtensions = { ".srt", ".ass", ".ssa", ".vtt", ".sub", ".idx", ".sup", ".smi", ".ttml", ".dfxp", ".scc", ".stl" };
        public static readonly HashSet<string> NativeMp4Tags = new HashSet<string>(
            ("title artist album_artist composer album date encoder comment genre copyright grouping lyrics description synopsis " +
             "show episode_id network season_number episode_sort media_type hd_video compilation track disc").Split(' '),
            StringComparer.OrdinalIgnoreCase);

        public MediaTools(string directory)
        {
            string found = FindDirectory(directory);
            if (found == null) throw new FfmpegNotFoundException();
            Ffmpeg = System.IO.Path.Combine(found, "ffmpeg.exe");
            Ffprobe = System.IO.Path.Combine(found, "ffprobe.exe");
        }

        internal static bool HasTools(string folder)
        {
            return !String.IsNullOrEmpty(folder) && File.Exists(Path.Combine(folder, "ffmpeg.exe")) &&
                File.Exists(Path.Combine(folder, "ffprobe.exe"));
        }

        internal static string FindDirectory(string preferred)
        {
            if (HasTools(preferred)) return preferred;
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            var packageRoots = new[] { Path.Combine(programFiles, "WinGet"), Path.Combine(local, "Microsoft", "WinGet") };
            var candidates = new[] { AppDomain.CurrentDomain.BaseDirectory }
                .Concat(packageRoots.Select(root => Path.Combine(root, "Links")))
                .Concat(packageRoots.SelectMany(root => PackageBins(Path.Combine(root, "Packages"), 3)))
                .Concat(ReadPath(EnvironmentVariableTarget.Process))
                .Concat(ReadPath(EnvironmentVariableTarget.User))
                .Concat(ReadPath(EnvironmentVariableTarget.Machine));
            return candidates.FirstOrDefault(HasTools);
        }

        private static IEnumerable<string> ReadPath(EnvironmentVariableTarget target)
        {
            return (Environment.GetEnvironmentVariable("PATH", target) ?? "").Split(';')
                .Select(part => Environment.ExpandEnvironmentVariables(part.Trim().Trim('"')))
                .Where(part => Path.IsPathRooted(part));
        }

        private static IEnumerable<string> PackageBins(string root, int depth)
        {
            string[] directories;
            try { directories = Directory.GetDirectories(root, depth == 3 ? "Gyan.FFmpeg*" : "*"); }
            catch (IOException) { yield break; }
            catch (UnauthorizedAccessException) { yield break; }
            foreach (string directory in directories)
            {
                yield return directory;
                if (depth > 1)
                    foreach (string nested in PackageBins(directory, depth - 1)) yield return nested;
            }
        }

        public static string Quote(string value)
        {
            if (value.Length > 0 && !Regex.IsMatch(value, "[\\s\"]")) return value;
            return "\"" + Regex.Replace(value, "(\\\\*)\"|(\\\\+)$", m =>
                m.Groups[1].Success ? m.Groups[1].Value + m.Groups[1].Value + "\\\"" : m.Value + m.Value) + "\"";
        }

        internal static string Run(string executable, IEnumerable<string> args, CancellationToken cancel, Action<double> elapsed = null)
        {
            cancel.ThrowIfCancellationRequested();
            if (elapsed != null) args = new[]{"-nostats","-progress","pipe:1"}.Concat(args);
            using (var process = new Process())
            {
                process.StartInfo = new ProcessStartInfo(executable, String.Join(" ", args.Select(Quote)))
                {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true,
                    RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
                    WorkingDirectory = System.IO.Path.GetDirectoryName(executable)
                };
                process.Start();
                using (cancel.Register(() => { try { if (!process.HasExited) process.Kill(); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } }))
                {
                    var stderr = process.StandardError.ReadToEndAsync();
                    string output;
                    if (elapsed == null) output = process.StandardOutput.ReadToEnd();
                    else
                    {
                        // Only used with file, null and streamhash outputs. Keep hash records
                        // separate from FFmpeg's key=value progress lines.
                        var records = new StringBuilder();
                        string line;
                        while ((line = process.StandardOutput.ReadLine()) != null)
                        {
                            long micros;
                            if (line.StartsWith("out_time_us=", StringComparison.Ordinal) &&
                                long.TryParse(line.Substring(12), out micros)) elapsed(micros / 1000000.0);
                            else if (!Regex.IsMatch(line, @"^[a-zA-Z_0-9]+=")) records.AppendLine(line);
                        }
                        output = records.ToString();
                    }
                    process.WaitForExit();
                    string error = stderr.GetAwaiter().GetResult().Trim();
                    cancel.ThrowIfCancellationRequested();
                    if (process.ExitCode != 0 || error.Length > 0)
                        throw new InvalidOperationException(error.Length > 0 ? error : "Media tool exited with code " + process.ExitCode + ".");
                    return output;
                }
            }
        }

        private static Dictionary<string, object> Object(object value)
        {
            return value as Dictionary<string, object> ?? new Dictionary<string, object>();
        }
        private static object Get(Dictionary<string, object> parent, string key)
        {
            object value;
            return parent.TryGetValue(key, out value) ? value : null;
        }
        private static string Str(Dictionary<string, object> parent, string key)
        {
            return Convert.ToString(Get(parent, key), CultureInfo.InvariantCulture) ?? "";
        }

        public Media Probe(string path, bool packets, CancellationToken cancel)
        {
            var file = new FileInfo(path);
            if (!file.Exists) throw new FileNotFoundException("The media file is missing.", path);
            var media = new Media { Path = path, Length = file.Length, WriteTime = file.LastWriteTimeUtc };
            var args = new List<string> { "-v", "error", "-show_format", "-show_streams", "-show_chapters", "-of", "json" };
            if (packets) args.Add("-count_packets");
            args.Add(path);
            var json = new JavaScriptSerializer { MaxJsonLength = Int32.MaxValue };
            var root = Object(json.DeserializeObject(Run(Ffprobe, args, cancel)));
            var format = Object(Get(root, "format"));
            double.TryParse(Str(format, "duration"), NumberStyles.Float, CultureInfo.InvariantCulture, out media.Duration);
            foreach (var entry in Get(root, "chapters") as object[] ?? new object[0])
            {
                var chapter = Object(entry);
                string title = Str(new Dictionary<string,object>(Object(Get(chapter,"tags")),StringComparer.OrdinalIgnoreCase),"title");
                var item = new Chapter { Original = title, Title = title };
                double.TryParse(Str(chapter,"start_time"), NumberStyles.Float, CultureInfo.InvariantCulture, out item.Start);
                double.TryParse(Str(chapter,"end_time"), NumberStyles.Float, CultureInfo.InvariantCulture, out item.End);
                media.ChapterList.Add(item);
            }
            foreach (var tag in Object(Get(format, "tags"))) media.Tags[tag.Key] = Convert.ToString(tag.Value, CultureInfo.InvariantCulture);
            foreach (var value in Get(root, "streams") as object[] ?? new object[0])
            {
                var row = Object(value);
                var flags = Object(Get(row, "disposition"));
                var tags = new Dictionary<string, object>(Object(Get(row, "tags")), StringComparer.OrdinalIgnoreCase);
                string kind = Str(row, "codec_type");
                string codec = Str(row, "codec_name");
                string name = Str(tags, "title");
                if (String.IsNullOrWhiteSpace(name))
                {
                    string handler = Str(tags, "handler_name");
                    if (!Regex.IsMatch(handler, @"^(SubtitleHandler|SoundHandler|VideoHandler|DataHandler|.* Subtitle Media Handler|Timed Text)$", RegexOptions.IgnoreCase))
                        name = handler;
                }
                string mime = Str(tags, "mimetype");
                var track = new Track
                {
                    Index = Convert.ToInt32(Get(row, "index"), CultureInfo.InvariantCulture), Kind = kind, Codec = codec,
                    Name = kind == "attachment" || Str(flags, "attached_pic") == "1" ? Str(tags, "filename") : name, Language = Str(tags, "language"),
                    AttachmentName = Str(tags, "filename"), Mime = mime,
                    ChapterCarrier = kind == "data" && codec == "bin_data" && Str(row, "codec_tag_string") == "text" && media.Chapters > 0,
                    Cover = Str(flags, "attached_pic") == "1" || (kind == "attachment" && mime.StartsWith("image/", StringComparison.OrdinalIgnoreCase)),
                    Flags = flags.Where(f => Convert.ToString(f.Value, CultureInfo.InvariantCulture) == "1").Select(f => f.Key).ToArray()
                };
                long packetCount;
                if (Int64.TryParse(Str(row, "nb_read_packets"), out packetCount)) track.Packets = packetCount;
                media.Tracks.Add(track);
            }
            AssertUnchanged(media);
            return media;
        }

        public Track ReadArtwork(string path, CancellationToken cancel)
        {
            var image = Probe(path, true, cancel);
            var track = image.Tracks.Count == 1 ? image.Tracks[0] : null;
            if (track == null || track.Kind != "video" || track.Packets != 1 ||
                (track.Codec != "mjpeg" && track.Codec != "png"))
                throw new InvalidOperationException("Choose a JPEG or PNG image with one frame.");

            Run(Ffmpeg, new[] { "-nostdin", "-v", "error", "-xerror", "-err_detect", "explode", "-i", path,
                "-map", "0:" + track.Index, "-f", "null", "NUL" }, cancel);
            AssertUnchanged(image);
            track.Cover = true;
            track.Name = track.AttachmentName = Path.GetFileName(path);
            track.Mime = track.Codec == "mjpeg" ? "image/jpeg" : "image/png";
            track.External = path;
            track.ArtworkSource = image;
            track.Flags = new[] { "attached_pic" };
            return track;
        }

        public static void AssertUnchanged(Media media)
        {
            var file = new FileInfo(media.Path);
            if (!file.Exists || file.Length != media.Length || file.LastWriteTimeUtc != media.WriteTime)
                throw new IOException("The source changed on disk. Reopen it before saving.");
        }

        public static bool IsMp4(string path)
        {
            return new[] { ".mp4", ".m4a", ".m4b" }.Contains(System.IO.Path.GetExtension(path).ToLowerInvariant());
        }

        private static string Muxer(string path)
        {
            string ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".mkv") return "matroska";
            if (ext == ".mp3") return "mp3";
            return "mp4";
        }

        static string OutputCodec(Track track, string output, string input)
        {
            if (track.Kind != "audio") return track.Codec;
            if (Muxer(output) == "mp3") return "mp3";
            if (IsMp4(output) && !IsMp4(input) && track.Codec == "mp3") return "aac";
            return track.Codec;
        }

        internal static List<string> RemuxArguments(Media media, IList<Track> subtitles, Dictionary<string, string> changes, bool extended, string temp, IDictionary<Track, string> covers, out List<Track> plan)
        {
            plan = media.Tracks.Where(t => !t.Removed && t.Kind != "subtitle").Concat(subtitles).ToList();
            var args = new List<string> { "-nostdin", "-hide_banner", "-v", "error", "-xerror", "-n", "-i", media.Path };
            if (plan.Count == 0 || !plan.Any(t => t.Kind == "audio" || (t.Kind == "video" && !t.Cover)))
                throw new InvalidOperationException("Keep at least one playable audio or video track.");
            bool mp4 = IsMp4(temp);
            var mapped = plan.Where(t => !t.ChapterCarrier && !covers.ContainsKey(t)).ToList();
            foreach (var track in mapped.Where(t => t.External != null)) args.AddRange(new[] { "-i", track.External });
            int input = 0;
            foreach (var track in mapped)
                args.AddRange(new[] { "-map", track.External == null ? "0:" + track.Index : (++input) + ":" + track.Index });
            args.AddRange(new[] { "-map_metadata", "0", "-map_chapters", "0", "-c", "copy" });
            // MP3 encoder delay otherwise shifts chapter boundaries on every remux.
            if (media.Chapters > 0 && Muxer(media.Path) == "mp3") args.Add("-copyts");
            for (int i = 0; i < media.Chapters; i++)
                if (media.ChapterList[i].Changed)
                    args.AddRange(new[] { "-metadata:c:" + i, "title=" + media.ChapterList[i].Title });
            for (int i = 0; i < mapped.Count; i++)
            {
                var track = mapped[i];
                if (track.Kind == "audio" || track.Kind == "subtitle" || track.Kind == "video")
                    args.AddRange(new[] { "-disposition:" + i, track.Flags.Length == 0 ? "0" : String.Join("+", track.Flags) });
                string codec = OutputCodec(track, temp, media.Path);
                if (track.Kind == "audio" && codec == "aac" && codec != track.Codec)
                    args.AddRange(new[] { "-c:" + i, "aac", "-b:" + i, "192k" });
                if (track.Kind == "audio" && codec == "mp3" && track.Codec != codec)
                    args.AddRange(new[] { "-c:" + i, "libmp3lame", "-q:" + i, "2" });
                if (track.Cover && Muxer(temp) == "mp3")
                    args.AddRange(new[] { "-metadata:s:" + i, "title=Cover", "-metadata:s:" + i, "comment=Cover (front)" });
                if (track.Kind != "subtitle") continue;
                if (mp4 && track.External != null && track.Codec != "mov_text") args.AddRange(new[] { "-c:" + i, "mov_text" });
                if (!String.IsNullOrWhiteSpace(track.Name)) args.AddRange(new[] { "-metadata:s:" + i, (mp4 ? "handler_name=" : "title=") + track.Name });
                if (!String.IsNullOrWhiteSpace(track.Language)) args.AddRange(new[] { "-metadata:s:" + i, "language=" + track.Language });
            }
            foreach (var change in changes)
                if (!mp4 || NativeMp4Tags.Contains(change.Key)) args.AddRange(new[] { "-metadata", change.Key + "=" + change.Value });
            if (mp4 && !extended) args.AddRange(new[] { "-movflags", "+faststart" });
            // A timescale derived from both audio and cover streams can overflow
            // MP4 chapter sample durations on long books. Keep millisecond timing.
            if (mp4 && media.Chapters>0) args.AddRange(new[] { "-movie_timescale", "1000" });
            string extension = System.IO.Path.GetExtension(temp).ToLowerInvariant();
            if (extension == ".m4a" || extension == ".m4b") args.AddRange(new[] { "-brand", extension == ".m4a" ? "M4A " : "M4B " });
            int attachmentIndex = mapped.Count(t => t.Kind == "attachment");
            foreach (var cover in covers)
            {
                string name = String.IsNullOrWhiteSpace(cover.Key.AttachmentName) ? "cover" + System.IO.Path.GetExtension(cover.Value) : cover.Key.AttachmentName;
                string selector = "-metadata:s:t:" + attachmentIndex++;
                args.AddRange(new[] { "-attach", cover.Value, selector, "filename=" + name, selector, "mimetype=" + (String.IsNullOrEmpty(cover.Key.Mime) ? (cover.Key.Codec=="mjpeg"?"image/jpeg":"image/"+cover.Key.Codec) : cover.Key.Mime) });
            }
            if (Muxer(temp) == "mp3") args.AddRange(new[] { "-id3v2_version", "4" });
            args.AddRange(new[] { "-copy_unknown", "-f", Muxer(temp), temp });
            return args;
        }

        public void Save(Media media, IList<Track> subtitles, Dictionary<string, string> changes, bool extended,
            string target, bool replace, bool decode, Action<string> status, CancellationToken cancel,
            Action<string,double> progress = null, bool preserveOtherTags = false)
        {
            // Weight full-file passes separately. Never report completion before commit.
            bool video=media.Tracks.Any(t=>t.Kind=="video"&&!t.Cover);
            double writing=!video && IsMp4(target) && !extended ? 4 : 1;
            double hashing=writing+.5, decoding=hashing+(replace?2:0);
            double total=decoding+(decode||replace?(video?10:4):0);
            Func<string,double,double,Action<double>> stage = (name,start,weight) => {
                if (progress == null) return null;
                progress(name,start/total);
                return seconds => {
                    if (media.Duration > 0 && seconds > 0)
                        progress(name,(start + weight * Math.Min(.99,seconds/media.Duration))/total);
                };
            };
            string temp = TempBeside(target);
            var covers = new Dictionary<Track, string>();
            try
            {
                using (File.Open(media.Path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    AssertUnchanged(media);
                    var newCovers = media.Tracks.Where(t => t.ArtworkSource != null && !t.Removed).ToArray();
                    foreach (var cover in newCovers) AssertUnchanged(cover.ArtworkSource);
                    List<Track> plan;
                    if (Muxer(temp) == "matroska")
                    {
                        foreach (var cover in media.Tracks.Where(t => t.Cover && t.Kind == "video" && !t.Removed))
                        {
                            if (cover.ArtworkSource != null)
                            {
                                covers.Add(cover, cover.External);
                                continue;
                            }
                            string extension = cover.Codec == "mjpeg" ? ".jpg" : "." + cover.Codec;
                            string extracted = TempBeside(target + extension);
                            covers.Add(cover, extracted);
                            Extract(media, cover, extracted, cancel);
                        }
                    }
                    var args = RemuxArguments(media, subtitles, changes, extended, temp, covers, out plan);
                    status("Writing media to a temporary file…");
                    Run(Ffmpeg, args, cancel,stage("Writing",0,writing));
                    if (extended && IsMp4(temp)) Mp4Metadata.Append(temp, media.Tags, changes);
                    status("Checking output streams, packet counts and chapters…");
                    stage("Checking copy",writing,0);
                    var result = Probe(temp, true, cancel);
                    stage("Checking source",writing+.25,0);
                    var source = Probe(media.Path, true, cancel);
                    Verify(media, source, result, plan, changes);
                    if (preserveOtherTags)
                    {
                        foreach (var tag in source.Tags)
                        {
                            if (changes.ContainsKey(tag.Key) || new[]{"encoder","major_brand","minor_version","compatible_brands","duration"}.Contains(tag.Key,StringComparer.OrdinalIgnoreCase)) continue;
                            string actual;
                            result.Tags.TryGetValue(tag.Key,out actual);
                            if ((actual??"")!=tag.Value && !Mp4NumericEquivalent(IsMp4(temp),tag.Key,actual,tag.Value))
                                throw new InvalidOperationException("An unselected field changed during export: "+tag.Key);
                        }
                        for(int i=0;i<source.Chapters;i++)
                        {
                            var a=source.ChapterList[i];var b=result.ChapterList[i];
                            if(a.Title!=b.Title||Math.Abs(a.Start-b.Start)>.002||Math.Abs(a.End-b.End)>.002)
                                throw new InvalidOperationException("Chapter titles or timing changed during export.");
                        }
                    }
                    VerifyNewArtwork(result, plan, cancel);
                    foreach (var cover in newCovers) AssertUnchanged(cover.ArtworkSource);
                    if (replace)
                    {
                        status("Comparing encoded audio and video with the source…");
                        CompareStreamHashes(media.Path, plan, result, cancel,stage,hashing);
                    }
                    if (decode || replace)
                    {
                        status("Decoding output to check for media errors…");
                        Run(Ffmpeg, new[] { "-nostdin", "-v", "error", "-xerror", "-err_detect", "explode", "-i", temp,
                            "-map", "0:V?", "-map", "0:a?", "-f", "null", "NUL" }, cancel,
                            stage("Decoding",decoding,total-decoding));
                    }
                }

                stage("Finishing",total*.995,0);
                cancel.ThrowIfCancellationRequested();
                if (replace)
                {
                    AssertUnchanged(media);
                    string backup = target + "." + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "." +
                        Guid.NewGuid().ToString("N").Substring(0, 8) + ".bak";
                    File.Replace(temp, target, backup);
                    status("Original retained at " + backup);
                }
                else File.Move(temp, target);
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
                foreach (var cover in covers)
                    if (cover.Key.ArtworkSource == null && File.Exists(cover.Value)) File.Delete(cover.Value);
            }
        }

        private void VerifyNewArtwork(Media output, List<Track> plan, CancellationToken cancel)
        {
            if (!plan.Any(t => t.ArtworkSource != null)) return;
            var written = new Queue<Track>(output.Tracks.Where(t => t.Cover && t.Kind == "video"));
            foreach (var cover in plan.Where(t => t.Cover && t.Kind == "video"))
            {
                var actual = written.Dequeue();
                if (cover.ArtworkSource == null) continue;
                string extension = cover.Codec == "png" ? ".png" : ".jpg";
                string extracted = TempBeside(output.Path + extension);
                try
                {
                    Extract(output, actual, extracted, cancel);
                    using (var sha = System.Security.Cryptography.SHA256.Create())
                    using (var original = File.OpenRead(cover.External))
                    using (var copy = File.OpenRead(extracted))
                        if (!sha.ComputeHash(original).SequenceEqual(sha.ComputeHash(copy)))
                            throw new InvalidOperationException("The new cover did not round-trip unchanged.");
                }
                finally
                {
                    if (File.Exists(extracted)) File.Delete(extracted);
                }
            }
        }

        private void CompareStreamHashes(string input, List<Track> plan, Media output, CancellationToken cancel,
            Func<string,double,double,Action<double>> stage,double start)
        {
            var inputStreams = plan.Where(IsPlayable).ToArray();
            var outputStreams = output.Tracks.Where(IsPlayable);
            var matchingOutput = new List<Track>();
            // The stream plan retains relative order within each media type.
            var groups = outputStreams.GroupBy(t => t.Kind).ToDictionary(g => g.Key, g => new Queue<Track>(g));
            foreach (var track in inputStreams) matchingOutput.Add(groups[track.Kind].Dequeue());
            string before = StreamHashes(input, inputStreams, cancel,stage("Hashing source",start,1));
            string after = StreamHashes(output.Path, matchingOutput, cancel,stage("Hashing copy",start+1,1));
            // FFmpeg releases emit either compact hashes or a header and size column.
            var hashes=before.Split('\n').Where(line=>!line.StartsWith("#")).ToArray();
            if (before.Length == 0 || before != after || hashes.Length != inputStreams.Length ||
                hashes.Any(line=>!Regex.IsMatch(line.Trim(),@"^\d+,\s*(?:[av],SHA256=|\d+,\s*)[a-fA-F0-9]{64}$")))
                throw new InvalidOperationException("Encoded audio or video changed during remux. The original has been kept.");
        }

        private static bool IsPlayable(Track track)
        {
            return !track.Cover && (track.Kind == "audio" || track.Kind == "video");
        }

        private string StreamHashes(string path, IEnumerable<Track> tracks, CancellationToken cancel,Action<double> progress)
        {
            var args = new List<string> { "-nostdin", "-v", "error", "-xerror", "-i", path };
            foreach (var track in tracks) args.AddRange(new[] { "-map", "0:" + track.Index });
            args.AddRange(new[] { "-c", "copy", "-hash", "sha256", "-f", "streamhash", "pipe:1" });
            return Run(Ffmpeg, args, cancel,progress).Trim();
        }

        internal static void Verify(Media media, Media source, Media result, List<Track> plan, Dictionary<string, string> changes)
        {
            bool mp4 = IsMp4(result.Path);
            var actual = result.Tracks.Where(t => !t.ChapterCarrier).ToList();
            var expected = plan.Where(t => !t.ChapterCarrier).ToList();
            if (result.Length == 0 || result.Chapters != media.Chapters || actual.Count != expected.Count)
                throw new InvalidOperationException("The output stream or chapter count differs from the save plan.");
            if (media.ChapterList.Any(c => c.Changed))
                for (int i = 0; i < media.Chapters; i++)
                {
                    var before = media.ChapterList[i];
                    var after = result.ChapterList[i];
                    if (before.Title != after.Title || Math.Abs(before.Start-after.Start) > .002 || Math.Abs(before.End-after.End) > .002)
                        throw new InvalidOperationException("Chapter " + (i+1) + " did not retain its title or timing. The original is unchanged.");
                }
            // Some muxers position attached pictures and attachments independently of -map order.
            foreach (var kind in expected.Select(t => t.Kind + (t.Cover ? ":cover" : "")).Distinct())
            {
                var wanted = expected.Where(t => t.Kind + (t.Cover ? ":cover" : "") == kind).ToArray();
                var found = actual.Where(t => t.Kind + (t.Cover ? ":cover" : "") == kind).ToArray();
                if (wanted.Length != found.Length) throw new InvalidOperationException("Output track type changed: " + kind);
                for (int i = 0; i < wanted.Length; i++)
                {
                    var track = wanted[i];
                    var written = found[i];
                    string codec = mp4 && track.Kind == "subtitle" && track.External != null ? "mov_text" : OutputCodec(track, result.Path, media.Path);
                    if (track.Kind != "attachment" && codec != written.Codec)
                        throw new InvalidOperationException("Unexpected codec in output: " + written.Codec + " (expected " + codec + ").");
                    var original = track.External == null ? source.Tracks.First(t => t.Index == track.Index) : track;
                    if (!track.Cover && (track.Kind == "audio" || track.Kind == "video" || (track.Kind == "subtitle" && !mp4)) &&
                        codec == track.Codec && original.Packets >= 0 && original.Packets != written.Packets)
                        throw new InvalidOperationException("Packet count changed for " + kind + " track " + (i + 1) + ".");
                    if (track.Kind == "subtitle" && !String.IsNullOrWhiteSpace(track.Name) && track.Name != written.Name)
                        throw new InvalidOperationException("The subtitle title did not round-trip: " + track.Name);
                    if (track.Kind == "subtitle" && track.External != null && written.Packets <= 0)
                        throw new InvalidOperationException("The new subtitle has no packets: " + track.Name);
                }
            }
            foreach (var change in changes)
            {
                string value;
                if ((!result.Tags.TryGetValue(change.Key, out value) ? "" : value) != change.Value &&
                    !(Mp4NumericEquivalent(mp4, change.Key, value, change.Value)))
                    throw new InvalidOperationException("The output did not preserve the requested tag value for " + change.Key + ".");
            }
            if (source.Duration > 0 && result.Duration + Math.Max(0.5, source.Duration * 0.001) < source.Duration &&
                !media.Tracks.Any(t => t.Removed))
                throw new InvalidOperationException("The output is shorter than the source.");
        }

        private static bool Mp4NumericEquivalent(bool mp4, string key, string actual, string expected)
        {
            if (!mp4 || actual == null) return false;
            if (key.Equals("track", StringComparison.OrdinalIgnoreCase) || key.Equals("disc", StringComparison.OrdinalIgnoreCase))
            {
                var left = actual.Split('/');
                var right = expected.Split('/');
                int number, requested, total, requestedTotal;
                return Int32.TryParse(left[0], out number) && Int32.TryParse(right[0], out requested) && number == requested &&
                    Int32.TryParse(left.Length == 2 ? left[1] : "0", out total) &&
                    Int32.TryParse(right.Length == 2 ? right[1] : "0", out requestedTotal) && total == requestedTotal;
            }
            return false;
        }

        private static string TempBeside(string target)
        {
            return System.IO.Path.Combine(System.IO.Path.GetDirectoryName(target), ".media-edit-" + Guid.NewGuid().ToString("N") + System.IO.Path.GetExtension(target));
        }

        public void Extract(Media media, Track track, string target, CancellationToken cancel)
        {
            if (String.Equals(media.Path, target, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Choose an extraction path different from the source.");
            string temp = TempBeside(target);
            try
            {
                string input = track.External ?? media.Path;
                if (track.Kind == "attachment")
                    Run(Ffmpeg, new[] { "-nostdin", "-v", "error", "-n", "-dump_attachment:" + track.Index, temp,
                        "-i", input, "-map", "0:a?", "-map", "0:V?", "-t", "0", "-f", "null", "NUL" }, cancel);
                else
                {
                    string codec = track.Codec == "mov_text" ? "srt" : "copy";
                    var args = new List<string> { "-nostdin", "-v", "error", "-xerror", "-n", "-i", input, "-map", "0:" + track.Index, "-c", codec };
                    if (track.Cover) args.AddRange(new[] { "-frames:v", "1", "-f", "image2", "-update", "1" });
                    args.Add(temp);
                    Run(Ffmpeg, args, cancel);
                }
                if (!File.Exists(temp) || new FileInfo(temp).Length == 0) throw new IOException("Extraction produced no data.");
                cancel.ThrowIfCancellationRequested();
                if (File.Exists(target)) throw new IOException("The extraction destination already exists. Choose a new filename.");
                File.Move(temp, target);
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
        }
    }
}






