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
    readonly Panel[] fullTabs=new Panel[5];
    readonly Button[] nav=new Button[5];
    readonly Panel body=new Panel{Dock=DockStyle.Fill,Margin=Padding.Empty};
    readonly Panel gridFrame=new Panel{Dock=DockStyle.Fill,Margin=Padding.Empty};
    readonly ToolTip navTips=new ToolTip();
    int activePage,pageCount;
    Button customTagButton;
    TableLayoutPanel tagLayout;
    void BuildWork()
    {
      work.Dock=DockStyle.Fill;
      var layout=Rows(Canvas,0,0,46,-1);
      
      var heading=new Panel{Dock=DockStyle.Fill,Margin=Padding.Empty,BackColor=Canvas};
      var format=new Panel{Dock=DockStyle.Right,Width=46};
      format.Paint+=(s,e)=>{
        if(media==null)return;
        e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
        Chip(e.Graphics,Path.GetExtension(media.Path).TrimStart('.').ToUpperInvariant(),0,(format.Height-Pixels(18))/2,Canvas);
      };
      title.TextChanged+=(s,e)=>format.Invalidate();
      title.Dock=DockStyle.Fill;title.AutoEllipsis=true;
      heading.Controls.Add(title);heading.Controls.Add(format);layout.Controls.Add(heading,0,1);
      var tagPage=Page("≡  Tags");
      tagLayout=Rows(Canvas,0,43,-1,38);
      var tools=Flow();
      fields=ButtonOf(presetNames[0]+"  ▾",PickPreset,Surface,Ink);
      tools.Controls.Add(fields);
      customTagButton=ButtonOf("＋  Custom tag",CustomTag,Canvas,Ink); tools.Controls.Add(customTagButton);
      tools.Controls.Add(ButtonOf("⟲  Reset tags",()=>{grid.EndEdit();if(changes.Count>0)Remember("tag reset");changes.Clear();FillGrid();RefreshTitle();EditStatus();},Canvas,Ink));
      tagLayout.Controls.Add(tools,0,0);
      SetupGrid();
      gridFrame.Controls.Add(grid);
      tagLayout.Controls.Add(gridFrame,0,1);
      gridFrame.SizeChanged+=(s,e)=>gridFrame.Invalidate();
      gridFrame.Paint+=(s,e)=>PaintCorners(e.Graphics,gridFrame,Pixels(20),Canvas);
      grid.Paint+=(s,e)=>{
        if(grid.Rows.Count>0&&grid.Columns.Count>0){
          int bottom=grid.GetRowDisplayRectangle(grid.Rows.Count-1,false).Bottom;
          if(bottom>grid.ColumnHeadersHeight&&bottom<grid.ClientSize.Height)
            using(var brush=new SolidBrush(FieldShade))
              e.Graphics.FillRectangle(brush,0,bottom,grid.Columns[0].Width,grid.ClientSize.Height-bottom);
        }
        var bar=grid.Controls.OfType<VScrollBar>().FirstOrDefault();
        if(bar!=null&&bar.Visible){
          using(var bg=new SolidBrush(Surface))e.Graphics.FillRectangle(bg,bar.Left,bar.Bottom,bar.Width,Pixels(18));
          using(var brush=new SolidBrush(Header))e.Graphics.FillRectangle(brush,bar.Left,0,bar.Width,grid.ColumnHeadersHeight);
        }
        PaintCorners(e.Graphics,grid,Pixels(19),gridFrame.BackColor);
        var state=e.Graphics.Save();
        e.Graphics.TranslateTransform(-grid.Left,-grid.Top);
        PaintCorners(e.Graphics,gridFrame,Pixels(20),Canvas);
        e.Graphics.Restore(state);
      };
      grid.SizeChanged+=(s,e)=>grid.Invalidate();
      grid.Scroll+=(s,e)=>grid.Invalidate();
      var scroll=grid.Controls.OfType<VScrollBar>().First();
      scroll.HandleCreated+=(s,e)=>ThemeScroll(scroll);
      scroll.LocationChanged+=(s,e)=>PlaceScroll(scroll);
      scroll.SizeChanged+=(s,e)=>PlaceScroll(scroll);
      grid.ColumnHeadersHeightChanged+=(s,e)=>PlaceScroll(scroll);
      var note=LabelOf("Click a value to edit. Clear a value to remove its tag.",9,Muted);
      note.Margin=new Padding(0,8,0,0);tagLayout.Controls.Add(note,0,2);tagPage.Controls.Add(tagLayout);
      TrackPage("▤  Subtitles",subs,"Drag tracks or use the arrows to change subtitle order.",
        ButtonOf("＋  Add",ChooseSubtitles,Mint,Navy),
        ButtonOf("↑",()=>MoveSubtitle(subs.SelectedIndex,subs.SelectedIndex-1),Canvas,Ink),
        ButtonOf("↓",()=>MoveSubtitle(subs.SelectedIndex,subs.SelectedIndex+1),Canvas,Ink),
        ButtonOf("✎  Edit",EditSubtitle,Canvas,Ink),
        ButtonOf("⇩  Extract",()=>Extract(subs),Canvas,Ink),
        ButtonOf("−  Remove",RemoveSubtitle,Canvas,Ink));
      TrackPage("♫  Audio",audio,"Select an audio track to remove or restore it before saving.",
        ButtonOf("−  Remove / restore",ToggleAudio,Canvas,Ink));
      BuildArtwork();
      BuildChapters();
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
      body.Resize+=(s,e)=>SizeTabs();
      FormClosed+=(s,e)=>navTips.Dispose();
      layout.Controls.Add(body,0,2);work.Controls.Add(layout);stage.Controls.Add(work);
    }
    readonly PictureBox coverView=new PictureBox{Dock=DockStyle.Fill,SizeMode=PictureBoxSizeMode.Zoom,BackColor=Canvas,Margin=Padding.Empty};
    readonly Label coverHint=LabelOf("",10,Muted);
    TableLayoutPanel coverLayout;
    Button changeCover,exportCover,removeCover;
    CancellationTokenSource coverLoad;
    Track displayedCover;
    bool updatingArt;

    void PlaceScroll(VScrollBar bar)
    {
      int y=grid.ColumnHeadersHeight;
      int height=Math.Max(0,grid.ClientSize.Height-y-Pixels(18));
      if(bar.Top!=y||bar.Height!=height)bar.SetBounds(bar.Left,y,bar.Width,height);
    }

    void PaintCorners(Graphics g,Control control,int radius,Color color)
    {
      if(control.Width<=0||control.Height<=0)return;
      int split=control.Height/2;
      using(var brush=new SolidBrush(color))
      for(int half=0;half<2;half++){
        var state=g.Save();
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.SetClip(new Rectangle(0,half*split,control.Width,half==0?split:control.Height-split),CombineMode.Intersect);
        using(var cutout=Rounded(control.ClientRectangle,radius+(half==0?Pixels(3):0))){
          cutout.AddRectangle(Rectangle.Inflate(control.ClientRectangle,1,1));
          g.FillPath(brush,cutout);
        }
        g.Restore(state);
      }
    }

    static void RoundControl(Control control,int radius)
    {
      if(control.Width<2||control.Height<2)return;
      using(var shape=Rounded(control.ClientRectangle,radius))
        control.Region=new Region(shape);
    }

    sealed class QueueTile
    {
      public string Name,Kind;
      public Bitmap Image;
      public readonly CancellationTokenSource Load=new CancellationTokenSource();
    }
    readonly Dictionary<string,QueueTile> tiles=new Dictionary<string,QueueTile>(StringComparer.OrdinalIgnoreCase);
    readonly SemaphoreSlim tileWorker=new SemaphoreSlim(1);
    void ForgetTile(string path)
    {
      QueueTile tile;
      if(!tiles.TryGetValue(path,out tile))return;
      tiles.Remove(path);
      tile.Load.Cancel();tile.Load.Dispose();
      if(tile.Image!=null)tile.Image.Dispose();
    }
    void ClearTiles(){foreach(string key in tiles.Keys.ToArray())ForgetTile(key);}

    static string MediaKind(string path,Media file)
    {
      string ext=Path.GetExtension(path).ToLowerInvariant();
      if(file==null)return ext==".m4b"?"Audiobook":ext==".mp4"||ext==".mkv"?"Video":"Music";
      if(file.Tracks.Any(t=>t.Kind=="video"&&!t.Cover))return "Video";
      string genre;
      return ext==".m4b"||(file.Tags.TryGetValue("genre",out genre)&&
        genre.Replace(" ","").IndexOf("audiobook",StringComparison.OrdinalIgnoreCase)>=0)?"Audiobook":"Music";
    }

    async void ReadTile(string path,QueueTile tile,ListBox list)
    {
      var token=tile.Load.Token;
      var folder=ffmpegFolder;
      var current=media!=null&&media.Path==path?media:null;
      var cover=current==null?null:current.Tracks.FirstOrDefault(t=>t.Cover&&!t.Removed);
      try{
        await Task.Yield();
        await tileWorker.WaitAsync(token);
        try{
          var file=current??await Task.Run(()=>new MediaTools(folder).Probe(path,false,token),token);
          token.ThrowIfCancellationRequested();
          tile.Kind=MediaKind(path,file);
          string name;
          if(file.Tags.TryGetValue("title",out name)&&!String.IsNullOrWhiteSpace(name))tile.Name=DisplayValue(name);
          if(current==null)cover=file.Tracks.FirstOrDefault(t=>t.Cover&&!t.Removed);
          if(cover!=null){
            var thumb=await Task.Run(()=>{
              using(var image=LoadCover(file,cover,folder,token)){
                int side=Math.Min(image.Width,image.Height);
                using(var crop=image.Clone(new Rectangle((image.Width-side)/2,(image.Height-side)/2,side,side),image.PixelFormat))
                  return new Bitmap(crop,128,128);
              }
            },token);
            if(token.IsCancellationRequested)thumb.Dispose();else tile.Image=thumb;
          }
        }finally{tileWorker.Release();}
      }catch(OperationCanceledException){}
      catch(Exception){/* Keep the type glyph if artwork cannot be read. */}
      if(!token.IsCancellationRequested&&!IsDisposed){
        queue.Invalidate();
        if(list!=queue&&!list.IsDisposed)list.Invalidate();
      }
    }

    void DrawQueueTile(Graphics g,ListBox list,string path,Rectangle label,Color bg)
    {
      QueueTile tile;
      if(!tiles.TryGetValue(path,out tile)){
        tile=new QueueTile{Name=Path.GetFileNameWithoutExtension(path),Kind=MediaKind(path,null)};
        tiles.Add(path,tile);
        ReadTile(path,tile,list);
      }
      int side=Pixels(40);
      var box=new Rectangle(label.Left+Pixels(2),label.Top+(label.Height-side)/2,side,side);
      var state=g.Save();
      using(var shape=Rounded(box,Pixels(9))){
        using(var fill=new SolidBrush(Blend(bg,Mint,16)))g.FillPath(fill,shape);
        if(tile.Image!=null){
          g.SetClip(shape,CombineMode.Intersect);
          g.InterpolationMode=InterpolationMode.HighQualityBicubic;
          g.DrawImage(tile.Image,box);
        }
      }
      g.Restore(state);
      var badge=Rectangle.Inflate(box,-Pixels(8),-Pixels(8));
      if(tile.Image!=null){
        int d=Pixels(22);
        badge=new Rectangle(box.Right-d+Pixels(5),box.Bottom-d+Pixels(4),d,d);
        using(var fill=new SolidBrush(Surface))g.FillEllipse(fill,badge);
        using(var line=new Pen(Blend(Surface,Ink,20),Pixels(1)))g.DrawEllipse(line,badge);
        badge.Inflate(-Pixels(4),-Pixels(4));
      }
      DrawKind(g,badge,tile.Kind);
      int x=box.Right+Pixels(11);
      var flags=TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding;
      string name=media!=null&&media.Path==path?title.Text:tile.Name;
      TextRenderer.DrawText(g,name,Font,new Rectangle(x,box.Top,Math.Max(1,label.Right-x),Pixels(22)),Ink,flags);
      using(var small=new Font(Font.FontFamily,Font.Size*.80f,FontStyle.Regular)){
        int end=Chip(g,Path.GetExtension(path).TrimStart('.').ToUpperInvariant(),x,box.Top+Pixels(23),bg);
        if(label.Right-end>=TextRenderer.MeasureText(g,tile.Kind,small,Size.Empty,TextFormatFlags.NoPadding).Width)
          TextRenderer.DrawText(g,tile.Kind,small,new Rectangle(end,box.Top+Pixels(23),label.Right-end,Pixels(18)),Muted,flags);
      }
    }

    int Chip(Graphics g,string text,int x,int y,Color bg)
    {
      using(var font=new Font(Font.FontFamily,Font.Size*.74f,FontStyle.Bold)){
        int width=TextRenderer.MeasureText(g,text,font,Size.Empty,TextFormatFlags.NoPadding).Width+Pixels(12);
        var rect=new Rectangle(x,y,width,Pixels(18));
        using(var shape=Rounded(rect,rect.Height/2))
        using(var brush=new SolidBrush(Blend(bg,Mint,night?14:19)))g.FillPath(brush,shape);
        TextRenderer.DrawText(g,text,font,rect,night?Mint:Teal,TextFormatFlags.NoPadding|TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine);
        return rect.Right+Pixels(6);
      }
    }

    static void DrawKind(Graphics g,Rectangle box,string kind)
    {
      var state=g.Save();
      g.TranslateTransform(box.X,box.Y);g.ScaleTransform(box.Width/24f,box.Height/24f);
      using(var pen=new Pen(night?Mint:Teal,2.1f)){
        pen.StartCap=pen.EndCap=LineCap.Round;pen.LineJoin=LineJoin.Round;
        if(kind=="Audiobook"){
          g.DrawArc(pen,3,3,18,18,180,180);
          g.DrawRectangle(pen,3,12,4,8);g.DrawRectangle(pen,17,12,4,8);
          g.DrawLine(pen,10,12,10,16);g.DrawLine(pen,14,10,14,18);
        }else if(kind=="Video"){
          using(var frame=Rounded(new Rectangle(2,4,20,16),4))g.DrawPath(pen,frame);
          g.DrawPolygon(pen,new[]{new Point(10,8),new Point(16,12),new Point(10,16)});
        }else{
          g.DrawLines(pen,new[]{new Point(8,18),new Point(8,6),new Point(20,3),new Point(20,15)});
          g.DrawEllipse(pen,2,15,6,5);g.DrawEllipse(pen,14,12,6,5);
        }
      }
      g.Restore(state);
    }

    static bool SupportsSubtitles(Media file)
    {
      string ext=Path.GetExtension(file.Path).ToLowerInvariant();
      return ext==".mkv"||ext==".mp4"||((ext==".m4a"||ext==".m4b")&&file.Tracks.Any(t=>t.Kind=="subtitle"));
    }

    bool HasPage(int i)
    {
      if(i==0||i==3)return true;
      if(i==4)return advanced&&media!=null&&media.Chapters>0;
      return advanced&&media!=null&&(i==1?SupportsSubtitles(media):media.Tracks.Any(t=>t.Kind=="audio"));
    }

    void SizeTabs()
    {
      if(pageCount!=nav.Length||body.Width<=0)return;
      int gap=Pixels(9);
      int side=Math.Min(Pixels(ClientSize.Width<Pixels(650)?62:76),Math.Max(Pixels(35),(body.Height-gap)/2));
      int count=Enumerable.Range(0,nav.Length).Count(HasPage),slot=0;
      int width=Math.Min(Pixels(138),Math.Max(1,(body.Width-(count-1)*gap)/count));
      int top=advanced?Pixels(46):0,left=advanced?0:side+gap;
      gridFrame.Padding=new Padding(Pixels(1));
      for(int i=0;i<nav.Length;i++){
        nav[i].Visible=HasPage(i);
        if(!HasPage(i))continue;
        nav[i].Bounds=advanced?new Rectangle(slot++*(width+gap),0,width,Pixels(36)):
          new Rectangle(0,i==0?0:side+gap,side,side);
        fullTabs[i].Bounds=new Rectangle(left,top,Math.Max(1,body.Width-left),Math.Max(1,body.Height-top));
      }
    }

    void SelectPage(int index)
    {
      if(!HasPage(index))index=0;
      activePage=index;
      for(int i=0;i<nav.Length;i++){
        fullTabs[i].Visible=i==index;
        nav[i].Invalidate();
      }
      RefreshCover();
    }

    void PaintNavigation(Button button,int i,Graphics g)
    {
      bool active=i==activePage;
      g.Clear(Canvas);
      g.SmoothingMode=SmoothingMode.AntiAlias;
      var rect=Rectangle.Inflate(button.ClientRectangle,-1,-1);
      using(var path=Rounded(rect,Pixels(advanced?14:19)))
      using(var fill=new SolidBrush(active?Selection:button.ClientRectangle.Contains(button.PointToClient(Cursor.Position))?Selection:Surface)){
        g.FillPath(fill,path);
        if(active)using(var outline=new Pen(Mint,Pixels(advanced?1:2)))g.DrawPath(outline,path);
        if(button.Focused&&((NavButton)button).ShowRing)
          using(var pen=new Pen(night?White:Teal,Pixels(2)))g.DrawPath(pen,path);
      }
      if(advanced){
        int side=Pixels(20),gap=Pixels(5);
        int space=TextRenderer.MeasureText(button.Text,Font).Width+side+gap;
        if(rect.Width>=Pixels(117)&&space<=rect.Width-Pixels(8)){
          int x=rect.Left+(rect.Width-space)/2;
          var icon=new Rectangle(x,rect.Top+(rect.Height-side)/2,side,side);
          if(i==4){
            using(var brush=new SolidBrush(night?Mint:Teal)){
              for(int line=0;line<3;line++){
                int y=icon.Top+side*(3+line*6)/20;
                g.FillEllipse(brush,x,y,Pixels(3),Pixels(3));
                using(var bar=Rounded(new Rectangle(x+Pixels(6),y,side-Pixels(6),Pixels(3)),Pixels(2)))g.FillPath(brush,bar);
              }
            }
          }else DrawIcon(g,new[]{0,8,11,1}[i],icon);
          rect=new Rectangle(x+side+gap,rect.Top,space-side-gap,rect.Height);
        }
        TextRenderer.DrawText(g,button.Text,Font,rect,Ink,
          TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPadding|TextFormatFlags.EndEllipsis);
      }
            else{
        int size=Math.Min(Pixels(44),button.Width-Pixels(10));
        DrawIcon(g,i==0?0:1,new Rectangle((button.Width-size)/2,(button.Height-size)/2,size,size));
      }
    }
    void DrawDropHint(Graphics g,Control host,int icon,string caption,string detail)
    {
      if(host.Height<Pixels(100))return;
      int size=Pixels(host.Height<Pixels(155)?30:44);
      int y=(host.Height-size-Pixels(60))/2;
      DrawIcon(g,icon,new Rectangle((host.Width-size)/2,y,size,size));
      var flags=TextFormatFlags.HorizontalCenter|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter;
      TextRenderer.DrawText(g,caption,Font,new Rectangle(0,y+size+Pixels(6),host.Width,Pixels(25)),Ink,flags);
      TextRenderer.DrawText(g,detail,coverHint.Font,new Rectangle(0,y+size+Pixels(32),host.Width,Pixels(22)),Muted,flags);
    }

    void BuildArtwork()
    {
      var page=Page("▧  Artwork");
      coverLayout=Rows(Surface,0,30,0,-1,44);
      coverHint.Dock=DockStyle.Fill;
      coverHint.AutoSize=false;
      coverHint.AutoEllipsis=true;
      coverLayout.Controls.Add(coverHint,0,0);
      ListStyle(art,Canvas);
      art.DrawItem+=(s,e)=>{
        if(e.Index<0)return;
        var track=(Track)art.Items[e.Index];
        DrawRow(e,art,""+(e.Index+1)+"    "+(String.IsNullOrWhiteSpace(track.Name)?"Embedded cover":track.Name),false);
      };
      art.SelectedIndexChanged+=(s,e)=>RefreshCover();
      coverLayout.Controls.Add(art,0,1);
      coverLayout.Controls.Add(coverView,0,2);
      coverView.Resize+=(s,e)=>RoundControl(coverView,Pixels(12));
      coverView.Paint+=(s,e)=>{
        if(coverView.Image==null&&art.SelectedItem==null)
          DrawDropHint(e.Graphics,coverView,1,"Drop a cover here","JPG or PNG  ·  Click to browse");
      };
      coverView.Cursor=Cursors.Hand;
      coverView.Click+=(s,e)=>ChooseArtwork();
      var actions=Flow();
      changeCover=ButtonOf("＋  Add cover…",ChooseArtwork,Mint,Navy);
      exportCover=ButtonOf("⇩  Extract…",()=>Extract(art),Canvas,Ink);
      removeCover=ButtonOf("−  Remove",RemoveCover,Color.MistyRose,Color.DarkRed);
      actions.WrapContents=true;
      actions.Controls.AddRange(new Control[]{changeCover,exportCover,removeCover});
      actions.Layout+=(s,e)=>{
        int h=actions.GetPreferredSize(new Size(Math.Max(1,actions.ClientSize.Width),0)).Height;
        int wanted=Math.Max(Pixels(44),h);
        if(coverLayout.RowStyles[3].Height!=wanted)coverLayout.RowStyles[3].Height=wanted;
      };
      coverLayout.Controls.Add(actions,0,3);
      page.Controls.Add(coverLayout);
      FormClosed+=(s,e)=>ClearPreview();
    }

    void RemoveCover()
    {
      var selected=art.SelectedItem as Track;
      if(busy!=null||media==null||selected==null)return;
      if(!Ask("Remove the selected cover art? This change will apply when you save.","Remove cover art"))return;
      Remember("cover removal");
      media.Tracks.Remove(selected);
      ForgetTile(media.Path);
      trackDirty=true;
      ShowTracks();
      status.Text="Cover removed. Save to apply.";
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
      if(media==null||activePage!=3){
        ClearPreview();
        return;
      }
      if(selected!=null&&selected==displayedCover)return;
      ClearPreview();
      removeCover.Enabled=exportCover.Enabled=selected!=null;
      changeCover.Text=selected==null?"＋  Add cover…":"↻  Replace…";
      FitButtons(coverLayout,LayoutDpi());
      coverHint.Text=selected==null?"Cover art":"Loading cover…";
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
      if(media!=null)grid.EndEdit();
      advanced=enabled;
      SizeTabs();
      SelectPage(activePage);
            tagLayout.RowStyles[0].Height=advanced?Pixels(43):0;
      fields.Visible=customTagButton.Visible=advanced;
      ((HarborButton)mode).Advanced=advanced;
      mode.AccessibleName=advanced?"Advanced mode. Switch to Simple":"Simple mode. Switch to Advanced";
      mode.Invalidate();
      openButton.Text=advanced?"＋  Files":"▰  Open";
      chooseButton.Text=advanced?"＋  Add files…":"▰  Open file…";
      if(media!=null)FillGrid();
      ApplyResponsiveLayout();
      UpdateUI();
    }

    sealed class NavButton:Button
    {
      public bool ShowRing {get{return ShowFocusCues;}}
      public Action<Graphics> Draw;
      protected override void OnPaint(PaintEventArgs e){Draw(e.Graphics);}
    }
    Panel Page(string text)
    {
      int i=pageCount++;
      string label=text.Substring(1).Trim();
      var button=new NavButton{Text=label,AccessibleName=label,Cursor=Cursors.Hand,TabIndex=i};
      button.Draw=g=>PaintNavigation(button,i,g);
      button.Click+=(s,e)=>SelectPage(i);
      navTips.SetToolTip(button,i==0?"Edit metadata":label);
      var page=new Panel{Padding=i==0?Padding.Empty:new Padding(11),BackColor=i==0?Canvas:Surface,Visible=false,TabIndex=nav.Length+i};
      if(i!=0)page.Resize+=(s,e)=>RoundControl(page,Pixels(18));
      nav[i]=button;fullTabs[i]=page;
      body.Controls.Add(button);body.Controls.Add(page);
      return page;
    }
    readonly ListBox chapterRows=new ListBox();
    readonly TextBox chapterTitle=new TextBox{Dock=DockStyle.Top,BackColor=Canvas,ForeColor=Ink,AccessibleName="Chapter title"};
    readonly Label chapterLabel=LabelOf("Chapter title",10,Muted);
    Button undoChapter;
    bool syncingTitle;
    void FillChapters()
    {
      chapterRows.BeginUpdate();
      chapterRows.Items.Clear();
      chapterRows.Items.AddRange(media.ChapterList.ToArray());
      if(media.Chapters>0)chapterRows.SelectedIndex=0;
      chapterRows.EndUpdate();
    }
    void BuildChapters()
    {
      var page=Page("≡  Chapters");
      var layout=Rows(Surface,0,-1,32,36,44);
      ListStyle(chapterRows,Surface);
      chapterRows.AccessibleName="Chapters";
      chapterRows.DrawItem+=(s,e)=>{
        if(e.Index<0)return;
        var c=(Chapter)chapterRows.Items[e.Index];
        var r=e.Bounds;var g=e.Graphics;
        g.SmoothingMode=SmoothingMode.AntiAlias;
        var bg=(e.State&DrawItemState.Selected)!=0?Selection:e.Index%2==0?Surface:Canvas;
        using(var background=new SolidBrush(Surface))g.FillRectangle(background,r);
        using(var shape=Rounded(Rectangle.Inflate(r,0,-1),Pixels(9)))
        using(var fill=new SolidBrush(bg))g.FillPath(fill,shape);
        int y=r.Top+(r.Height-Pixels(18))/2;
        int x=Chip(g,FormatDuration(TimeSpan.FromSeconds(c.Start)),Pixels(8),y,bg);
        int right=r.Right-Pixels(8);
        if(c.Changed){right-=Pixels(56);Chip(g,"Edited",right,y,bg);}
        string name=String.IsNullOrWhiteSpace(c.Title)?"Chapter "+(e.Index+1):DisplayValue(c.Title);
        TextRenderer.DrawText(g,name,Font,new Rectangle(x,r.Top,Math.Max(1,right-x),r.Height),Ink,
          TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.VerticalCenter);
      };
      undoChapter=ButtonOf("⟲  Restore title",()=>{
        var c=chapterRows.SelectedItem as Chapter;
        if(c!=null)chapterTitle.Text=DisplayValue(c.Original);
      },RailButton,Ink);
      chapterRows.SelectedIndexChanged+=(s,e)=>{
        typingChapter=null;
        var c=chapterRows.SelectedItem as Chapter;if(c==null)return;
        syncingTitle=true;chapterTitle.Text=DisplayValue(c.Title);syncingTitle=false;
        chapterLabel.Text="Chapter "+(chapterRows.SelectedIndex+1)+" of "+chapterRows.Items.Count+"   ·   Title";
        undoChapter.Enabled=c.Changed;
      };
      chapterTitle.Font=new Font("Segoe UI Semibold",12);
      chapterTitle.Leave+=(s,e)=>typingChapter=null;
      chapterTitle.TextChanged+=(s,e)=>{
        var c=chapterRows.SelectedItem as Chapter;if(c==null||syncingTitle)return;
        Remember("chapter title",c);
        c.Title=chapterTitle.Text==DisplayValue(c.Original)?c.Original:StoredValue(c.Original,chapterTitle.Text);
        undoChapter.Enabled=c.Changed;chapterRows.Invalidate();
        if(busy==null)status.Text=HasEdits?"Unsaved changes":"";
      };
      chapterRows.DoubleClick+=(s,e)=>{chapterTitle.Focus();chapterTitle.SelectAll();};
      chapterRows.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.F2||e.KeyCode==Keys.Enter){chapterTitle.Focus();chapterTitle.SelectAll();e.SuppressKeyPress=true;}};
      chapterTitle.KeyDown+=(s,e)=>{
        if(e.KeyCode!=Keys.Enter)return;
        e.SuppressKeyPress=true;
        if(chapterRows.SelectedIndex+1<chapterRows.Items.Count){chapterRows.SelectedIndex++;chapterTitle.SelectAll();}
        else chapterRows.Focus();
      };
      layout.Controls.Add(chapterRows,0,0);layout.Controls.Add(chapterLabel,0,1);
      layout.Controls.Add(chapterTitle,0,2);
      var actions=Flow();actions.Controls.Add(undoChapter);
      actions.Controls.Add(LabelOf("Enter moves to the next title.",9,Muted));
      layout.Controls.Add(actions,0,3);page.Controls.Add(layout);
    }

    void TrackPage(string name,ListBox list,string hint,params Button[] buttons)
    {
      var page=Page(name);
      var layout=Rows(Surface,0,37,-1,42);
      layout.Controls.Add(LabelOf(hint,9,Muted),0,0);
      ListStyle(list,Canvas);
      list.DrawItem+=(s,e)=>{
        if(e.Index<0)return;
        var track=(Track)list.Items[e.Index];
        string text=list==art?(String.IsNullOrWhiteSpace(track.Name)?"Embedded cover":track.Name)+"    ·    "+track.Codec+(track.ArtworkSource!=null?"    ·    pending save":""):track.ToString();
        string icon=list==subs?"☰  "+(e.Index+1)+"     ":"";
        DrawRow(e,list,icon+text+(track.Removed?"    ·    pending removal":""),false);
      };
      var area=new Panel{Dock=DockStyle.Fill,BackColor=Canvas};
      area.Resize+=(s,e)=>RoundControl(area,Pixels(12));
      area.Controls.Add(list);
      area.Paint+=(s,e)=>{
        if(list.Items.Count!=0)return;
        if(list==subs)DrawDropHint(e.Graphics,area,8,"Drop subtitles here","Click to browse for a subtitle file");
        else DrawDropHint(e.Graphics,area,11,"No audio tracks","This file has no embedded audio.");
      };
      if(list==subs){area.Cursor=Cursors.Hand;area.Click+=(s,e)=>ChooseSubtitles();}
      list.Cursor=Cursors.Default;
      Action updateActions=()=>{
        int index=list.SelectedIndex;
        if(list==subs){
          for(int j=1;j<buttons.Length;j++)buttons[j].Enabled=index>=0;
          buttons[1].Enabled=index>0;
          buttons[2].Enabled=index>=0&&index<list.Items.Count-1;
        }else buttons[0].Enabled=index>=0;
      };
      list.SelectedIndexChanged+=(s,e)=>updateActions();
      updateActions();
      layout.Controls.Add(area,0,1);
      var actions=Flow();actions.WrapContents=true;actions.Controls.AddRange(buttons);layout.Controls.Add(actions,0,2);
      actions.Layout+=(s,e)=>{
        int height=Math.Max(Pixels(42),actions.GetPreferredSize(new Size(Math.Max(1,actions.Width),0)).Height);
        if(layout.RowStyles[2].Height!=height)layout.RowStyles[2].Height=height;
      };
      page.Controls.Add(layout);
    }
    void FitFieldNames()
    {
      if(loading||grid.Columns.Count<2||grid.ClientSize.Width<Pixels(100))return;
      int desired=Pixels(164);
      foreach(DataGridViewRow row in grid.Rows)
        desired=Math.Max(desired,TextRenderer.MeasureText(Convert.ToString(row.Cells[0].Value),grid.Font,
          Size.Empty,TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine).Width+Pixels(36));
      int available=grid.ClientSize.Width-SystemInformation.VerticalScrollBarWidth-Pixels(122);
      grid.Columns[0].Width=Math.Min(desired,Math.Max(Pixels(88),available));
    }

    // Decode exactly once for display. Preserve the storage convention per field.
    static string DisplayValue(string raw)
    {
      return System.Net.WebUtility.HtmlDecode(raw??"");
    }
    static string StoredValue(string original,string edited)
    {
      return DisplayValue(original)==(original??"")?edited:System.Net.WebUtility.HtmlEncode(edited);
    }

    Color valueStripe;
    void SetupGrid()
    {
      grid.Dock=DockStyle.Fill;grid.BackgroundColor=White;grid.BorderStyle=BorderStyle.None;
      grid.GridColor=Color.FromArgb(216,228,229);grid.CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal;
      grid.ColumnHeadersBorderStyle=DataGridViewHeaderBorderStyle.None;grid.EnableHeadersVisualStyles=false;
      grid.Margin=Padding.Empty;
      grid.ColumnHeadersDefaultCellStyle.BackColor=Navy;
      grid.ColumnHeadersDefaultCellStyle.ForeColor=White;
      grid.ColumnHeadersDefaultCellStyle.SelectionForeColor=White;
      grid.ColumnHeadersDefaultCellStyle.Font=new Font("Segoe UI",11,FontStyle.Bold);
      grid.ColumnHeadersDefaultCellStyle.Padding=new Padding(5,0,5,0);
      grid.SizeChanged+=(s,e)=>FitFieldNames();
      grid.ShowCellToolTips=true;
      grid.RowPostPaint+=(s,e)=>{
        var key=grid.Rows[e.RowIndex].Tag as string;
        if(key==null||!changes.ContainsKey(key))return;
        var cell=grid.GetCellDisplayRectangle(0,e.RowIndex,true);
        var mark=new Rectangle(cell.Left+Pixels(4),cell.Top+Pixels(6),Pixels(4),cell.Height-Pixels(12));
        if(mark.Height<=0)return;
        using(var shape=Rounded(mark,Pixels(2)))
        using(var brush=new SolidBrush(night?Mint:Teal))e.Graphics.FillPath(brush,shape);
      };
      grid.CellFormatting+=(s,e)=>{
        if(e.ColumnIndex==1&&e.RowIndex>=0)
          e.CellStyle.BackColor=(e.RowIndex&1)==0?Surface:valueStripe;
      };
      grid.CellToolTipTextNeeded+=(s,e)=>{
        if(e.RowIndex<0||e.ColumnIndex<0)return;
        var cell=grid.Rows[e.RowIndex].Cells[e.ColumnIndex];
        var key=grid.Rows[e.RowIndex].Tag as string;
        if(e.ColumnIndex==0&&key!=null&&changes.ContainsKey(key)){
          string original;media.Tags.TryGetValue(key,out original);
          e.ToolTipText="Click the accent mark to restore  ·  "+(String.IsNullOrEmpty(original)?"(empty)":DisplayValue(original));return;
        }
        string value=Convert.ToString(cell.Value);
        if(value.Length>0&&(value.Contains("\n")||TextRenderer.MeasureText(value,grid.Font).Width+Pixels(16)>cell.Size.Width))
          e.ToolTipText=value;
      };
      grid.RowTemplate.Height=31;grid.ColumnHeadersHeight=33;
      grid.DefaultCellStyle.Padding=new Padding(5,0,5,0);
      grid.DefaultCellStyle.SelectionBackColor=Color.FromArgb(218,248,240);grid.DefaultCellStyle.SelectionForeColor=Ink;
      grid.RowHeadersVisible=false;grid.MultiSelect=false;grid.SelectionMode=DataGridViewSelectionMode.FullRowSelect;
      grid.AllowUserToAddRows=grid.AllowUserToDeleteRows=grid.AllowUserToResizeRows=false;
      grid.EditMode=DataGridViewEditMode.EditOnKeystrokeOrF2;
      grid.Columns.Add(new DataGridViewTextBoxColumn{HeaderText="Field",ReadOnly=true,Width=160,SortMode=DataGridViewColumnSortMode.NotSortable});
      grid.Columns.Add(new DataGridViewTextBoxColumn{HeaderText="Value",AutoSizeMode=DataGridViewAutoSizeColumnMode.Fill,SortMode=DataGridViewColumnSortMode.NotSortable});
      grid.CellEndEdit+=(s,e)=>{
        if(loading||media==null||e.RowIndex<0||e.ColumnIndex!=1)return;
        var row=grid.Rows[e.RowIndex];SetTag((string)row.Tag,Convert.ToString(row.Cells[1].Value));
      };
      grid.CellMouseMove+=(s,e)=>{
        grid.Cursor=e.RowIndex>=0&&e.ColumnIndex==0&&e.X<Pixels(15)&&changes.ContainsKey(grid.Rows[e.RowIndex].Tag as string??"")
          ?Cursors.Hand:Cursors.Default;
      };
      grid.CellMouseLeave+=(s,e)=>grid.Cursor=Cursors.Default;
      grid.CellMouseClick+=(s,e)=>{
        if(e.Button==MouseButtons.Left&&e.RowIndex>=0&&e.ColumnIndex==0&&e.X<Pixels(15))RestoreField(e.RowIndex);
      };
      grid.KeyDown+=(s,e)=>{
        if(e.Alt&&e.KeyCode==Keys.Back&&grid.CurrentCell!=null){
          RestoreField(grid.CurrentCell.RowIndex);e.SuppressKeyPress=true;
        }
      };
      grid.CellClick+=(s,e)=>{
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
      int index=advanced?preset:0;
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
        int row=grid.Rows.Add(field.Value,DisplayValue(value));
        grid.Rows[row].Tag=field.Key;
        if(field.Key=="media_type")grid.Rows[row].Cells[1].ToolTipText="MP4 examples: 2 audiobook, 6 music video, 9 movie, 10 TV show.";
      }
      grid.ClearSelection();loading=false;FitFieldNames();
    }
    void RestoreField(int index)
    {
      if(media==null||busy!=null||index<0||index>=grid.Rows.Count)return;
      grid.EndEdit();
      var row=grid.Rows[index];var key=row.Tag as string;
      if(key==null||!changes.ContainsKey(key))return;
      Remember("field restore");
      changes.Remove(key);
      string old;media.Tags.TryGetValue(key,out old);
      row.Cells[1].Value=DisplayValue(old);
      grid.InvalidateRow(index);RefreshTitle();EditStatus();
    }
    void SetTag(string key,string value)
    {
      string old;media.Tags.TryGetValue(key,out old);value=value??"";
      string current;if(!changes.TryGetValue(key,out current))current=old;
      if(DisplayValue(current)==value)return;
      Remember("tag edit");
      if(DisplayValue(old)==value)changes.Remove(key);else changes[key]=StoredValue(old,value);if(key.Equals("title",StringComparison.OrdinalIgnoreCase))RefreshTitle();
      grid.Invalidate();EditStatus();
    }
    void EditStatus(){if(busy==null)status.Text=HasEdits?"Unsaved changes":"";}
    void CustomTag()
    {
      if(media==null)return;
      grid.EndEdit();
      string key=EditText("Custom tag key","",false);
      if(String.IsNullOrWhiteSpace(key))return;
      key=key.Trim();
      if(key.IndexOfAny(new[]{'=', '\r', '\n', '\0'})>=0){Notice("Use a key without equals signs or line breaks.");return;}
      string before;if(!changes.TryGetValue(key,out before))media.Tags.TryGetValue(key,out before);
      string after=EditText(key,DisplayValue(before),true);if(after==null)return;
      SetTag(key,after);SetPreset(4);
    }
    string EditText(string caption,string value,bool multiline)
    {
      using(var dialog=Dialog(caption,new Size(multiline?520:425,multiline?290:104))){
        if(multiline){dialog.FormBorderStyle=FormBorderStyle.Sizable;dialog.MaximizeBox=true;}
        var layout=Rows(Surface,12,-1,42);
        var input=new TextBox{BackColor=Canvas,ForeColor=Ink,Text=value??"",Multiline=multiline,Dock=multiline?DockStyle.Fill:DockStyle.Top,
          AcceptsReturn=multiline,ScrollBars=multiline?ScrollBars.Vertical:ScrollBars.None};
        input.HandleCreated+=(s,e)=>ThemeScroll(input);
        layout.Controls.Add(input,0,0);DialogActions(dialog,layout,1);dialog.Controls.Add(layout);
        return ShowEditorDialog(dialog)==DialogResult.OK?input.Text:null;
      }
    }
    Form Dialog(string caption,Size size)
    {
      return new Form{Icon=Icon,Text=caption,ClientSize=size,StartPosition=FormStartPosition.CenterParent,Font=Font,
        FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,ShowInTaskbar=false,BackColor=Surface};
    }
    DialogResult ShowEditorDialog(Form dialog)
    {
      dialog.ForeColor=Ink;dialog.HandleCreated+=(s,e)=>ThemeTitle(dialog);dialog.Shown+=(s,e)=>ThemeTitle(dialog);dialog.SuspendLayout();
      dialog.AutoScaleDimensions=new SizeF(96,96);
      dialog.AutoScaleMode=AutoScaleMode.Dpi;
      dialog.ResumeLayout(true);
      return dialog.ShowDialog(this);
    }

    static void DialogActions(Form dialog,TableLayoutPanel layout,int row)
    {
      var actions=Flow();actions.FlowDirection=FlowDirection.RightToLeft;
      var ok=ButtonOf("Apply",()=>dialog.DialogResult=DialogResult.OK,Mint,Navy);
      var cancelEdit=ButtonOf("Cancel",()=>dialog.DialogResult=DialogResult.Cancel,Canvas,Ink);
      actions.Controls.AddRange(new Control[]{ok,cancelEdit});layout.Controls.Add(actions,0,row);
      dialog.AcceptButton=ok;dialog.CancelButton=cancelEdit;
      dialog.Shown+=(sender,args)=>FitButtons(dialog,(int)dialog.CurrentAutoScaleDimensions.Width);
    }
  }
}








