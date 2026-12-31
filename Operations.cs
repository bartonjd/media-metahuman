using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace MediaMetadataEditor
{
  internal sealed partial class Editor
  {
    static bool IsMedia(string path){return MediaTools.MediaExtensions.Contains(Path.GetExtension(path),StringComparer.OrdinalIgnoreCase);}
    static bool IsSubtitle(string path){return MediaTools.SubtitleExtensions.Contains(Path.GetExtension(path),StringComparer.OrdinalIgnoreCase);}
    void BindDrop(Control control)
    {
      if(control is TextBoxBase||control is ComboBox)return;
      control.AllowDrop=true;
      control.DragEnter+=(s,e)=>{if(busy==null&&e.Data.GetDataPresent(DataFormats.FileDrop))e.Effect=DragDropEffects.Copy;};
      control.DragDrop+=async(s,e)=>{
        if(busy==null&&e.Data.GetDataPresent(DataFormats.FileDrop))await AddPaths((string[])e.Data.GetData(DataFormats.FileDrop));
      };
      foreach(Control child in control.Controls)BindDrop(child);
    }
    async void ChooseFiles()
    {
      using(var dialog=new OpenFileDialog{Multiselect=true,Title="Add media files",Filter="Media files|*.mkv;*.mp4;*.m4a;*.m4b;*.mp3"})
        if(dialog.ShowDialog(this)==DialogResult.OK)await AddPaths(dialog.FileNames);
    }
    async Task AddPaths(string[] paths)
    {
      string[] mediaPaths=paths.Where(p=>File.Exists(p)&&IsMedia(p)).Select(Path.GetFullPath).ToArray();
      foreach(string path in mediaPaths)if(!queue.Items.Cast<string>().Contains(path,StringComparer.OrdinalIgnoreCase))queue.Items.Add(path);
      if(mediaPaths.Length>0){
        if(media==null)await Open(mediaPaths[0],false);
        else status.Text="Media added to the queue.";
      }
      UpdateUI();
      var subtitles=paths.Where(p=>File.Exists(p)&&IsSubtitle(p)).ToArray();
      if(subtitles.Length>0)await AddSubtitles(subtitles);
      else if(mediaPaths.Length==0)status.Text="Drop an MKV, MP4, M4A, M4B, MP3, or subtitle file.";
    }
    async Task Open(string path,bool discard)
    {
      if(busy!=null||(!discard&&media!=null&&String.Equals(media.Path,path,StringComparison.OrdinalIgnoreCase)))return;
      if(!discard&&!Discard()){SelectQueue();return;}
      bool success=await Run("Reading media metadata…",(tools,token)=>tools.Probe(path,false,token),loaded=>{
        if(!loaded.Tracks.Any(t=>t.Kind=="video"||t.Kind=="audio"))throw new InvalidOperationException("No audio or video tracks were found.");
        media=loaded;order.Clear();order.AddRange(media.Tracks.Where(t=>t.Kind=="subtitle"));changes.Clear();trackDirty=false;
        loading=true;
        extended.Checked=MediaTools.IsMp4(path)&&media.Tags.Keys.Any(Mp4Metadata.IsExtendedKey);
        string ext=Path.GetExtension(path).ToLowerInvariant();
        fields.SelectedIndex=ext==".m4b"?1:ext==".mp3"||ext==".m4a"?3:0;
        loading=false;FillGrid();ShowTracks();SelectQueue();status.Text="Ready";
      });
      if(!success)SelectQueue();
    }
    void SelectQueue()
    {
      selecting=true;queue.SelectedIndex=media==null?-1:queue.FindStringExact(media.Path);selecting=false;
    }
    async void RemoveFile()
    {
      if(busy!=null||queue.SelectedItem==null)return;
      string path=(string)queue.SelectedItem;
      if(media!=null&&media.Path==path&&!Discard())return;
      int index=queue.SelectedIndex;selecting=true;queue.Items.RemoveAt(index);selecting=false;
      if(media!=null&&media.Path==path){media=null;changes.Clear();trackDirty=false;}
      UpdateUI();
      if(media==null&&queue.Items.Count>0)await Open((string)queue.Items[Math.Min(index,queue.Items.Count-1)],false);
      else if(media==null)status.Text="Add files to start.";
    }
    async void ChooseTools()
    {
      using(var dialog=new FolderBrowserDialog{Description="Select the folder containing ffmpeg.exe and ffprobe.exe.",ShowNewFolderButton=false,SelectedPath=ffmpegFolder??""}){
        if(dialog.ShowDialog(this)!=DialogResult.OK)return;
        string path=dialog.SelectedPath;
        if(!File.Exists(Path.Combine(path,"ffmpeg.exe"))||!File.Exists(Path.Combine(path,"ffprobe.exe"))){
          Notice("Select a folder containing both ffmpeg.exe and ffprobe.exe.");return;
        }
        ffmpegFolder=path;
        try{Directory.CreateDirectory(Path.GetDirectoryName(settings));File.WriteAllText(settings,path);}
        catch(IOException ex){Notice("The FFmpeg location is set for this session. "+ex.Message);}
        catch(UnauthorizedAccessException ex){Notice("The FFmpeg location is set for this session. "+ex.Message);}
        status.Text="FFmpeg folder configured.";
        if(media==null&&queue.Items.Count>0)await Open((string)queue.Items[0],false);
      }
    }
    async Task<bool> Run<T>(string activity,Func<MediaTools,CancellationToken,T> action,Action<T> complete)
    {
      if(busy!=null)return false;
      busy=new CancellationTokenSource();status.Text=activity;UpdateUI();
      try{
        var tools=new MediaTools(ffmpegFolder);var token=busy.Token;
        T result=await Task.Run(()=>action(tools,token));
        complete(result);return true;
      }
      catch(OperationCanceledException){status.Text="Canceled";}
      catch(Exception ex){status.Text="Operation could not be completed.";Notice(ex.Message);}
      finally{
        busy.Dispose();busy=null;UpdateUI();
        if(closing&&!IsDisposed)BeginInvoke(new Action(Close));
      }
      return false;
    }
    void UpdateUI()
    {
      bool ready=media!=null,running=busy!=null;
      welcome.Visible=!ready;work.Visible=ready;
      if(ready)work.BringToFront();else welcome.BringToFront();
      work.Enabled=queue.Enabled=configure.Enabled=add.Enabled=!running;
      save.Enabled=replace.Enabled=decode.Enabled=ready&&!running;
      extended.Enabled=ready&&!running&&MediaTools.IsMp4(media.Path);
      cancel.Visible=progress.Visible=running;count.Text="FILES   /   "+queue.Items.Count;
      if(!ready){details.Text="Open a media file.";return;}
      title.Text=Path.GetFileName(media.Path);
      string duration=media.Duration>0&&media.Duration<TimeSpan.MaxValue.TotalSeconds?
        FormatDuration(TimeSpan.FromSeconds(media.Duration)):"Duration unavailable";
      string size=media.Length>=1073741824?(media.Length/1073741824d).ToString("0.0")+" GB":
        media.Length>=1048576?(media.Length/1048576d).ToString("0.0")+" MB":Math.Max(1,media.Length/1024)+" KB";
      details.Text=Path.GetExtension(media.Path).TrimStart('.').ToUpperInvariant()+"   ·   "+size+"\n"+duration+"\n\n"+
        media.Tracks.Count(t=>t.Kind=="audio"&&!t.Removed)+" audio   ·   "+order.Count+" subtitles\n"+
        media.Chapters+" chapters   ·   "+media.Tracks.Count(t=>t.Cover)+" artwork";
    }
    static string FormatDuration(TimeSpan time)
    {
      return ((long)time.TotalHours).ToString("00")+":"+time.Minutes.ToString("00")+":"+time.Seconds.ToString("00");
    }
    void ShowTracks()
    {
      Present(subs,order);Present(audio,media.Tracks.Where(t=>t.Kind=="audio"));Present(art,media.Tracks.Where(t=>t.Cover));UpdateUI();
    }
    static void Present(ListBox list,IEnumerable<Track> tracks)
    {
      object before=list.SelectedItem;
      list.BeginUpdate();list.Items.Clear();list.Items.AddRange(tracks.Cast<object>().ToArray());
      if(before!=null)list.SelectedItem=before;list.EndUpdate();
    }

    async void ChooseSubtitles()
    {
      using(var dialog=new OpenFileDialog{Multiselect=true,Title="Add subtitles",
        Filter="Subtitle files|"+String.Join(";",MediaTools.SubtitleExtensions.Select(x=>"*"+x))})
        if(dialog.ShowDialog(this)==DialogResult.OK)await AddSubtitles(dialog.FileNames);
    }
    static string SubtitleName(Track track){return String.IsNullOrWhiteSpace(track.Name)?LanguageNames.Display(track.Language):track.Name;}
    async Task AddSubtitles(string[] paths)
    {
      if(busy!=null)return;
      if(media==null){Notice("Open a media file before adding subtitles.");return;}
      if(Path.GetExtension(media.Path).Equals(".mp3",StringComparison.OrdinalIgnoreCase)){Notice("MP3 does not support embedded subtitles.");return;}
      tabs.SelectedIndex=1;
      var source=media;
      await Run("Reading subtitle files…",(tools,token)=>{
        var tracks=new List<Track>();var errors=new List<string>();
        var inputs=paths.Select(Path.GetFullPath).Select(p=>Path.GetExtension(p).Equals(".sub",StringComparison.OrdinalIgnoreCase)
          &&File.Exists(Path.ChangeExtension(p,".idx"))?Path.ChangeExtension(p,".idx"):p).Distinct(StringComparer.OrdinalIgnoreCase);
        foreach(string path in inputs){
          token.ThrowIfCancellationRequested();
          try{
            var added=tools.Probe(path,false,token).Tracks.Where(t=>t.Kind=="subtitle").ToArray();
            if(added.Length==0)throw new InvalidOperationException("No subtitle tracks found.");
            foreach(var track in added){
              if(MediaTools.IsMp4(source.Path)&&new[]{"dvd_subtitle","dvb_subtitle","hdmv_pgs_subtitle","xsub","dvb_teletext","arib_caption"}.Contains(track.Codec)){
                errors.Add(Path.GetFileName(path)+" contains bitmap subtitles. Use an MKV file for those tracks.");continue;
              }
              track.External=path;track.Language=LanguageNames.Iso(track.Language);
              if(track.Language=="und")track.Language=LanguageNames.FromFile(path);
              track.Name=LanguageNames.Display(track.Language);
              if(String.IsNullOrWhiteSpace(track.Name))track.Name=Path.GetFileNameWithoutExtension(path);
              tracks.Add(track);
            }
          }
          catch(OperationCanceledException){throw;}
          catch(Exception ex){errors.Add(Path.GetFileName(path)+" · "+ex.Message);}
        }
        return Tuple.Create(tracks,errors);
      },result=>{
        foreach(var track in result.Item1){
          int index=order.FindIndex(t=>String.Equals(SubtitleName(t),track.Name,StringComparison.OrdinalIgnoreCase));
          if(index>=0){
            var answer=MessageBox.Show(this,"A subtitle named “"+track.Name+"” already exists.\n\nYes replaces it. No keeps both. Cancel skips this track.",
              "Replace subtitle?",MessageBoxButtons.YesNoCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2);
            if(answer==DialogResult.Cancel)continue;
            if(answer==DialogResult.Yes){track.Flags=order[index].Flags;order[index]=track;}else order.Add(track);
          }else order.Add(track);
          trackDirty=true;
        }
        ShowTracks();status.Text="Subtitle list updated.";
        if(result.Item2.Count>0)Notice(String.Join("\n\n",result.Item2));
      });
    }
    void MoveSubtitle(int from,int to)
    {
      if(busy!=null||from<0||from>=order.Count||to<0||to>=order.Count||from==to)return;
      Track track=order[from];order.RemoveAt(from);order.Insert(to,track);
      trackDirty=true;ShowTracks();subs.SelectedIndex=to;
    }
    void RemoveSubtitle()
    {
      int index=subs.SelectedIndex;if(index<0)return;
      order.RemoveAt(index);trackDirty=true;ShowTracks();subs.SelectedIndex=Math.Min(index,order.Count-1);
    }
    void EditSubtitle()
    {
      var track=subs.SelectedItem as Track;if(track==null)return;
      using(var dialog=Dialog("Subtitle properties",new Size(390,214))){
        var rows=Rows(White,12,24,31,24,31,34,42);
        var name=new TextBox{Dock=DockStyle.Top,Text=SubtitleName(track)??""};
        var language=new TextBox{Dock=DockStyle.Top,Text=track.Language??""};
        rows.Controls.Add(LabelOf("Track name",10,Muted),0,0);rows.Controls.Add(name,0,1);
        rows.Controls.Add(LabelOf("Language code (e.g. en, en-US, fra)",10,Muted),0,2);rows.Controls.Add(language,0,3);
        var options=Flow();
        var defaultOption=new CheckBox{Text="Default",AutoSize=true,Checked=track.Flags.Contains("default")};
        var forced=new CheckBox{Text="Forced",AutoSize=true,Checked=track.Flags.Contains("forced")};
        options.Controls.AddRange(new Control[]{defaultOption,forced});rows.Controls.Add(options,0,4);
        DialogActions(dialog,rows,5);dialog.Controls.Add(rows);
        if(dialog.ShowDialog(this)!=DialogResult.OK)return;
        track.Name=name.Text.Trim();track.Language=LanguageNames.Iso(language.Text.Trim());
        var flags=track.Flags.Where(f=>f!="default"&&f!="forced").ToList();
        if(defaultOption.Checked)flags.Add("default");if(forced.Checked)flags.Add("forced");
        track.Flags=flags.ToArray();trackDirty=true;subs.Invalidate();
      }
    }
    void ToggleAudio()
    {
      var track=audio.SelectedItem as Track;if(track==null||media==null)return;
      if(!track.Removed&&!media.Tracks.Any(t=>t!=track&&!t.Removed&&(t.Kind=="audio"||(t.Kind=="video"&&!t.Cover)))){
        Notice("Keep at least one playable audio or video track.");return;
      }
      track.Removed=!track.Removed;trackDirty=true;ShowTracks();
    }
    async void Extract(ListBox list)
    {
      var track=list.SelectedItem as Track;
      if(track==null||media==null){Notice("Select a track or artwork item first.");return;}
      string ext=ExtractionExtension(track);
      string suffix=track.Cover?"cover":SubtitleName(track);
      if(String.IsNullOrWhiteSpace(suffix))suffix="subtitle";
      suffix=String.Concat(suffix.Select(c=>Path.GetInvalidFileNameChars().Contains(c)?'_':c));
      string name=Path.GetFileNameWithoutExtension(media.Path)+"."+suffix;
      string path=Destination(name,ext,"Extract media");
      if(path==null)return;
      var source=media;
      await Run("Extracting…",(tools,token)=>{tools.Extract(source,track,path,token);return path;},target=>status.Text="Extracted   ·   "+Path.GetFileName(target));
    }
    static string ExtractionExtension(Track track)
    {
      if(track.Kind=="attachment"){
        string extension=Path.GetExtension(track.Name)??"";
        return extension.Length>1&&extension.Length<=12&&extension.Skip(1).All(Char.IsLetterOrDigit)?extension:".bin";
      }
      switch(track.Codec){
        case "mjpeg":return ".jpg";
        case "png":return ".png";
        case "bmp":return ".bmp";
        case "gif":return ".gif";
        case "webp":return ".webp";
        case "tiff":return ".tiff";
        case "subrip":case "srt":case "mov_text":return ".srt";
        case "ass":case "ssa":return ".ass";
        case "webvtt":return ".vtt";
        case "hdmv_pgs_subtitle":return ".sup";
        default:return track.Cover?".bin":".mks";
      }
    }
    async void Save(bool overwrite)
    {
      if(media==null||busy!=null)return;
      grid.EndEdit();var source=media;
      string path=source.Path;
      string ext=Path.GetExtension(path);
      bool mp4=MediaTools.IsMp4(path),extra=mp4&&extended.Checked;
      if(mp4&&!extra&&changes.Keys.Any(k=>!MediaTools.NativeMp4Tags.Contains(k))){
        if(!Ask("Some edited fields need extended MP4 tags. Save using mdta tags? Some players only display traditional tags.","Extended MP4 tags"))return;
        extra=true;
      }
      if(overwrite){
        if(!Ask("Replace the original after verification? A backup will be kept in the same folder.","Replace original"))return;
      }else{
        path=Destination(Path.GetFileNameWithoutExtension(path)+".edited",ext,"Save verified copy");if(path==null)return;
      }
      var edits=new Dictionary<string,string>(changes,StringComparer.OrdinalIgnoreCase);
      var tracks=order.ToArray();bool full=decode.Checked;
      string backup=null;
      IProgress<string> report=new Progress<string>(message=>{if(busy!=null)status.Text=message;});
      bool success=await Run("Preparing save…",(tools,token)=>{
        tools.Save(source,tracks,edits,extra,path,overwrite,full,message=>{
          if(message.StartsWith("Original retained at ",StringComparison.Ordinal))backup=message;
          else report.Report(message);
        },token);return path;
      },target=>status.Text="Saved   ·   "+Path.GetFileName(target));
      if(!success||closing)return;
      if(!queue.Items.Cast<string>().Contains(path,StringComparer.OrdinalIgnoreCase))queue.Items.Add(path);
      await Open(path,true);
      status.Text=(overwrite?"Replaced":"Saved copy")+"   ·   "+Path.GetFileName(path);
      if(backup!=null)MessageBox.Show(this,backup,"Original backed up",MessageBoxButtons.OK,MessageBoxIcon.Information);
    }
    string Destination(string name,string extension,string caption)
    {
      using(var dialog=new SaveFileDialog{Title=caption,InitialDirectory=Path.GetDirectoryName(media.Path),
        DefaultExt=extension.TrimStart('.'),FileName=name+extension,Filter=extension.TrimStart('.').ToUpperInvariant()+" file|*"+extension,
        AddExtension=true,OverwritePrompt=false}){
        if(dialog.ShowDialog(this)!=DialogResult.OK)return null;
        if(!Path.GetExtension(dialog.FileName).Equals(extension,StringComparison.OrdinalIgnoreCase)){Notice("Use the "+extension+" extension.");return null;}
        if(File.Exists(dialog.FileName)){Notice("Choose a filename that does not already exist.");return null;}
        return Path.GetFullPath(dialog.FileName);
      }
    }
    bool Discard(){grid.EndEdit();return (changes.Count==0&&!trackDirty)||Ask("Discard unsaved edits for this file?","Unsaved edits");}
    bool Ask(string text,string title)
    {
      return MessageBox.Show(this,text,title,MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes;
    }
    void Notice(string text)
    {
      if(text.Length>2000)text=text.Substring(0,2000)+"…";
      MessageBox.Show(this,text,"Media Metadata Editor",MessageBoxButtons.OK,MessageBoxIcon.Information);
    }
  }
}



