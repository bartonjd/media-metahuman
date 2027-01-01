using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace MediaMetadataEditor
{
  internal sealed partial class Editor
  {
    Track[] originalTracks=new Track[0];
    bool originalExtended;
    static string ReviewValue(string raw)
    {
      return String.IsNullOrEmpty(raw)?"(empty)":DisplayValue(raw);
    }
    static string SubtitleDetails(Track t)
    {
      return SubtitleName(t)+"  ("+t.Language+", "+t.Codec+")"+
        (t.Flags.Length==0?"":"  ·  "+String.Join(", ",t.Flags));
    }
    IEnumerable<string> PendingChanges(string destination,bool extra)
    {
      if(!String.Equals(System.IO.Path.GetExtension(media.Path),System.IO.Path.GetExtension(destination),StringComparison.OrdinalIgnoreCase))
        yield return "Format    "+System.IO.Path.GetExtension(media.Path)+"  →  "+System.IO.Path.GetExtension(destination);
      foreach(var pair in changes.OrderBy(p=>p.Key)){
        string before;media.Tags.TryGetValue(pair.Key,out before);
        string label=pair.Key.Replace('_',' ');
        if(label.Length>0)label=Char.ToUpperInvariant(label[0])+label.Substring(1);
        yield return label+"    "+ReviewValue(before)+"  →  "+ReviewValue(pair.Value);
      }
      for(int i=0;i<media.Chapters;i++){
        var c=media.ChapterList[i];
        if(c.Changed)yield return "Chapter "+(i+1)+"    "+ReviewValue(c.Original)+"  →  "+ReviewValue(c.Title);
      }
      foreach(var t in media.Tracks.Where(t=>t.Removed&&t.Kind=="audio"))
        yield return "Remove audio    "+t;
      var covers=originalTracks.Where(t=>t.Cover).ToList();
      var now=media.Tracks.Where(t=>t.Cover&&!t.Removed).ToList();
      foreach(var t in covers.Where(c=>!now.Any(n=>n.External==null&&n.Index==c.Index)))
        yield return "Remove cover    "+(String.IsNullOrWhiteSpace(t.Name)?"Stream "+t.Index+" ("+t.Codec+")":t.Name);
      foreach(var t in now.Where(c=>c.ArtworkSource!=null))
        yield return "Add cover    "+System.IO.Path.GetFileName(t.External);
      var subsBefore=originalTracks.Where(t=>t.Kind=="subtitle").ToList();
      foreach(var t in subsBefore.Where(b=>!order.Any(n=>n.External==null&&n.Index==b.Index)))
        yield return "Remove subtitle "+(subsBefore.IndexOf(t)+1)+"    "+SubtitleDetails(t);
      for(int i=0;i<order.Count;i++){
        var t=order[i];
        if(t.External!=null){
          yield return "Add subtitle "+(i+1)+"    "+SubtitleDetails(t)+"  ·  "+System.IO.Path.GetFileName(t.External);
          continue;
        }
        int old=subsBefore.FindIndex(b=>b.Index==t.Index);
        if(old<0)continue;
        var prior=subsBefore[old];
        if(old!=i||prior.Name!=t.Name||prior.Language!=t.Language||!prior.Flags.SequenceEqual(t.Flags))
          yield return "Subtitle "+(old+1)+"    "+SubtitleDetails(prior)+"  →  "+(i+1)+". "+SubtitleDetails(t);
      }
      if(MediaTools.IsMp4(destination)&&extra!=originalExtended)
        yield return "Extended MP4 tags    "+(extra?"On":"Off");
    }

    bool ReviewSave(string path,bool overwrite,bool extra)
    {
      var lines=PendingChanges(path,extra).ToList();
      using(var dialog=Dialog("Review changes",new Size(590,overwrite?448:392))){
        dialog.FormBorderStyle=FormBorderStyle.Sizable;
        dialog.MaximizeBox=true;
        var layout=Rows(Surface,16,39,-1,overwrite?68:47,overwrite?40:0,44);
        layout.Controls.Add(LabelOf(lines.Count==1?"1 change":lines.Count+" changes",14,Ink),0,0);
        var summary=new TextBox{ReadOnly=true,Multiline=true,WordWrap=true,ScrollBars=ScrollBars.Vertical,BorderStyle=BorderStyle.None,
          BackColor=Canvas,ForeColor=Ink,Dock=DockStyle.Fill,AccessibleName="Changes and destination",
          Text=(overwrite?"Replace original":"Save copy")+"\r\n"+path+"\r\n\r\n"+
            String.Join("\r\n\r\n",lines.Count==0?new[]{"No metadata or track edits."}:lines.ToArray())};
        summary.HandleCreated+=(s,e)=>ThemeScroll(summary);
        var panel=new Panel{Dock=DockStyle.Fill,BackColor=Canvas,Padding=new Padding(12)};
        panel.Resize+=(s,e)=>RoundControl(panel,Pixels(12));
        panel.Controls.Add(summary);layout.Controls.Add(panel,0,1);
        var info=LabelOf(overwrite?
          "The editor will check a temporary copy, compare audio and video, and fully decode it before replacement. A dated .bak backup will remain in the same folder.":
          "The original stays unchanged. The copy will be verified before it appears at the selected location.",9,Muted);
        info.Dock=DockStyle.Fill;info.AutoSize=false;layout.Controls.Add(info,0,2);
        var actions=Flow();actions.FlowDirection=FlowDirection.RightToLeft;
        var confirm=ButtonOf(overwrite?"Replace original":"Save copy",()=>dialog.DialogResult=DialogResult.OK,Mint,Navy);
        var back=ButtonOf("Back to editing",()=>dialog.DialogResult=DialogResult.Cancel,RailButton,Ink);
        if(overwrite){
          var ack=new ThemeCheck{Text="I understand this will replace the original file.",AutoSize=true};
          confirm.Enabled=false;ack.CheckedChanged+=(s,e)=>confirm.Enabled=ack.Checked;
          layout.Controls.Add(ack,0,3);
        }else dialog.AcceptButton=confirm;
        dialog.CancelButton=back;
        actions.Controls.AddRange(new Control[]{confirm,back});layout.Controls.Add(actions,0,4);
        dialog.Controls.Add(layout);
        dialog.Shown+=(s,e)=>{
          FitButtons(dialog,(int)dialog.CurrentAutoScaleDimensions.Width);
          dialog.MinimumSize=new Size(Math.Min(dialog.Width,Pixels(465)),Math.Min(dialog.Height,Pixels(372)));
          summary.Select(0,0);summary.ScrollToCaret();back.Focus();
        };
        return ShowEditorDialog(dialog)==DialogResult.OK;
      }
    }

    sealed class SaveProgress:Control
    {
      readonly Timer pulse=new Timer{Interval=40};
      int value;
      ProgressBarStyle style=ProgressBarStyle.Marquee;
      public int Value {get{return value;}set{this.value=value;Invalidate();}}
      public ProgressBarStyle Style {get{return style;}set{style=value;Animate();}}
      public SaveProgress()
      {
        DoubleBuffered=true;AccessibleRole=AccessibleRole.ProgressBar;
        AccessibleName="Operation progress";TabStop=false;
        VisibleChanged+=(s,e)=>Animate();
        pulse.Tick+=(s,e)=>Invalidate();
      }
      void Animate(){pulse.Enabled=Visible&&style==ProgressBarStyle.Marquee;Invalidate();}
      protected override void Dispose(bool disposing){if(disposing)pulse.Dispose();base.Dispose(disposing);}
      protected override void OnPaint(PaintEventArgs e)
      {
        if(Width<2||Height<2)return;
        var g=e.Graphics;g.Clear(Surface);
        g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        int h=Math.Max(2,Height*2/3),y=(Height-h)/2;
        bool moving=style==ProgressBarStyle.Marquee;
        int width=moving?Width/4:Width*value/100;
        int x=moving?(int)((Width-width)*(.5+.5*Math.Sin(Environment.TickCount/340.0))):0;
        using(var rail=Rounded(new Rectangle(0,y,Width,h),h/2))
        using(var brush=new SolidBrush(Blend(Surface,Ink,15)))g.FillPath(brush,rail);
        if(width>1)using(var bar=Rounded(new Rectangle(x,y,width,h),h/2))
        using(var brush=new SolidBrush(night?Mint:Blend(Mint,Teal,35)))g.FillPath(brush,bar);
      }
    }

    // Store edit data only. Artwork and media stay on disk.
    sealed class EditState
    {
      public string Label;
      public Dictionary<string,string> Tags;
      public string[] Chapters;
      public int ChapterIndex;
      public Track[] Tracks, Subtitles;
      public bool Extended, Dirty;
      public string[] Queue;
    }

    readonly List<EditState> undo=new List<EditState>(),redo=new List<EditState>();
    bool historyEnabled=true;
    Chapter typingChapter;

    void ClearHistory()
    {
      undo.Clear();redo.Clear();typingChapter=null;
    }
    EditState Snapshot(string label,bool queueOnly)
    {
      if(queueOnly)return new EditState{Label=label,Queue=queue.Items.Cast<string>().ToArray()};
      var copies=media.Tracks.Concat(order).Distinct().ToDictionary(t=>t,t=>t.Copy());
      return new EditState{
        Label=label,Tags=new Dictionary<string,string>(changes,StringComparer.OrdinalIgnoreCase),
        Chapters=media.ChapterList.Select(c=>c.Title).ToArray(),ChapterIndex=chapterRows.SelectedIndex,
        Tracks=media.Tracks.Select(t=>copies[t]).ToArray(),Subtitles=order.Select(t=>copies[t]).ToArray(),
        Extended=extended.Checked,Dirty=trackDirty
      };
    }
    void Remember(string label,Chapter typing=null,bool queueOnly=false)
    {
      if(!historyEnabled||media==null||loading)return;
      if(typing!=null&&typing==typingChapter)return;
      typingChapter=typing;
      undo.Add(Snapshot(label,queueOnly));
      if(undo.Count>50)undo.RemoveAt(0);
      redo.Clear();
    }
    void StepHistory(bool forward)
    {
      if(busy!=null||media==null||!historyEnabled)return;
      grid.EndEdit();
      typingChapter=null;
      var source=forward?redo:undo;
      if(source.Count==0)return;
      var state=source.Last();source.RemoveAt(source.Count-1);
      (forward?undo:redo).Add(Snapshot(state.Label,state.Queue!=null));
      if(state.Queue!=null)ApplyOrder(state.Queue);
      else{
        loading=true;
        changes.Clear();foreach(var pair in state.Tags)changes.Add(pair.Key,pair.Value);
        for(int i=0;i<state.Chapters.Length;i++)media.ChapterList[i].Title=state.Chapters[i];
        media.Tracks.Clear();media.Tracks.AddRange(state.Tracks);
        order.Clear();order.AddRange(state.Subtitles);
        extended.Checked=state.Extended;trackDirty=state.Dirty;
        loading=false;
        int scroll=grid.FirstDisplayedScrollingRowIndex;
        FillGrid();
        if(scroll>=0&&scroll<grid.RowCount)grid.FirstDisplayedScrollingRowIndex=scroll;
        FillChapters();
        if(state.ChapterIndex>=0)chapterRows.SelectedIndex=state.ChapterIndex;
        ForgetTile(media.Path);ShowTracks();
        if(chapterTitle.Focused)chapterTitle.SelectAll();
      }
      status.Text=(forward?"Redid ":"Undid ")+state.Label+(HasEdits?"   ·   Unsaved changes":"");
    }
    void ApplyOrder(string[] paths)
    {
      var selected=queue.SelectedItem;
      int top=queue.TopIndex;
      selecting=true;queue.BeginUpdate();
      try{
        // Never resurrect removed files or lose later additions.
        var current=queue.Items.Cast<string>().ToList();
        var ordered=paths.Intersect(current).Concat(current.Except(paths)).ToArray();
        queue.Items.Clear();queue.Items.AddRange(ordered);
        queue.SelectedItem=selected;
        if(top>=0&&top<queue.Items.Count)queue.TopIndex=top;
      }finally{queue.EndUpdate();selecting=false;}
    }
    void ReorderQueue(int from,int to)
    {
      if(busy!=null||from==to)return;
      var paths=queue.Items.Cast<string>().ToList();
      if(from<0||to<0||from>=paths.Count||to>=paths.Count)return;
      Remember("queue move",null,true);
      var path=paths[from];paths.RemoveAt(from);paths.Insert(to,path);
      ApplyOrder(paths.ToArray());
      queue.TopIndex=Math.Max(0,Math.Min(queue.TopIndex,to));
      status.Text="Moved to position "+(to+1)+" of "+paths.Count;
    }

    // Delay selection until mouse-up. Native ListBox selects on mouse-down,
    // which would open the dragged file and prompt to discard current edits.
    sealed class FileQueue:ListBox
    {
      public Action<int,int> Reorder;
      public Action<int,Keys> Pick;
      int start=-1,slot=-1;
      Point origin;
      public void DrawInsertion(DrawItemEventArgs e,Color color)
      {
        if(slot<0||e.Index<0)return;
        int y=slot==e.Index?e.Bounds.Top:slot==e.Index+1?e.Bounds.Bottom-2:-1;
        if(y>=0)using(var brush=new SolidBrush(color))e.Graphics.FillRectangle(brush,0,y,Width,2);
      }
      protected override void OnMouseCaptureChanged(EventArgs e)
      {
        if(!Capture){start=slot=-1;Cursor=Cursors.Default;Invalidate();}
        base.OnMouseCaptureChanged(e);
      }
      protected override void WndProc(ref Message m)
      {
        const int Down=0x201,Up=0x202,Move=0x200;
        if(m.Msg==Down||m.Msg==Up||m.Msg==Move){
          var pt=new Point(m.LParam.ToInt32());
          if(m.Msg==Down&&Reorder!=null&&(start=IndexFromPoint(pt))>=0){
            origin=pt;Focus();Capture=true;return;
          }
          if(start>=0&&m.Msg==Move){
            if(slot<0&&Math.Abs(pt.Y-origin.Y)<SystemInformation.DragSize.Height)return;
            Cursor=Cursors.SizeNS;
            if(pt.Y<0&&TopIndex>0)TopIndex--;
            if(pt.Y>Height&&TopIndex+1<Items.Count)TopIndex++;
            slot=Math.Max(0,Math.Min(Items.Count,TopIndex+(pt.Y+ItemHeight/2)/ItemHeight));
            Invalidate();return;
          }
          if(start>=0&&m.Msg==Up){
            int from=start,to=slot;
            Capture=false;
            if(!ClientRectangle.Contains(pt)||from>=Items.Count)return;
            if(to<0){if(Pick!=null)Pick(from,ModifierKeys);else SelectedIndex=from;}
            else Reorder(from,to>from?to-1:to);
            return;
          }
        }
        base.WndProc(ref m);
      }
    }
  }
}
