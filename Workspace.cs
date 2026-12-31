using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Collections.Generic;

namespace MediaMetadataEditor
{
  internal sealed partial class Editor
  {
    static readonly string[][] Presets={
      "title:Title|artist:Artist|album:Album|album_artist:Album artist|date:Date / year|genre:Genre|comment:Comment|description:Description|copyright:Copyright|language:Language".Split('|'),
      "title:Book title|artist:Author / artist|album:Book / album|album_artist:Album artist|composer:Composer|narrator:Narrator|author:Author|publisher:Publisher|series:Series|series-part:Series number|isbn:ISBN|track:Track / total|disc:Disc / total|genre:Genre|date:Publication date|description:Description|synopsis:Synopsis|language:Language|media_type:Media type|copyright:Copyright".Split('|'),
      "title:Title|date:Release date|genre:Genre|description:Description|synopsis:Synopsis|director:Director|producer:Producer|writer:Writer|actors:Cast|studio:Studio|show:Show|season_number:Season number|episode_sort:Episode number|episode_id:Episode ID|network:Network|media_type:Media type|hd_video:HD video flag|rating:Rating|copyright:Copyright|language:Language".Split('|'),
      "title:Title|artist:Artist|album:Album|album_artist:Album artist|composer:Composer|performer:Performer|conductor:Conductor|track:Track / total|disc:Disc / total|date:Date / year|genre:Genre|grouping:Grouping|compilation:Compilation flag|lyrics:Lyrics|bpm:BPM|isrc:ISRC|publisher:Publisher|comment:Comment|copyright:Copyright|title-sort:Title sort|artist-sort:Artist sort|album-sort:Album sort|album_artist-sort:Album artist sort|composer-sort:Composer sort".Split('|')
    };
    TabPage[] fullTabs;
    Button customTagButton;
    void BuildWork()
    {
      work.Dock=DockStyle.Fill;
      var layout=Rows(Canvas,0,23,51,-1);
      layout.Controls.Add(LabelOf("WORKSPACE",9,Muted),0,0);
      title.Dock=DockStyle.Fill;title.AutoEllipsis=true;layout.Controls.Add(title,0,1);
      tabs.Dock=DockStyle.Fill;tabs.DrawMode=TabDrawMode.OwnerDrawFixed;tabs.SizeMode=TabSizeMode.Fixed;tabs.ItemSize=new Size(105,36);
      tabs.DrawItem+=(s,e)=>{
        if(!advanced){DrawSimpleTab(e);return;}
        bool chosen=e.Index==tabs.SelectedIndex;
        using(var brush=new SolidBrush(chosen?White:Canvas))e.Graphics.FillRectangle(brush,e.Bounds);
        TextRenderer.DrawText(e.Graphics,tabs.TabPages[e.Index].Text,Font,e.Bounds,chosen?Teal:Muted,
          TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
        if(chosen)using(var brush=new SolidBrush(Mint))e.Graphics.FillRectangle(brush,e.Bounds.X+5,e.Bounds.Bottom-3,e.Bounds.Width-10,3);
      };
      tabs.SelectedIndexChanged+=(s,e)=>{tabs.Invalidate();RefreshCover();};
      var tagPage=Page("≡  Tags");
      var tagLayout=Rows(White,0,43,-1,38);
      var tools=Flow();
      fields.Width=123;fields.DropDownStyle=ComboBoxStyle.DropDownList;fields.Margin=new Padding(0,5,10,0);
      fields.Items.AddRange(new object[]{"Common","Audiobook","Movie & TV","Music","All tags"});fields.SelectedIndex=0;
      fields.SelectedIndexChanged+=(s,e)=>{if(!loading)FillGrid();};
      tools.Controls.Add(fields);
      customTagButton=ButtonOf("＋  Custom tag",CustomTag,Canvas,Ink); tools.Controls.Add(customTagButton);
      tools.Controls.Add(ButtonOf("↶  Reset tags",()=>{grid.EndEdit();changes.Clear();FillGrid();},Canvas,Ink));
      tagLayout.Controls.Add(tools,0,0);
      SetupGrid();tagLayout.Controls.Add(grid,0,1);
      var note=LabelOf("Double-click a value to edit. Clear a value to remove its tag.",9,Muted);
      note.Margin=new Padding(0,8,0,0);tagLayout.Controls.Add(note,0,2);tagPage.Controls.Add(tagLayout);
      TrackPage("▤  Subtitles",subs,"Drop subtitle files here. Drag rows or use ↑ and ↓ to reorder.",
        ButtonOf("＋  Add",ChooseSubtitles,Teal,White),
        ButtonOf("↑",()=>MoveSubtitle(subs.SelectedIndex,subs.SelectedIndex-1),Canvas,Ink),
        ButtonOf("↓",()=>MoveSubtitle(subs.SelectedIndex,subs.SelectedIndex+1),Canvas,Ink),
        ButtonOf("✎  Edit",EditSubtitle,Canvas,Ink),
        ButtonOf("⇩  Extract",()=>Extract(subs),Canvas,Ink),
        ButtonOf("−  Remove",RemoveSubtitle,Canvas,Ink));
      TrackPage("♫  Audio",audio,"Select an audio track to remove or restore it before saving.",
        ButtonOf("−  Remove / restore",ToggleAudio,Canvas,Ink));
      BuildArtwork();
      subs.MouseDown+=(s,e)=>{drag=subs.IndexFromPoint(e.Location);dragY=e.Y;};
      subs.MouseMove+=(s,e)=>{
        if(busy!=null||e.Button!=MouseButtons.Left||drag<0||Math.Abs(e.Y-dragY)<5)return;
        int item=drag;drag=-1;subs.DoDragDrop(item,DragDropEffects.Move);
      };
      subs.DragEnter+=(s,e)=>{if(busy==null&&e.Data.GetDataPresent(typeof(int)))e.Effect=DragDropEffects.Move;};
      subs.DragOver+=(s,e)=>{
        if(!e.Data.GetDataPresent(typeof(int)))return;
        int item=subs.IndexFromPoint(subs.PointToClient(new Point(e.X,e.Y)));
        if(item>=0)subs.SelectedIndex=item;
      };
      subs.DragDrop+=(s,e)=>{
        if(busy!=null||!e.Data.GetDataPresent(typeof(int)))return;
        int item=subs.IndexFromPoint(subs.PointToClient(new Point(e.X,e.Y)));
        MoveSubtitle((int)e.Data.GetData(typeof(int)),item<0?order.Count-1:item);
      };
      fullTabs=tabs.TabPages.Cast<TabPage>().ToArray();
      layout.Controls.Add(tabs,0,2);work.Controls.Add(layout);stage.Controls.Add(work);
    }
    readonly PictureBox coverView=new PictureBox{Dock=DockStyle.Fill,SizeMode=PictureBoxSizeMode.Zoom,BackColor=Canvas,Margin=Padding.Empty};
    readonly Label coverHint=LabelOf("",10,Muted);
    TableLayoutPanel coverLayout;
    Button changeCover,exportCover;
    CancellationTokenSource coverLoad;
    Track displayedCover;
    bool updatingArt;

    void SizeTabs()
    {
      int side=ClientSize.Width<Pixels(650)?94:118;
      int height=Math.Max(46,Math.Min(102,(int)((ClientSize.Height- Pixels(247))*48.0/LayoutDpi())));
      tabs.ItemSize=advanced?new Size(Pixels(105),Pixels(36)):new Size(Pixels(height),Pixels(side));
    }

    void DrawSimpleTab(DrawItemEventArgs e)
    {
      if(e.Index<0||e.Index>=tabs.TabCount)return;
      bool active=e.Index==tabs.SelectedIndex;
      var area=Rectangle.Inflate(e.Bounds,-Pixels(3),-Pixels(3));
      var g=e.Graphics;
      var state=g.Save();
      g.SmoothingMode=SmoothingMode.AntiAlias;
      using(var background=new SolidBrush(Canvas))g.FillRectangle(background,e.Bounds);
      using(var tile=Rounded(area,Pixels(13)))
      using(var fill=new SolidBrush(active?Mint:Color.FromArgb(230,241,241)))
        g.FillPath(fill,tile);
      int icon=Math.Min(Pixels(46),Math.Max(0,area.Height-Pixels(34)));
      if(icon>=Pixels(15)){
        g.TranslateTransform(area.Left+(area.Width-icon)/2f,area.Top+Pixels(5));
        g.ScaleTransform(icon/48f,icon/48f);
        using(var outline=new Pen(Navy,3){LineJoin=LineJoin.Round,StartCap=LineCap.Round,EndCap=LineCap.Round})
        using(var accent=new SolidBrush(Color.FromArgb(255,185,98))){
          if(e.Index==0){
            var points=new[]{new Point(5,9),new Point(25,6),new Point(44,25),new Point(25,44),new Point(6,25)};
            g.FillPolygon(accent,points);
            g.DrawPolygon(outline,points);
            g.FillEllipse(Brushes.White,11,12,8,8);
            g.DrawEllipse(outline,11,12,8,8);
            g.DrawLine(outline,22,28,29,21);
            g.DrawLine(outline,27,33,34,26);
          }else{
            using(var frame=Rounded(new Rectangle(4,6,40,36),6)){
              g.FillPath(Brushes.White,frame);
              g.DrawPath(outline,frame);
            }
            g.FillEllipse(accent,28,11,10,10);
            var hills=new[]{new Point(9,35),new Point(19,21),new Point(27,31),new Point(33,26),new Point(39,35)};
            g.DrawLines(outline,hills);
          }
        }
      }
      g.Restore(state);
      var label=new Rectangle(area.Left,area.Top+(icon>=Pixels(15)?icon+Pixels(5):0),area.Width,area.Height-(icon>=Pixels(15)?icon+Pixels(5):0));
      using(var bold=new Font("Segoe UI Black",area.Width<Pixels(100)?10:11,FontStyle.Bold))
        TextRenderer.DrawText(g,tabs.TabPages[e.Index].Text,bold,label,Navy,
          TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPadding);
      if(active&&tabs.Focused)ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(area,-3,-3));
    }

    void BuildArtwork()
    {
      var page=Page("▧  Artwork");
      coverLayout=Rows(White,0,30,0,-1,44);
      coverHint.Dock=DockStyle.Fill;
      coverHint.AutoSize=false;
      coverHint.AutoEllipsis=true;
      coverLayout.Controls.Add(coverHint,0,0);
      ListStyle(art,Canvas);
      art.DrawItem+=(s,e)=>{
        if(e.Index<0)return;
        var track=(Track)art.Items[e.Index];
        DrawRow(e,art,"▧   "+(e.Index+1)+"    "+(String.IsNullOrWhiteSpace(track.Name)?"Embedded cover":track.Name),false);
      };
      art.SelectedIndexChanged+=(s,e)=>RefreshCover();
      coverLayout.Controls.Add(art,0,1);
      coverLayout.Controls.Add(coverView,0,2);
      coverView.Cursor=Cursors.Hand;
      coverView.Click+=(s,e)=>ChooseArtwork();
      var actions=Flow();
      changeCover=ButtonOf("＋  Add cover…",ChooseArtwork,Teal,White);
      exportCover=ButtonOf("⇩  Extract…",()=>Extract(art),Canvas,Ink);
      actions.Controls.AddRange(new Control[]{changeCover,exportCover});
      coverLayout.Controls.Add(actions,0,3);
      page.Controls.Add(coverLayout);
      FormClosed+=(s,e)=>ClearPreview();
    }

    void ClearPreview()
    {
      if(coverLoad!=null)coverLoad.Cancel();
      displayedCover=null;
      var previous=coverView.Image;
      coverView.Image=null;
      if(previous!=null)previous.Dispose();
    }

    async void RefreshCover()
    {
      if(updatingArt||fullTabs==null||IsDisposed||Disposing)return;
      var selected=art.SelectedItem as Track;
      if(media==null||tabs.SelectedTab!=fullTabs[3]){
        ClearPreview();
        return;
      }
      if(selected!=null&&selected==displayedCover)return;
      ClearPreview();
      exportCover.Enabled=selected!=null;
      changeCover.Text=selected==null?"＋  Add cover…":"↻  Replace…";
      FitButtons(coverLayout,LayoutDpi());
      coverHint.Text=selected==null?"Drop a JPG or PNG here to add a cover.":"Loading cover…";
      if(selected==null)return;
      displayedCover=selected;
      var source=media;
      var folder=ffmpegFolder;
      var request=new CancellationTokenSource();
      coverLoad=request;
      try{
        var image=await Task.Run(()=>LoadCover(source,selected,folder,request.Token));
        if(request.IsCancellationRequested||IsDisposed){image.Dispose();return;}
        coverView.Image=image;
        coverHint.Text=image.Width+" × "+image.Height+"   ·   "+(selected.External==null?"Drop a JPG or PNG to replace.":"New cover   ·   Save to apply.");
      }
      catch(OperationCanceledException){}
      catch(Exception){
        if(!request.IsCancellationRequested&&!IsDisposed)
          coverHint.Text="Preview unavailable. You can still extract or replace this cover.";
      }
      finally{
        if(coverLoad==request)coverLoad=null;
        request.Dispose();
      }
    }

    static Bitmap LoadCover(Media source,Track selected,string folder,CancellationToken token)
    {
      string temporary=null;
      try{
        string file=selected.External;
        if(file==null){
          temporary=Path.Combine(Path.GetTempPath(),"media-cover-"+Guid.NewGuid().ToString("N")+ExtractionExtension(selected));
          new MediaTools(folder).Extract(source,selected,temporary,token);
          file=temporary;
        }
        token.ThrowIfCancellationRequested();
        using(var image=Image.FromFile(file))
          return new Bitmap(image);
      }
      finally{
        if(temporary!=null&&File.Exists(temporary))File.Delete(temporary);
      }
    }

    void ToggleMode(){if(busy==null)ToggleMode(!advanced);}

    void ToggleMode(bool enabled)
    {
      var current=tabs.SelectedTab;
      if(media!=null)grid.EndEdit();
      advanced=enabled;
      tabs.TabPages.Clear();
      tabs.Alignment=advanced?TabAlignment.Top:TabAlignment.Left;
      tabs.Multiline=!advanced;
      SizeTabs();
      fullTabs[0].Text=advanced?"≡  Tags":"Basic tags";
      fullTabs[3].Text=advanced?"▧  Artwork":"Cover art";
      if(advanced)tabs.TabPages.AddRange(fullTabs);
      else tabs.TabPages.AddRange(new[]{fullTabs[0],fullTabs[3]});
      tabs.SelectedTab=current!=null&&tabs.TabPages.Contains(current)?current:fullTabs[0];
      fields.Visible=customTagButton.Visible=replace.Visible=advanced;
      mode.Text=advanced?"✦  Simple mode":"✦  Advanced";
      if(media!=null)FillGrid();
      ApplyResponsiveLayout();
      UpdateUI();
    }

    TabPage Page(string text)
    {
      var page=new TabPage(text){Padding=new Padding(11),BackColor=White,UseVisualStyleBackColor=false};
      tabs.TabPages.Add(page);return page;
    }
    void TrackPage(string name,ListBox list,string hint,params Button[] buttons)
    {
      var page=Page(name);
      var layout=Rows(White,0,37,-1,42);
      layout.Controls.Add(LabelOf(hint,9,Muted),0,0);
      ListStyle(list,Canvas);
      list.DrawItem+=(s,e)=>{
        if(e.Index<0)return;
        var track=(Track)list.Items[e.Index];
        string text=list==art?(String.IsNullOrWhiteSpace(track.Name)?"Embedded cover":track.Name)+"    ·    "+track.Codec+(track.ArtworkSource!=null?"    ·    pending save":""):track.ToString();
        string icon=list==subs?"☰  "+(e.Index+1)+"     ":list==audio?"♫    ":"▧    ";
        DrawRow(e,list,icon+text+(track.Removed?"    ·    pending removal":""),false);
      };
      layout.Controls.Add(list,0,1);
      var actions=Flow();actions.Controls.AddRange(buttons);layout.Controls.Add(actions,0,2);
      page.Controls.Add(layout);
    }
    void SetupGrid()
    {
      grid.Dock=DockStyle.Fill;grid.BackgroundColor=White;grid.BorderStyle=BorderStyle.None;
      grid.GridColor=Color.FromArgb(216,228,229);grid.CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal;
      grid.ColumnHeadersBorderStyle=DataGridViewHeaderBorderStyle.None;grid.EnableHeadersVisualStyles=false;
      grid.ColumnHeadersDefaultCellStyle.BackColor=Canvas;grid.ColumnHeadersDefaultCellStyle.ForeColor=Muted;
      grid.RowTemplate.Height=31;grid.ColumnHeadersHeight=33;
      grid.DefaultCellStyle.Padding=new Padding(5,0,5,0);
      grid.DefaultCellStyle.SelectionBackColor=Color.FromArgb(218,248,240);grid.DefaultCellStyle.SelectionForeColor=Ink;
      grid.RowHeadersVisible=false;grid.MultiSelect=false;
      grid.AllowUserToAddRows=grid.AllowUserToDeleteRows=grid.AllowUserToResizeRows=false;
      grid.EditMode=DataGridViewEditMode.EditOnKeystrokeOrF2;
      grid.Columns.Add(new DataGridViewTextBoxColumn{HeaderText="Field",ReadOnly=true,Width=160,SortMode=DataGridViewColumnSortMode.NotSortable});
      grid.Columns.Add(new DataGridViewTextBoxColumn{HeaderText="Value",AutoSizeMode=DataGridViewAutoSizeColumnMode.Fill,SortMode=DataGridViewColumnSortMode.NotSortable});
      grid.CellEndEdit+=(s,e)=>{
        if(loading||media==null||e.RowIndex<0||e.ColumnIndex!=1)return;
        var row=grid.Rows[e.RowIndex];SetTag((string)row.Tag,Convert.ToString(row.Cells[1].Value));
      };
      grid.CellDoubleClick+=(s,e)=>{
        if(e.RowIndex<0||e.ColumnIndex!=1)return;
        grid.EndEdit();
        var row=grid.Rows[e.RowIndex];
        string value=EditText(Convert.ToString(row.Cells[0].Value),Convert.ToString(row.Cells[1].Value),true);
        if(value==null)return;
        SetTag((string)row.Tag,value);row.Cells[1].Value=value;
      };
    }
    void FillGrid()
    {
      if(media==null)return;
      grid.EndEdit();loading=true;grid.Rows.Clear();
      int index=advanced?Math.Max(0,fields.SelectedIndex):0;
      var keys=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
      foreach(string field in index==4?Presets.SelectMany(p=>p):Presets[index]){
        string[] parts=field.Split(':');
        if(!keys.ContainsKey(parts[0]))keys.Add(parts[0],index==4?parts[0]:parts[1]);
      }
      if(index==4)foreach(string key in media.Tags.Keys.Concat(changes.Keys).OrderBy(x=>x,StringComparer.OrdinalIgnoreCase))
        if(!keys.ContainsKey(key))keys.Add(key,key);
      foreach(var field in keys){
        string value;
        if(!changes.TryGetValue(field.Key,out value))media.Tags.TryGetValue(field.Key,out value);
        int row=grid.Rows.Add(field.Value,value??"");
        grid.Rows[row].Tag=field.Key;
        if(field.Key=="media_type")grid.Rows[row].Cells[1].ToolTipText="MP4 examples: 2 audiobook, 6 music video, 9 movie, 10 TV show.";
      }
      loading=false;
    }
    void SetTag(string key,string value)
    {
      string old;media.Tags.TryGetValue(key,out old);value=value??"";
      if((old??"")==value)changes.Remove(key);else changes[key]=value;
    }
    void CustomTag()
    {
      if(media==null)return;
      grid.EndEdit();
      string key=EditText("Custom tag key","",false);
      if(String.IsNullOrWhiteSpace(key))return;
      key=key.Trim();
      if(key.IndexOfAny(new[]{'=', '\r', '\n', '\0'})>=0){Notice("Use a key without equals signs or line breaks.");return;}
      string before;if(!changes.TryGetValue(key,out before))media.Tags.TryGetValue(key,out before);
      string after=EditText(key,before??"",true);if(after==null)return;
      SetTag(key,after);fields.SelectedIndex=4;FillGrid();
    }
    string EditText(string caption,string value,bool multiline)
    {
      using(var dialog=Dialog(caption,new Size(425,multiline?225:104))){
        var layout=Rows(White,12,-1,42);
        var input=new TextBox{Text=value??"",Multiline=multiline,Dock=multiline?DockStyle.Fill:DockStyle.Top,
          AcceptsReturn=multiline,ScrollBars=multiline?ScrollBars.Vertical:ScrollBars.None};
        layout.Controls.Add(input,0,0);DialogActions(dialog,layout,1);dialog.Controls.Add(layout);
        return ShowEditorDialog(dialog)==DialogResult.OK?input.Text:null;
      }
    }
    Form Dialog(string caption,Size size)
    {
      return new Form{Text=caption,ClientSize=size,StartPosition=FormStartPosition.CenterParent,Font=Font,
        FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,ShowInTaskbar=false,BackColor=White};
    }
    DialogResult ShowEditorDialog(Form dialog)
    {
      dialog.SuspendLayout();
      dialog.AutoScaleDimensions=new SizeF(96,96);
      dialog.AutoScaleMode=AutoScaleMode.Dpi;
      dialog.ResumeLayout(true);
      return dialog.ShowDialog(this);
    }

    static void DialogActions(Form dialog,TableLayoutPanel layout,int row)
    {
      var actions=Flow();actions.FlowDirection=FlowDirection.RightToLeft;
      var ok=ButtonOf("Apply",()=>dialog.DialogResult=DialogResult.OK,Teal,White);
      var cancelEdit=ButtonOf("Cancel",()=>dialog.DialogResult=DialogResult.Cancel,Canvas,Ink);
      actions.Controls.AddRange(new Control[]{ok,cancelEdit});layout.Controls.Add(actions,0,row);
      dialog.AcceptButton=ok;dialog.CancelButton=cancelEdit;
      dialog.Shown+=(sender,args)=>FitButtons(dialog,(int)dialog.CurrentAutoScaleDimensions.Width);
    }
  }
}








