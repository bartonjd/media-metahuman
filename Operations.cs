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
    static bool IsArtwork(string path)
    {
      return new[]{".jpg",".jpeg",".png"}.Contains(Path.GetExtension(path),StringComparer.OrdinalIgnoreCase);
    }

    async void ChooseArtwork()
    {
      using(var dialog=new OpenFileDialog{Title="Choose cover art",Filter="Cover images|*.jpg;*.jpeg;*.png"})
        if(dialog.ShowDialog(this)==DialogResult.OK)await AddArtwork(dialog.FileName);
    }

    async Task AddArtwork(string path)
    {
      if(busy!=null)return;
      if(media==null){Notice("Open a media file before adding cover art.");return;}
      SelectPage(3);
      var existing=art.SelectedItem as Track ?? media.Tracks.FirstOrDefault(t=>t.Cover);
      if(existing!=null&&!Ask("Replace the current cover with “"+Path.GetFileName(path)+"”?","Replace cover art"))return;

      await Run("Checking the cover image…",(tools,token)=>tools.ReadArtwork(Path.GetFullPath(path),token),cover=>{
        Remember("cover change");
        if(existing==null)media.Tracks.Add(cover);
        else media.Tracks[media.Tracks.IndexOf(existing)]=cover;
        trackDirty=true;
        ForgetTile(media.Path);
        ShowTracks();
        art.SelectedItem=cover;
        status.Text=existing==null?"Cover added. Save to embed it.":"Cover replaced. Save to apply the change.";
      });
    }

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
      using(var dialog=new OpenFileDialog{Multiselect=advanced,Title=advanced?"Add media files":"Open a media file",Filter="Media files|*.mkv;*.mp4;*.m4a;*.m4b;*.mp3"})
        if(dialog.ShowDialog(this)==DialogResult.OK)await AddPaths(dialog.FileNames);
    }
    async Task AddPaths(string[] paths)
    {
      string[] mediaPaths=paths.Where(p=>File.Exists(p)&&IsMedia(p)).Select(Path.GetFullPath).ToArray();
      if(!advanced){
        if(mediaPaths.Length>1){Notice("Simple mode opens one file at a time. Choose one file, or switch to Advanced for a queue.");return;}
        if(mediaPaths.Length==1){
          if(media==null)KeepSingleFile(mediaPaths[0]);
          await Open(mediaPaths[0],false);
          if(media==null||!String.Equals(media.Path,mediaPaths[0],StringComparison.OrdinalIgnoreCase))return;
          KeepSingleFile(media.Path);
        }
        var covers=paths.Where(p=>File.Exists(p)&&IsArtwork(p)).ToArray();
        if(covers.Length==1)await AddArtwork(covers[0]);
        else if(covers.Length>1)Notice("Drop one cover image at a time.");
        else if(paths.Any(IsSubtitle))Notice("Switch to Advanced to add subtitle tracks.");
        return;
      }
      foreach(string path in mediaPaths)if(!queue.Items.Cast<string>().Contains(path,StringComparer.OrdinalIgnoreCase))queue.Items.Add(path);
      if(mediaPaths.Length>0){
        if(media==null)await Open(mediaPaths[0],false);
        else status.Text="Media added to the queue.";
      }
      UpdateUI();
      var subtitles=paths.Where(p=>File.Exists(p)&&IsSubtitle(p)).ToArray();
      if(subtitles.Length>0)await AddSubtitles(subtitles);
      var images=paths.Where(p=>File.Exists(p)&&IsArtwork(p)).ToArray();
      if(images.Length==1)await AddArtwork(images[0]);
      else if(images.Length>1)Notice("Drop one cover image at a time.");
      else if(subtitles.Length==0&&mediaPaths.Length==0)status.Text="Drop a media file, subtitle, or JPG or PNG cover.";
    }
    async Task Open(string path,bool discard)
    {
      if(busy!=null||(!discard&&media!=null&&String.Equals(media.Path,path,StringComparison.OrdinalIgnoreCase)))return;
      if(!discard&&!Discard()){SelectQueue();return;}
      bool success=await Run("Reading media metadata…",(tools,token)=>tools.Probe(path,false,token),loaded=>{
        if(!loaded.Tracks.Any(t=>t.Kind=="video"||t.Kind=="audio"))throw new InvalidOperationException("No audio or video tracks were found.");
        if(!advanced)KeepSingleFile(path);
        if(media!=null&&trackDirty)ForgetTile(media.Path);
        ForgetTile(path);
        ClearHistory();media=loaded;order.Clear();order.AddRange(media.Tracks.Where(t=>t.Kind=="subtitle"));changes.Clear();trackDirty=false;
        loading=true;
        extended.Checked=MediaTools.IsMp4(path)&&media.Tags.Keys.Any(Mp4Metadata.IsExtendedKey);
        originalTracks=media.Tracks.Select(t=>t.Copy()).ToArray();
        originalExtended=extended.Checked;
        string ext=Path.GetExtension(path).ToLowerInvariant();
        SetPreset(ext==".m4b"?1:ext==".mp3"||ext==".m4a"?3:0);
        loading=false;FillGrid();FillChapters();ShowTracks();SelectQueue();status.Text="";
      });
      if(!success)SelectQueue();
    }
    void KeepSingleFile(string path)
    {
      batchFiles.Clear();
      ClearTiles();
      selecting=true;
      queue.Items.Clear();
      queue.Items.Add(path);
      selecting=false;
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
      batchFiles.Remove(path);
      ForgetTile(path);
      if(media!=null&&media.Path==path){ClearHistory();media=null;changes.Clear();trackDirty=false;}
      UpdateUI();
      if(media==null&&queue.Items.Count>0)await Open((string)queue.Items[Math.Min(index,queue.Items.Count-1)],false);
      else if(media==null)status.Text="Add files to start.";
    }
    const string WindowsFfmpegDownloads="https://ffmpeg.org/download.html#build-windows";
    const string WinGetPackage="Gyan.FFmpeg";
    bool installingTools;

    void ChooseTools()
    {
      if(busy!=null||installingTools)return;
      var chosen=MediaTools.FindDirectory(ffmpegFolder);
      string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
      using(var dialog=Dialog("Set up FFmpeg",new Size(530,268))){
        var layout=Rows(Surface,15,40,48,24,40,42,43);
        layout.Controls.Add(LabelOf(chosen==null?"Let’s set up FFmpeg":"FFmpeg is ready",16,Ink),0,0);
        var hint=LabelOf("Install both tools with WinGet, or enter the path to an existing FFmpeg bin folder.",10,Muted);
        hint.Dock=DockStyle.Fill;
        layout.Controls.Add(hint,0,1);
        layout.Controls.Add(LabelOf("FFmpeg folder  ·  accepts %LOCALAPPDATA% paths",9,Muted),0,2);
        var path=new TextBox{BackColor=Canvas,ForeColor=Ink,Dock=DockStyle.Top,Text=chosen??""};
        layout.Controls.Add(path,0,3);
        var browseActions=Flow();
        browseActions.Controls.Add(ButtonOf("Browse…",()=>PickFfmpeg(path,false,local),Canvas,Ink));
        browseActions.Controls.Add(ButtonOf("Browse AppData…",()=>PickFfmpeg(path,true,local),Canvas,Ink));
        var use=ButtonOf("✓  Use folder",()=>{
          var folder=ResolveToolFolder(path.Text);
          if(!MediaTools.HasTools(folder)){
            MessageBox.Show(dialog,"Choose the bin folder containing both ffmpeg.exe and ffprobe.exe.","FFmpeg folder",
              MessageBoxButtons.OK,MessageBoxIcon.Information);
            return;
          }
          path.Text=folder;
          dialog.DialogResult=DialogResult.OK;
        },Mint,Navy);
        browseActions.Controls.Add(use);
        layout.Controls.Add(browseActions,0,4);
        var installActions=Flow();
        string winget=Path.Combine(local,"Microsoft","WindowsApps","winget.exe");
        var install=ButtonOf("↓  Install with WinGet",()=>dialog.DialogResult=DialogResult.Retry,Mint,Navy);
        install.Enabled=File.Exists(winget);
        installActions.Controls.Add(install);
        installActions.Controls.Add(ButtonOf("↗  Windows downloads",OpenFfmpegDownloads,Canvas,Ink));
        layout.Controls.Add(installActions,0,5);
        dialog.Controls.Add(layout);
        dialog.AcceptButton=use;
        dialog.Shown+=(s,e)=>FitButtons(dialog,(int)dialog.CurrentAutoScaleDimensions.Width);
        var result=ShowEditorDialog(dialog);
        if(result==DialogResult.OK)UseToolsFolder(path.Text);
        else if(result==DialogResult.Retry)InstallFfmpeg(winget);
      }
    }

    static string ResolveToolFolder(string text)
    {
      string path=Environment.ExpandEnvironmentVariables(text.Trim().Trim('"'));
      try{
        if(!Path.IsPathRooted(path))return null;
        path=Path.GetFullPath(path);
        if(File.Exists(path))return Path.GetDirectoryName(path);
        return path;
      }
      catch(ArgumentException){return null;}
      catch(NotSupportedException){return null;}
      catch(PathTooLongException){return null;}
    }

    void PickFfmpeg(TextBox path,bool appData,string local)
    {
      string current=ResolveToolFolder(path.Text);
      string initial=appData?local:Directory.Exists(current)?current:Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
      using(var picker=new OpenFileDialog{
        Title="Select ffmpeg.exe or ffprobe.exe",Filter="FFmpeg tools|ffmpeg.exe;ffprobe.exe",
        InitialDirectory=initial,CheckFileExists=true,RestoreDirectory=true
      })
        if(picker.ShowDialog(path.FindForm())==DialogResult.OK)
          path.Text=Path.GetDirectoryName(picker.FileName);
    }

    void OpenFfmpegDownloads()
    {
      try{
        using(var browser=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(WindowsFfmpegDownloads){UseShellExecute=true})){}
      }
      catch(System.ComponentModel.Win32Exception){Notice("Open this page in your browser: "+WindowsFfmpegDownloads);}
    }

    async void UseToolsFolder(string path)
    {
      ffmpegFolder=path;
      try{Directory.CreateDirectory(Path.GetDirectoryName(settings));File.WriteAllText(settings,path);}
      catch(IOException ex){Notice("The FFmpeg location is set for this session. "+ex.Message);}
      catch(UnauthorizedAccessException ex){Notice("The FFmpeg location is set for this session. "+ex.Message);}
      status.Text="FFmpeg and FFprobe are ready.";
      if(media==null&&queue.Items.Count>0)await Open((string)queue.Items[0],false);
    }

    async void InstallFfmpeg(string winget)
    {
      if(!Ask("Install "+WinGetPackage+" for all users using Windows Package Manager? Windows will ask for administrator approval.","Install FFmpeg"))return;
      installingTools=true;
      status.Text="Waiting for WinGet to install FFmpeg…";
      try{
        int code=await Task.Run(()=>{
          var start=new System.Diagnostics.ProcessStartInfo(winget,"install --id "+WinGetPackage+" --exact --source winget --scope machine")
          {
            UseShellExecute=true,Verb="runas",WorkingDirectory=Environment.SystemDirectory
          };
          using(var installer=System.Diagnostics.Process.Start(start)){
            if(installer==null)throw new InvalidOperationException("Windows did not start WinGet.");
            installer.WaitForExit();
            return installer.ExitCode;
          }
        });
        if(IsDisposed)return;
        string found=MediaTools.FindDirectory(null);
        if(found!=null)UseToolsFolder(found);
        else{
          status.Text="FFmpeg is still missing.";
          Notice("WinGet finished with code 0x"+code.ToString("X8")+
            ". The editor could not find both tools. Use Set up FFmpeg to select their bin folder or open Windows downloads.");
        }
      }
      catch(System.ComponentModel.Win32Exception ex){
        if(IsDisposed)return;
        status.Text=ex.NativeErrorCode==1223?"FFmpeg installation canceled.":"WinGet could not start.";
        if(ex.NativeErrorCode!=1223)Notice(ex.Message);
      }
      catch(InvalidOperationException ex){if(!IsDisposed){status.Text="WinGet could not start.";Notice(ex.Message);}}
      finally{installingTools=false;}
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
      catch(FfmpegNotFoundException){status.Text="FFmpeg setup needed to open media.";BeginInvoke(new Action(ChooseTools));}
      catch(Exception ex){status.Text="Operation could not be completed.";Notice(ex.Message);}
      finally{
        busy.Dispose();busy=null;UpdateUI();
        progress.Style=ProgressBarStyle.Marquee;progress.Value=0;
        if(closing&&!IsDisposed)BeginInvoke(new Action(Close));
      }
      return false;
    }
    void RefreshTitle(){
      if(media==null)return;
      string value;
      if(!changes.TryGetValue("title",out value))media.Tags.TryGetValue("title",out value);
      value=DisplayValue(value);
      if(advanced)queue.Invalidate();
      title.Parent.Invalidate(true);
      title.Text=String.IsNullOrWhiteSpace(value)?Path.GetFileNameWithoutExtension(media.Path):
        MediaTools.MediaExtensions.Any(ext=>value.EndsWith(ext,StringComparison.OrdinalIgnoreCase))?value.Substring(0,value.LastIndexOf('.')):value;
    }
    void UpdateUI()
    {
      bool ready=media!=null,running=busy!=null;
      if(resetButton.Visible!=ready){resetButton.Visible=ready;ApplyResponsiveLayout();}resetButton.Enabled=openButton.Enabled=!running;welcome.Visible=!ready;work.Visible=ready;
      if(ready)work.BringToFront();else welcome.BringToFront();
      work.Enabled=queue.Enabled=configure.Enabled=add.Enabled=!running;
      batchButton.Enabled=!running&&queue.Items.Count>=2;
      save.Visible=replace.Visible=ready&&!running;
      save.Enabled=replace.Enabled=decode.Enabled=ready&&!running;
      extended.Enabled=ready&&!running&&MediaTools.IsMp4(media.Path);
      cancel.Visible=progress.Visible=running;count.Text="FILES   /   "+queue.Items.Count;
      if(!ready){ClearPreview();details.Text="Open a media file.";return;}
      RefreshTitle();
      string duration=media.Duration>0&&media.Duration<TimeSpan.MaxValue.TotalSeconds?
        FormatDuration(TimeSpan.FromSeconds(media.Duration)):"Duration unavailable";
      string size=media.Length>=1073741824?(media.Length/1073741824d).ToString("0.0")+" GB":
        media.Length>=1048576?(media.Length/1048576d).ToString("0.0")+" MB":Math.Max(1,media.Length/1024)+" KB";
      var summary=new List<string>{duration+"   ·   "+size,""};
      int sound=media.Tracks.Count(t=>t.Kind=="audio"&&!t.Removed);
      if(sound>0)summary.Add(sound+(sound==1?" audio track":" audio tracks"));
      if(order.Count>0)summary.Add(order.Count+(order.Count==1?" subtitle track":" subtitle tracks"));
      if(media.Chapters>0)summary.Add(media.Chapters+(media.Chapters==1?" chapter":" chapters"));
      if(media.Tracks.Any(t=>t.Cover))summary.Add("Cover art included");
      details.Text=String.Join("\n",summary);
    }
    static string FormatDuration(TimeSpan time)
    {
      return ((long)time.TotalHours).ToString("00")+":"+time.Minutes.ToString("00")+":"+time.Seconds.ToString("00");
    }
    void ShowTracks()
    {
      SizeTabs();
      if(!HasPage(activePage))SelectPage(0);
      Present(subs,order);Present(audio,media.Tracks.Where(t=>t.Kind=="audio"));updatingArt=true;
      Present(art,media.Tracks.Where(t=>t.Cover));
      if(art.SelectedIndex<0&&art.Items.Count>0)art.SelectedIndex=0;
      art.Visible=art.Items.Count>1;
      coverLayout.RowStyles[1].Height=art.Items.Count>1?Pixels(46):0;
      updatingArt=false;
      UpdateUI();
      RefreshCover();
    }
    static void Present(ListBox list,IEnumerable<Track> tracks)
    {
      object before=list.SelectedItem;
      list.BeginUpdate();list.Items.Clear();list.Items.AddRange(tracks.Cast<object>().ToArray());
      if(before!=null)list.SelectedItem=before;
      if(list.Items.Count>0&&list.SelectedIndex<0)list.SelectedIndex=0;
      list.EndUpdate();
      list.Visible=list.Items.Count>0;list.Parent.Invalidate();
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
      if(!SupportsSubtitles(media)){Notice("Open an MKV or MP4 file to add subtitles.");return;}
      SelectPage(1);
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
        bool recorded=false;
        foreach(var track in result.Item1){
          int index=order.FindIndex(t=>String.Equals(SubtitleName(t),track.Name,StringComparison.OrdinalIgnoreCase));
          if(index>=0){
            var answer=MessageBox.Show(this,"A subtitle named “"+track.Name+"” already exists.\n\nYes replaces it. No keeps both. Cancel skips this track.",
              "Replace subtitle?",MessageBoxButtons.YesNoCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2);
            if(answer==DialogResult.Cancel)continue;
            if(!recorded){Remember("subtitle import");recorded=true;}
            if(answer==DialogResult.Yes){track.Flags=order[index].Flags;order[index]=track;}else order.Add(track);
          }else{
            if(!recorded){Remember("subtitle import");recorded=true;}
            order.Add(track);
          }
          trackDirty=true;
        }
        ShowTracks();status.Text="Subtitle list updated.";
        if(result.Item2.Count>0)Notice(String.Join("\n\n",result.Item2));
      });
    }
    void MoveSubtitle(int from,int to)
    {
      if(busy!=null||from<0||from>=order.Count||to<0||to>=order.Count||from==to)return;
      Remember("subtitle move");
      Track track=order[from];order.RemoveAt(from);order.Insert(to,track);
      trackDirty=true;ShowTracks();subs.SelectedIndex=to;
    }
    void RemoveSubtitle()
    {
      int index=subs.SelectedIndex;if(index<0)return;
      Remember("subtitle removal");
      order.RemoveAt(index);trackDirty=true;ShowTracks();subs.SelectedIndex=Math.Min(index,order.Count-1);
    }
    void EditSubtitle()
    {
      var track=subs.SelectedItem as Track;if(track==null)return;
      using(var dialog=Dialog("Subtitle properties",new Size(390,214))){
        var rows=Rows(Surface,12,24,31,24,31,34,42);
        var name=new TextBox{BackColor=Canvas,ForeColor=Ink,Dock=DockStyle.Top,Text=SubtitleName(track)??""};
        var language=new TextBox{BackColor=Canvas,ForeColor=Ink,Dock=DockStyle.Top,Text=track.Language??""};
        rows.Controls.Add(LabelOf("Track name",10,Muted),0,0);rows.Controls.Add(name,0,1);
        rows.Controls.Add(LabelOf("Language code (e.g. en, en-US, fra)",10,Muted),0,2);rows.Controls.Add(language,0,3);
        var options=Flow();
        var defaultOption=new ThemeCheck{Text="Default",AutoSize=true,Checked=track.Flags.Contains("default")};
        var forced=new ThemeCheck{Text="Forced",AutoSize=true,Checked=track.Flags.Contains("forced")};
        options.Controls.AddRange(new Control[]{defaultOption,forced});rows.Controls.Add(options,0,4);
        DialogActions(dialog,rows,5);dialog.Controls.Add(rows);
        if(ShowEditorDialog(dialog)!=DialogResult.OK)return;
        Remember("subtitle properties");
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
      Remember("audio change");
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
    string CopyDestination()
    {
      string original=Path.GetExtension(media.Path).ToLowerInvariant();
      var formats=new List<string>{original};
      var active=media.Tracks.Where(t=>!t.Removed&&!t.Cover&&!t.ChapterCarrier&&t.Kind!="subtitle").ToArray();
      bool audio=active.Length>0&&active.All(t=>t.Kind=="audio")&&order.Count==0;
      if(MediaTools.IsMp4(media.Path)||original==".mp3"){
        if(audio){
          formats.AddRange(new[]{".m4a",".m4b",".mp4"});
          if(active.Length==1)formats.Add(".mp3");
        }
        if(order.Count==0)formats.Add(".mkv");
      }else if(order.Count==0&&active.All(t=>t.Kind=="audio"?new[]{"aac","mp3","alac"}.Contains(t.Codec):
        t.Kind=="video"&&new[]{"h264","hevc","av1"}.Contains(t.Codec))){
        formats.Add(".mp4");
        if(audio){
          formats.AddRange(new[]{".m4a",".m4b"});
          if(active.Length==1)formats.Add(".mp3");
        }
      }
      formats=formats.Distinct().ToList();
      using(var dialog=new SaveFileDialog{Title="Save a verified copy",InitialDirectory=Path.GetDirectoryName(media.Path),
        FileName=Path.GetFileNameWithoutExtension(media.Path)+".edited"+original,
        Filter=String.Join("|",formats.Select(f=>f.Substring(1).ToUpperInvariant()+(f==original?" (original format)":"")+"|*"+f)),
        AddExtension=true,OverwritePrompt=false}){
        if(dialog.ShowDialog(this)!=DialogResult.OK)return null;
        string ext=formats[dialog.FilterIndex-1];
        string output=Path.ChangeExtension(dialog.FileName,ext);
        if(!String.Equals(output,dialog.FileName,StringComparison.OrdinalIgnoreCase)&&!Ask("Save as "+Path.GetFileName(output)+" using the selected format?","Confirm filename"))return null;
        if(File.Exists(output)){Notice("Choose a new filename to keep existing files safe.");return null;}
        if(ext!=original){
          bool encode=active.Any(t=>t.Kind=="audio"&&(ext==".mp3"?t.Codec!="mp3":MediaTools.IsMp4(output)&&!MediaTools.IsMp4(media.Path)&&t.Codec=="mp3"));
          if(!Ask((encode?"Audio will be re-encoded to "+(ext==".mp3"?"MP3":"AAC")+". This can reduce quality. ":"Audio and video will be copied without re-encoding. ")+
            "Some tags may not transfer between formats. Continue?","Save as "+ext.Substring(1).ToUpperInvariant()))return null;
        }
        return output;
      }
    }

    async void Save(bool overwrite)
    {
      if(media==null||busy!=null)return;
      grid.EndEdit();var source=media;
      string path=source.Path;
      if(!overwrite){path=CopyDestination();if(path==null)return;} bool mp4=MediaTools.IsMp4(path),extra=mp4&&extended.Checked;
      if(mp4&&!extra&&changes.Keys.Any(k=>!MediaTools.NativeMp4Tags.Contains(k))){
        if(!Ask("Some edited fields need extended MP4 tags. Save using mdta tags? Some players only display traditional tags.","Extended MP4 tags"))return;
        extra=true;
      }
      if(!ReviewSave(path,overwrite,extra))return;
      var edits=new Dictionary<string,string>(changes,StringComparer.OrdinalIgnoreCase);
      var tracks=order.ToArray();bool full=decode.Checked;
      string backup=null;
      var watch=System.Diagnostics.Stopwatch.StartNew();
      IProgress<Tuple<string,double>> report=new Progress<Tuple<string,double>>(update=>{
        if(busy==null||!watch.IsRunning||IsDisposed)return;
        double fraction=update.Item2;
        progress.Style=ProgressBarStyle.Continuous;
        progress.Value=Math.Max(progress.Value,Math.Min(99,(int)(fraction*100)));
        string estimate="Estimating…";
        double elapsed=watch.Elapsed.TotalSeconds;
        if(fraction>.005&&elapsed>=1){
          double seconds=Math.Ceiling(elapsed*(1-fraction)/fraction);
          estimate=seconds<60?"~"+seconds+"s left":"~"+Math.Ceiling(seconds/60)+" min left";
        }
        status.Text=progress.Value+"%   ·   "+update.Item1+"   ·   "+estimate;
      });
      bool success=await Run("Preparing save…",(tools,token)=>{
        tools.Save(source,tracks,edits,extra,path,overwrite,full,message=>{
          if(message.StartsWith("Original retained at ",StringComparison.Ordinal))backup=message;
        },token,(stage,fraction)=>report.Report(Tuple.Create(stage,fraction)));return path;
      },target=>{progress.Value=100;status.Text="Saved   ·   "+Path.GetFileName(target);});
      watch.Stop();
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
    bool HasEdits {get{return changes.Count>0||trackDirty||(media!=null&&media.ChapterList.Any(c=>c.Changed));}}
    bool Discard(){grid.EndEdit();return !HasEdits||Ask("Discard unsaved edits for this file?","Unsaved edits");}
    bool Ask(string text,string title)
    {
      return MessageBox.Show(this,text,title,MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes;
    }
    void Notice(string text)
    {
      if(text.Length>2000)text=text.Substring(0,2000)+"…";
      MessageBox.Show(this,text,"Media Metahuman",MessageBoxButtons.OK,MessageBoxIcon.Information);
    }
  }
}










