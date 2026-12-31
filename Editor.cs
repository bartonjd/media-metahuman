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
  internal sealed partial class Editor : Form
  {
    static readonly Color Navy=Color.FromArgb(16,43,54), Ink=Color.FromArgb(20,47,59), Muted=Color.FromArgb(75,107,119),
      Teal=Color.FromArgb(6,119,103), Mint=Color.FromArgb(81,223,189), Canvas=Color.FromArgb(243,247,247), White=Color.White;
    readonly ListBox queue=new ListBox(), subs=new ListBox(), audio=new ListBox(), art=new ListBox();
    readonly List<Track> order=new List<Track>();
    readonly Dictionary<string,string> changes=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    readonly DataGridView grid=new DataGridView();
    readonly TabControl tabs=new TabControl();
    readonly ComboBox fields=new ComboBox();
    readonly Panel stage=new Panel(), welcome=new Panel(), work=new Panel();
    readonly Label title=LabelOf("",19,Ink), details=LabelOf("Open a media file.",10,Muted),
      status=LabelOf("Add files to start.",10,Muted), count=LabelOf("FILES   /   0",9,Mint);
    readonly CheckBox decode=new CheckBox{Text="Decode after saving",Checked=true,AutoSize=true,MaximumSize=new Size(203,0)},
      extended=new CheckBox{Text="Store extended MP4 tags",AutoSize=true};
    readonly Button save, replace, cancel, configure, add;
    readonly ProgressBar progress=new ProgressBar{Style=ProgressBarStyle.Marquee,Height=5,Width=78,Visible=false};
    readonly string settings=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MediaMetadataEditor","ffmpeg-folder.txt");
    Media media;
    CancellationTokenSource busy;
    string ffmpegFolder;
    bool loading, selecting, trackDirty, closing;
    int drag=-1, dragY;

    [STAThread]
    static void Main(string[] args)
    {
      try { SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch(EntryPointNotFoundException) {}
      Application.EnableVisualStyles();
      Application.SetCompatibleTextRenderingDefault(false);
      Application.Run(new Editor(args));
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool SetProcessDpiAwarenessContext(IntPtr value);

    Editor(string[] args)
    {
      Text="Media Metadata Editor"; Font=new Font("Segoe UI",10); ForeColor=Ink;
      BackColor=Canvas; Size=new Size(1230,790); MinimumSize=new Size(950,610);
      StartPosition=FormStartPosition.CenterScreen; AutoScaleMode=AutoScaleMode.Dpi; KeyPreview=true;
      Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
      try { if(File.Exists(settings)) ffmpegFolder=File.ReadAllText(settings).Trim(); } catch(IOException) {}

      var root=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=3,RowCount=2};
      root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,218));
      root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
      root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,232));
      root.RowStyles.Add(new RowStyle(SizeType.Percent,100));
      root.RowStyles.Add(new RowStyle(SizeType.Absolute,62));
      Controls.Add(root);

      var rail=Rows(Navy,16,63,29,43,-1,42,43,29);
      root.Controls.Add(rail,0,0); root.SetRowSpan(rail,2);
      var brand=Flow(); brand.Controls.Add(new Badge(34){Margin=new Padding(0,7,8,0)});
      brand.Controls.Add(LabelOf("Media Metadata\nEditor",13,White));
      rail.Controls.Add(brand,0,0); rail.Controls.Add(count,0,1);
      add=ButtonOf("＋  Add files",ChooseFiles,Mint,Navy); add.Dock=DockStyle.Top; rail.Controls.Add(add,0,2);
      ListStyle(queue,Navy);
      queue.DrawItem+=(s,e)=>DrawRow(e,queue,e.Index<0?"":"▣   "+Path.GetFileName((string)queue.Items[e.Index]),true);
      queue.SelectedIndexChanged+=async(s,e)=>{if(!selecting && queue.SelectedItem!=null) await Open((string)queue.SelectedItem,false);};
      rail.Controls.Add(queue,0,3);
      var remove=ButtonOf("−  Remove from queue",RemoveFile,Color.FromArgb(32,66,77),White);
      remove.Dock=DockStyle.Bottom; rail.Controls.Add(remove,0,4);
      configure=ButtonOf("⚙  FFmpeg settings",ChooseTools,Color.FromArgb(32,66,77),White);
      configure.Dock=DockStyle.Bottom; rail.Controls.Add(configure,0,5);
      rail.Controls.Add(LabelOf("●   LOCAL PROCESSING",8,Mint),0,6);

      stage.Dock=DockStyle.Fill; stage.Padding=new Padding(20); stage.Margin=Padding.Empty;
      root.Controls.Add(stage,1,0);
      BuildWelcome(); BuildWork();

      var inspector=Rows(White,15,32,136,31,51,36,83,-1);
      root.Controls.Add(inspector,2,0);
      inspector.Controls.Add(LabelOf("FILE DETAILS",9,Muted),0,0);
      details.Dock=DockStyle.Fill; inspector.Controls.Add(details,0,1);
      inspector.Controls.Add(LabelOf("SAVE OPTIONS",9,Muted),0,2);
      inspector.Controls.Add(decode,0,3); inspector.Controls.Add(extended,0,4);
      var note=LabelOf("Extended MP4 tags use mdta. Some players only display traditional tags.",9,Muted);
      note.Dock=DockStyle.Fill; inspector.Controls.Add(note,0,5);
      extended.CheckedChanged+=(s,e)=>{if(!loading && media!=null) trackDirty=true;};

      var footer=new TableLayoutPanel{Dock=DockStyle.Fill,BackColor=White,Margin=Padding.Empty,Padding=new Padding(13,11,10,5),ColumnCount=2};
      footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
      root.Controls.Add(footer,1,1); root.SetColumnSpan(footer,2);
      var messages=Rows(White,0,25,10);
      status.AutoSize=false; status.Dock=DockStyle.Fill; status.AutoEllipsis=true;
      messages.Controls.Add(status,0,0); messages.Controls.Add(progress,0,1); footer.Controls.Add(messages,0,0);
      var actions=Flow(); actions.AutoSize=true;
      cancel=ButtonOf("Cancel",()=>{if(busy!=null) busy.Cancel();},Canvas,Ink);
      replace=ButtonOf("Replace original…",()=>Save(true),Canvas,Ink);
      save=ButtonOf("✓  Save copy…",()=>Save(false),Teal,White);
      actions.Controls.AddRange(new Control[]{cancel,replace,save}); footer.Controls.Add(actions,1,0);

      BindDrop(this);
      KeyDown+=(s,e)=>{
        if(busy!=null) return;
        if(e.Control && e.KeyCode==Keys.O){ChooseFiles();e.SuppressKeyPress=true;}
        if(e.Control && e.KeyCode==Keys.S){Save(false);e.SuppressKeyPress=true;}
        if(e.KeyCode==Keys.Delete && subs.Focused){RemoveSubtitle();e.SuppressKeyPress=true;}
        if(e.KeyCode==Keys.Delete && audio.Focused){ToggleAudio();e.SuppressKeyPress=true;}
        if(e.Alt && subs.Focused && (e.KeyCode==Keys.Up || e.KeyCode==Keys.Down))
        {MoveSubtitle(subs.SelectedIndex,subs.SelectedIndex+(e.KeyCode==Keys.Up?-1:1));e.SuppressKeyPress=true;}
      };
      FormClosing+=(s,e)=>{
        if(busy!=null){
          e.Cancel=true;
          if(Ask("Cancel the current operation and close?","Operation in progress")){closing=true;busy.Cancel();}
        }else if(!closing && !Discard()) e.Cancel=true;
      };
      UpdateUI();
      if(args.Length>0) Shown+=async(s,e)=>await AddPaths(args);
    }

    static Label LabelOf(string text,float size,Color color)
    {
      return new Label{Text=text,Font=new Font("Segoe UI",size,size>=13?FontStyle.Bold:FontStyle.Regular),
        ForeColor=color,AutoSize=true,UseMnemonic=false,Margin=new Padding(0,3,0,3)};
    }
    static FlowLayoutPanel Flow(){return new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false,Margin=Padding.Empty};}
    static TableLayoutPanel Rows(Color color,int padding,params int[] heights)
    {
      var layout=new TableLayoutPanel{Dock=DockStyle.Fill,BackColor=color,Margin=Padding.Empty,Padding=new Padding(padding),
        ColumnCount=1,RowCount=heights.Length};
      layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
      foreach(int height in heights) layout.RowStyles.Add(height<0?new RowStyle(SizeType.Percent,100):new RowStyle(SizeType.Absolute,height));
      return layout;
    }
    static Button ButtonOf(string text,Action action,Color back,Color fore)
    {
      var button=new Button{Text=text,AutoSize=true,MinimumSize=new Size(34,33),Height=33,Padding=new Padding(7,0,7,0),
        FlatStyle=FlatStyle.Flat,BackColor=back,ForeColor=fore,Cursor=Cursors.Hand,UseVisualStyleBackColor=false,Margin=new Padding(0,2,7,2)};
      if(text=="↑" || text=="↓"){button.AutoSize=false;button.Size=new Size(34,33);}
      button.FlatAppearance.BorderSize=0; button.Click+=(s,e)=>action(); return button;
    }
    static void ListStyle(ListBox list,Color back)
    {
      list.Dock=DockStyle.Fill;list.BackColor=back;list.BorderStyle=BorderStyle.None;
      list.DrawMode=DrawMode.OwnerDrawFixed;list.ItemHeight=38;list.IntegralHeight=false;
    }
    void DrawRow(DrawItemEventArgs e,ListBox list,string text,bool dark)
    {
      if(e.Index<0)return;
      bool selected=(e.State&DrawItemState.Selected)!=0;
      Color bg=dark?(selected?Color.FromArgb(38,86,96):Navy):
        selected?Color.FromArgb(218,248,240):e.Index%2==0?Canvas:White;
      using(var brush=new SolidBrush(bg))e.Graphics.FillRectangle(brush,e.Bounds);
      TextRenderer.DrawText(e.Graphics,text,Font,Rectangle.Inflate(e.Bounds,-9,0),dark?White:Ink,
        TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix);
      if((e.State&DrawItemState.Focus)!=0)e.DrawFocusRectangle();
    }

    void BuildWelcome()
    {
      welcome.Dock=DockStyle.Fill;
      var layout=Rows(Canvas,0,23,56,-1);
      layout.Controls.Add(LabelOf("WORKSPACE",9,Muted),0,0);
      layout.Controls.Add(LabelOf("Edit media metadata",23,Ink),0,1);
      var card=new Panel{Dock=DockStyle.Fill,BackColor=White,Margin=Padding.Empty};
      card.Paint+=(s,e)=>{using(var pen=new Pen(Color.FromArgb(170,202,202)))
        {pen.DashStyle=System.Drawing.Drawing2D.DashStyle.Dot;e.Graphics.DrawRectangle(pen,0,0,card.Width-1,card.Height-1);}};
      var content=new TableLayoutPanel{AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,ColumnCount=1,RowCount=5,BackColor=White};
      content.Controls.Add(new Badge(62){Anchor=AnchorStyles.None,Margin=new Padding(0,0,0,13)},0,0);
      CenterItem(content,LabelOf("Drop media files here",20,Ink),1,3);
      CenterItem(content,LabelOf("Edit tags, reorder subtitles, and extract artwork.",10,Muted),2,7);
      CenterItem(content,ButtonOf("Choose files…",ChooseFiles,Teal,White),3,10);
      CenterItem(content,LabelOf("MKV   ·   MP4   ·   M4A   ·   M4B   ·   MP3",9,Muted),4,13);
      card.Controls.Add(content);
      card.Layout+=(s,e)=>content.Location=new Point(Math.Max(0,(card.Width-content.Width)/2),Math.Max(0,(card.Height-content.Height)/2));
      layout.Controls.Add(card,0,2);welcome.Controls.Add(layout);stage.Controls.Add(welcome);
    }
    static void CenterItem(TableLayoutPanel panel,Control control,int row,int top)
    {
      control.Anchor=AnchorStyles.None;control.Margin=new Padding(0,top,0,3);panel.Controls.Add(control,0,row);
    }

    sealed class Badge:Control
    {
      public Badge(int size){Size=new Size(size,size);SetStyle(ControlStyles.SupportsTransparentBackColor,true);BackColor=Color.Transparent;}
      protected override void OnPaint(PaintEventArgs e)
      {
        e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        e.Graphics.ScaleTransform(Width/48f,Height/48f);
        using(var path=new System.Drawing.Drawing2D.GraphicsPath()){
          path.AddArc(0,0,22,22,180,90);path.AddArc(26,0,22,22,270,90);
          path.AddArc(26,26,22,22,0,90);path.AddArc(0,26,22,22,90,90);path.CloseFigure();
          using(var brush=new SolidBrush(Mint))e.Graphics.FillPath(brush,path);
        }
        using(var pen=new Pen(Navy,2.5f)){
          pen.StartCap=pen.EndCap=System.Drawing.Drawing2D.LineCap.Round;
          for(int i=0;i<3;i++){
            int y=15+i*9,x=new[]{17,27,21}[i];
            e.Graphics.DrawLine(pen,12,y,x,y);e.Graphics.DrawEllipse(pen,x,y-3,6,6);e.Graphics.DrawLine(pen,x+6,y,36,y);
          }
        }
      }
    }
  }
}


