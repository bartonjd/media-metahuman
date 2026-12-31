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
    static Color RailButton=Color.FromArgb(32,66,77);
    static Color Navy=Color.FromArgb(16,43,54), Ink=Color.FromArgb(20,47,59), Muted=Color.FromArgb(75,107,119),
      Teal=Color.FromArgb(6,119,103), Mint=Color.FromArgb(81,223,189), Canvas=Color.FromArgb(243,247,247), White=Color.White;
    readonly ListBox queue=new ListBox(), subs=new ListBox(), audio=new ListBox(), art=new ListBox();
    readonly List<Track> order=new List<Track>();
    readonly Dictionary<string,string> changes=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    readonly DataGridView grid=new DataGridView();
    readonly TabControl tabs=new TabControl();
    readonly ComboBox fields=new ComboBox();
    readonly Panel stage=new Panel(), welcome=new Panel(), work=new Panel();
    readonly Label title=LabelOf("",19,Ink), details=LabelOf("Open a media file.",10,Muted),
      status=LabelOf("",10,Muted), count=LabelOf("FILES   /   0",9,Mint);
    readonly CheckBox decode=new CheckBox{Text="Decode after saving",Checked=true,AutoSize=true,MaximumSize=new Size(203,0)},
      extended=new CheckBox{Text="Store extended MP4 tags",AutoSize=true};
    readonly Button save, replace, cancel, configure, add;
    readonly TableLayoutPanel root, footer;
    readonly TableLayoutPanel sidebar, inspector;
    readonly FlowLayoutPanel compactBar, footerActions;
    readonly TableLayoutPanel footerMessages;
    Label welcomeHeading, welcomeHint, welcomeFormats;
    Badge welcomeBadge;
    bool applyingLayout, advanced;
    Button mode, compactQueue;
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
      Text="Media Metadata Editor"; Font=new Font("Segoe UI Semibold",11); ForeColor=Ink;
      BackColor=Canvas; Size=new Size(1230,790);
      StartPosition=FormStartPosition.CenterScreen; KeyPreview=true; SuspendLayout();
      Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
      try { if(File.Exists(settings)) ffmpegFolder=File.ReadAllText(settings).Trim(); } catch(IOException) {}

      root=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=3,RowCount=3};
      root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,218));
      root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
      root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,232));
      root.RowStyles.Add(new RowStyle(SizeType.Absolute,0));
      root.RowStyles.Add(new RowStyle(SizeType.Percent,100));
      root.RowStyles.Add(new RowStyle(SizeType.Absolute,62));
      Controls.Add(root);

      sidebar=Rows(Navy,16,63,29,43,-1,42,43,29);
      var rail=sidebar;
      root.Controls.Add(rail,0,0); root.SetRowSpan(rail,3);
      var brand=Flow(); brand.Controls.Add(new Badge(34){Margin=new Padding(0,7,8,0)});
      brand.Controls.Add(LabelOf("Media Metadata\nEditor",13,White));
      rail.Controls.Add(brand,0,0); rail.Controls.Add(count,0,1);
      add=ButtonOf("＋  Add files",ChooseFiles,Mint,Navy); add.Dock=DockStyle.Top; rail.Controls.Add(add,0,2);
      ListStyle(queue,Navy);
      queue.DrawItem+=(s,e)=>DrawRow(e,queue,e.Index<0?"":"▣   "+Path.GetFileName((string)queue.Items[e.Index]),true);
      queue.SelectedIndexChanged+=async(s,e)=>{if(!selecting && queue.SelectedItem!=null) await Open((string)queue.SelectedItem,false);};
      rail.Controls.Add(queue,0,3);
      var remove=ButtonOf("−  Remove file",RemoveFile,RailButton,White);
      remove.Dock=DockStyle.Bottom; rail.Controls.Add(remove,0,4);
      configure=ButtonOf("⚙  Set up FFmpeg",ChooseTools,RailButton,White);
      configure.Dock=DockStyle.Bottom; rail.Controls.Add(configure,0,5);
      rail.Controls.Add(LabelOf("●   LOCAL PROCESSING",8,Mint),0,6);

      stage.Dock=DockStyle.Fill; stage.Padding=new Padding(20); stage.Margin=Padding.Empty;
      root.Controls.Add(stage,1,1);
      BuildWelcome(); BuildWork();

      inspector=Rows(White,15,32,136,31,51,36,83,-1);
      root.Controls.Add(inspector,2,1);
      inspector.Controls.Add(LabelOf("FILE DETAILS",9,Muted),0,0);
      details.Dock=DockStyle.Fill; inspector.Controls.Add(details,0,1);
      inspector.Controls.Add(LabelOf("SAVE OPTIONS",9,Muted),0,2);
      inspector.Controls.Add(decode,0,3); inspector.Controls.Add(extended,0,4);
      var note=LabelOf("Extended MP4 tags use mdta. Some players only display traditional tags.",9,Muted);
      note.Dock=DockStyle.Fill; inspector.Controls.Add(note,0,5);
      extended.CheckedChanged+=(s,e)=>{if(!loading && media!=null) trackDirty=true;};

      footer=new TableLayoutPanel{Dock=DockStyle.Fill,BackColor=White,Margin=Padding.Empty,Padding=new Padding(10,5,8,4),ColumnCount=2,RowCount=2};
      footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
      footer.RowStyles.Add(new RowStyle(SizeType.Percent,100)); footer.RowStyles.Add(new RowStyle(SizeType.Absolute,0));
      root.Controls.Add(footer,1,2); root.SetColumnSpan(footer,2);
      footerMessages=Rows(White,0,23,8); var messages=footerMessages;
      status.AutoSize=false; status.Dock=DockStyle.Fill; status.AutoEllipsis=true;
      messages.Controls.Add(status,0,0); messages.Controls.Add(progress,0,1); footer.Controls.Add(messages,0,0);
      footerActions=Flow(); var actions=footerActions; actions.AutoSize=true;
      cancel=ButtonOf("Cancel",()=>{if(busy!=null) busy.Cancel();},Canvas,Ink);
      replace=ButtonOf("Replace original…",()=>Save(true),Canvas,Ink);
      save=ButtonOf("✓  Save copy…",()=>Save(false),Teal,White);
      actions.Controls.AddRange(new Control[]{cancel,replace,save}); footer.Controls.Add(actions,1,0);

      compactBar=Flow();compactBar.WrapContents=true;
      compactBar.BackColor=Navy;
      compactBar.Padding=new Padding(9,5,2,0);
      openButton=ButtonOf("▰  Open",ChooseFiles,Canvas,Ink);
      resetButton=ButtonOf("⟲  Reset",ResetMenu,Canvas,Ink);
      compactBar.Controls.AddRange(new Control[]{openButton,resetButton});
      compactQueue=ButtonOf("▣  Queue",ChooseQueued,Canvas,Ink);
      compactBar.Controls.Add(compactQueue);
      var preferences=ButtonOf("⚙  Settings",ShowSettings,Canvas,Ink);
      compactBar.Controls.Add(preferences);
      settingsButton=preferences;
      compactBar.Controls.Add(ButtonOf("ⓘ  Details",ShowDetails,Canvas,Ink));
      mode=ButtonOf("Simple        Advanced",ToggleMode,Canvas,Ink);
      ((HarborButton)mode).IsSwitch=true;
      compactBar.Controls.Add(mode);
      root.Controls.Add(compactBar,1,0);
      root.SetColumnSpan(compactBar,2);

      int saved=0;
      try{Int32.TryParse(File.ReadAllText(PalettePath),out saved);}
      catch(IOException){}catch(UnauthorizedAccessException){}
      ApplyPalette(saved>=0&&saved<names.Length?saved:0);
      ToggleMode(false);
      BindDrop(this);
      foreach(var page in fullTabs.Where(p=>p.Parent==null))BindDrop(page);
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
      AutoScaleDimensions=new SizeF(96,96);
      AutoScaleMode=AutoScaleMode.Dpi;
      ResumeLayout(true);
      Shown+=(s,e)=>{FitWorkingArea();ApplyResponsiveLayout();};
      Resize+=(s,e)=>ApplyResponsiveLayout();
      DpiChanged+=(s,e)=>BeginInvoke(new Action(()=>{FitWorkingArea();ApplyResponsiveLayout();}));
      UpdateUI();
      if(args.Length>0) Shown+=async(s,e)=>await AddPaths(args);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern uint GetDpiForWindow(IntPtr window);

    int LayoutDpi()
    {
      if(!IsHandleCreated)return 96;
      try{uint dpi=GetDpiForWindow(Handle);if(dpi>0)return (int)dpi;}
      catch(EntryPointNotFoundException){}
      return (int)Math.Max(96,CurrentAutoScaleDimensions.Width);
    }
    int Pixels(int logical){return (int)Math.Round(logical*LayoutDpi()/96d);}

    static void FitButtons(Control parent,int dpi)
    {
      foreach(Control child in parent.Controls){
        var button=child as Button;
        if(button!=null){
          bool arrow=button.Text=="↑"||button.Text=="↓";
          button.AutoSize=false;
          button.MinimumSize=Size.Empty;
          int height=(int)Math.Round(33*dpi/96d);
          int width=arrow?(int)Math.Round(34*dpi/96d):
            Symbol(button.Text)>=0?TextRenderer.MeasureText(button.Text.Substring(1).TrimStart(),button.Font).Width+(int)Math.Round(43*dpi/96d):
            TextRenderer.MeasureText(button.Text,button.Font).Width+(int)Math.Round(20*dpi/96d);
          if(button is HarborButton&&((HarborButton)button).IsSwitch)width=TextRenderer.MeasureText("Simple",button.Font).Width+TextRenderer.MeasureText("Advanced",button.Font).Width+height*2;
          button.Size=new Size(width,height);
        }
        else if(child.HasChildren)FitButtons(child,dpi);
      }
    }

    void FitWorkingArea()
    {
      var available=Screen.FromControl(this).WorkingArea;
      MinimumSize=new Size(Math.Min(Pixels(510),available.Width),Math.Min(Pixels(320),available.Height));
      if(WindowState==FormWindowState.Normal && (Width>available.Width||Height>available.Height))
      {
        Size=new Size(Math.Min(Width,available.Width),Math.Min(Height,available.Height));
        Location=new Point(Math.Max(available.Left,Math.Min(Left,available.Right-Width)),
          Math.Max(available.Top,Math.Min(Top,available.Bottom-Height)));
      }
    }

    static readonly string[] names={"Mint","Gold & Amber","Lime & Emerald","Slate","Electric Cobalt"};
    Button openButton,resetButton,chooseButton;
    static int palette;
    Button settingsButton;
    string PalettePath {get{return Path.Combine(Path.GetDirectoryName(settings),"palette.txt");}}
    static void DrawIcon(Graphics g,int index,Rectangle box,int variant=0)
    {
      if(icons==null)return;
      g.DrawImage(icons,box,index*96,variant*96,96,96,GraphicsUnit.Pixel);
    }

    void ResetMenu()
    {
      if(media==null||busy!=null)return;
      grid.EndEdit();
      var menu=new ContextMenuStrip{Font=Font};
      menu.Items.Add("Revert edits",null,async(s,e)=>{
        if(media!=null&&busy==null&&Discard())await Open(media.Path,true);
      }).Enabled=changes.Count>0||trackDirty;
      menu.Items.Add(advanced?"Clear queue":"Close file",null,(s,e)=>{
        if(busy!=null||!Discard())return;
        selecting=true;queue.Items.Clear();selecting=false;
        media=null;changes.Clear();trackDirty=false;order.Clear();
        loading=true;grid.Rows.Clear();loading=false;
        art.Items.Clear();audio.Items.Clear();subs.Items.Clear();
        tabs.SelectedIndex=0;status.Text="";UpdateUI();
      });
      menu.Closed+=(s,e)=>BeginInvoke(new Action(menu.Dispose));
      menu.Show(resetButton,0,resetButton.Height);
    }

    void ShowSettings()
    {
      var menu=new ContextMenuStrip{Font=Font};
      menu.Items.Add("Set up FFmpeg…",null,(s,e)=>ChooseTools());
      menu.Items.Add(new ToolStripSeparator());
      menu.Items.Add(new ToolStripLabel("Color palette"){ForeColor=Muted});
      for(int i=0;i<names.Length;i++){
        int choice=i;
        var item=new ToolStripMenuItem(names[i].Replace("&","&&")){Checked=i==palette};
        item.BackColor=ControlPaint.LightLight(Accent(i));
        item.Click+=(s,e)=>{
          ApplyPalette(choice);
          try{
            Directory.CreateDirectory(Path.GetDirectoryName(settings));
            File.WriteAllText(PalettePath,choice.ToString());
          }catch(IOException ex){Notice(ex.Message);}catch(UnauthorizedAccessException ex){Notice(ex.Message);}
        };
        menu.Items.Add(item);
      }
      menu.Closed+=(s,e)=>BeginInvoke(new Action(menu.Dispose));
      menu.Show(settingsButton,0,settingsButton.Height);
    }

    static Color Accent(int i)
    {
      return Color.FromArgb(255,Color.FromArgb(new[]{0x54E3BC,0xF2B600,0xACDF32,0xB2B2B2,0x67B2FF}[i]));
    }
    void ApplyPalette(int i)
    {
      var old=new[]{Navy,Teal,Mint,Canvas,RailButton};
      palette=i;
      Navy=ColorTranslator.FromHtml(new[]{"#102B36","#392809","#103729","#252C36","#102455"}[i]);
      Teal=ColorTranslator.FromHtml(new[]{"#067767","#855700","#007548","#505969","#234BE2"}[i]);
      Mint=Accent(i);
      Canvas=ColorTranslator.FromHtml(new[]{"#E3EFEE","#FAEFD5","#E6F3DF","#E6E9ED","#E3ECFC"}[i]);
      RailButton=ControlPaint.Light(Navy,0.05f);
      RenderIcons();
      var next=new[]{Navy,Teal,Mint,Canvas,RailButton};
      Recolor(this,old,next);
      foreach(var page in fullTabs.Where(p=>p.Parent==null))Recolor(page,old,next);
      grid.ColumnHeadersDefaultCellStyle.BackColor=Navy;grid.ColumnHeadersDefaultCellStyle.SelectionBackColor=Navy;
      grid.DefaultCellStyle.SelectionBackColor=ControlPaint.LightLight(Mint);
      Invalidate(true);
    }
    static void Recolor(Control c,Color[] old,Color[] next)
    {
      int bg=Array.IndexOf(old,c.BackColor), fg=Array.IndexOf(old,c.ForeColor);
      if(bg>=0)c.BackColor=next[bg];
      if(fg>=0)c.ForeColor=next[fg];
      foreach(Control child in c.Controls)Recolor(child,old,next);
    }

    void ApplyResponsiveLayout()
    {
      if(applyingLayout||!IsHandleCreated)return;
      applyingLayout=true;root.SuspendLayout();footer.SuspendLayout();
      try{
        FitButtons(this,LayoutDpi());
        bool showSidebar=advanced&&ClientSize.Width>=Pixels(875), showInspector=advanced&&ClientSize.Width>=Pixels(1120);
        bool stacked=ClientSize.Width<Pixels(730);
        root.ColumnStyles[0].Width=showSidebar?Pixels(218):0;
        root.ColumnStyles[2].Width=showInspector?Pixels(232):0;

        root.RowStyles[2].Height=stacked?Pixels(72):Pixels(53);
        sidebar.Visible=showSidebar;inspector.Visible=showInspector;compactBar.Visible=true;
        compactQueue.Visible=advanced&&!showSidebar;
        var detailsButton=compactBar.Controls.Cast<Control>().First(c=>c.Text.Contains("Details"));
        detailsButton.Visible=advanced&&!showInspector;
        int barWidth=ClientSize.Width-(showSidebar?Pixels(218):0);
        int required=compactBar.Padding.Horizontal+compactBar.Controls.Cast<Control>()
          .Where(b=>b.Visible).Sum(b=>b.Width+b.Margin.Horizontal);
        root.RowStyles[0].Height=Pixels(required>barWidth?85:46);
        stage.Padding=new Padding(Pixels(showSidebar?20:12));
        welcomeHeading.Text=advanced?(ClientSize.Width<Pixels(620)?"Drop media here":"Drop your media here"):"Drop one file here";
        welcomeHint.Text=advanced?"Edit tags, organize subtitles, or save cover art.":"Give it a title, tidy its tags, or add a cover.";
        welcomeHint.Visible=ClientSize.Width>=Pixels(650)&&ClientSize.Height>=Pixels(460);
        welcomeBadge.Visible=ClientSize.Height>=Pixels(410);
        welcomeFormats.Visible=ClientSize.Height>=Pixels(370);
        footer.RowStyles[0].SizeType=stacked?SizeType.Absolute:SizeType.Percent;
        footer.RowStyles[0].Height=stacked?Pixels(23):100;
        footer.RowStyles[1].SizeType=stacked?SizeType.Percent:SizeType.Absolute;
        footer.RowStyles[1].Height=stacked?100:0;
        footer.SetCellPosition(footerActions,new TableLayoutPanelCellPosition(stacked?0:1,stacked?1:0));
        footer.SetColumnSpan(footerMessages,stacked?2:1);
        footer.SetColumnSpan(footerActions,stacked?2:1);
        SizeTabs();
        grid.RowTemplate.Height=Pixels(31); grid.ColumnHeadersHeight=Pixels(38);FitFieldNames();
        foreach(DataGridViewRow row in grid.Rows)row.Height=Pixels(31);
        foreach(var list in new[]{queue,subs,audio,art})list.ItemHeight=Pixels(38);

      }finally{footer.ResumeLayout(true);root.ResumeLayout(true);applyingLayout=false;}
    }

    void ChooseQueued()
    {
      if(busy!=null||queue.Items.Count==0)return;
      using(var dialog=Dialog("File queue",new Size(390,260))){
        var layout=Rows(White,12,-1,42);
        var items=new ListBox{Dock=DockStyle.Fill,DisplayMember="Value"};
        foreach(string path in queue.Items)
          items.Items.Add(new KeyValuePair<string,string>(path,Path.GetFileName(path)));
        items.SelectedIndex=Math.Max(0,queue.SelectedIndex);
        items.DoubleClick+=(s,e)=>dialog.DialogResult=DialogResult.OK;
        layout.Controls.Add(items,0,0);DialogActions(dialog,layout,1);dialog.Controls.Add(layout);
        if(ShowEditorDialog(dialog)==DialogResult.OK&&items.SelectedIndex>=0)
          queue.SelectedIndex=items.SelectedIndex;
      }
    }

    void ShowDetails()
    {
      if(busy!=null)return;
      using(var dialog=Dialog("File details and save options",new Size(340,260))){
        var rows=Rows(White,12,-1,33,33,42);
        var info=LabelOf(details.Text,10,Muted);
        var full=new CheckBox{Text=decode.Text,Checked=decode.Checked,Enabled=decode.Enabled,AutoSize=true};
        var extra=new CheckBox{Text=extended.Text,Checked=extended.Checked,Enabled=extended.Enabled,AutoSize=true};
        rows.Controls.Add(info,0,0);rows.Controls.Add(full,0,1);rows.Controls.Add(extra,0,2);
        DialogActions(dialog,rows,3);dialog.Controls.Add(rows);
        if(ShowEditorDialog(dialog)==DialogResult.OK){decode.Checked=full.Checked;extended.Checked=extra.Checked;}
      }
    }

    static Label LabelOf(string text,float size,Color color)
    {
      return new Label{Text=text,Font=size>=13?new Font("Segoe UI",size,FontStyle.Bold):new Font("Segoe UI Semibold",size+1),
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
      var button=new HarborButton{Text=text,AutoSize=true,MinimumSize=new Size(34,33),Height=33,Padding=new Padding(7,0,7,0),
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
      Color bg=dark?(selected?ControlPaint.Light(Navy,0.15f):Navy):
        selected?ControlPaint.LightLight(Mint):e.Index%2==0?Canvas:White;
      using(var brush=new SolidBrush(bg))e.Graphics.FillRectangle(brush,e.Bounds);
      TextRenderer.DrawText(e.Graphics,text,Font,Rectangle.Inflate(e.Bounds,-9,0),dark?White:Ink,
        TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix);
      if((e.State&DrawItemState.Focus)!=0)e.DrawFocusRectangle();
    }

    void BuildWelcome()
    {
      welcome.Dock=DockStyle.Fill;
      var layout=Rows(Canvas,0,0,56,-1);
      
      layout.Controls.Add(LabelOf("Edit media metadata",23,Ink),0,1);
      var card=new Panel{Dock=DockStyle.Fill,BackColor=Canvas,Margin=Padding.Empty};
      card.Paint+=(s,e)=>{using(var pen=new Pen(Color.FromArgb(170,202,202)))
                  {
            e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using(var shape=Rounded(new Rectangle(1,1,card.Width-3,card.Height-3),Pixels(13)))
            {
              e.Graphics.FillPath(Brushes.White,shape);
              pen.DashStyle=System.Drawing.Drawing2D.DashStyle.Dot;e.Graphics.DrawPath(pen,shape);
            }
          }};
      var content=new TableLayoutPanel{AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,ColumnCount=1,RowCount=5,BackColor=White};
      welcomeBadge=new Badge(62){Anchor=AnchorStyles.None,Margin=new Padding(0,0,0,13)};
      content.Controls.Add(welcomeBadge,0,0);
      welcomeHeading=LabelOf("Drop your media here",20,Ink); CenterItem(content,welcomeHeading,1,3);
      welcomeHint=LabelOf("Edit tags, organize subtitles, or save cover art.",10,Muted); CenterItem(content,welcomeHint,2,7);
      CenterItem(content,chooseButton=ButtonOf("▰  Open file…",ChooseFiles,Teal,White),3,10);
      welcomeFormats=LabelOf("MKV   ·   MP4   ·   M4A   ·   M4B   ·   MP3",9,Muted); CenterItem(content,welcomeFormats,4,13);
      card.Controls.Add(content);
      card.Layout+=(s,e)=>content.Location=new Point(Math.Max(0,(card.Width-content.Width)/2),Math.Max(0,(card.Height-content.Height)/2));
      layout.Controls.Add(card,0,2);welcome.Controls.Add(layout);stage.Controls.Add(welcome);
    }
    static void CenterItem(TableLayoutPanel panel,Control control,int row,int top)
    {
      control.Anchor=AnchorStyles.None;control.Margin=new Padding(0,top,0,3);panel.Controls.Add(control,0,row);
    }

    static System.Drawing.Drawing2D.GraphicsPath Rounded(Rectangle area,int radius)
    {
      var path=new System.Drawing.Drawing2D.GraphicsPath();
      if(area.Width<=0||area.Height<=0)return path;
      int diameter=Math.Min(radius*2,Math.Min(area.Width,area.Height));
      path.AddArc(area.Left,area.Top,diameter,diameter,180,90);
      path.AddArc(area.Right-diameter,area.Top,diameter,diameter,270,90);
      path.AddArc(area.Right-diameter,area.Bottom-diameter,diameter,diameter,0,90);
      path.AddArc(area.Left,area.Bottom-diameter,diameter,diameter,90,90);
      path.CloseFigure();
      return path;
    }

    sealed class HarborButton:Button
    {
      public bool IsSwitch,Advanced;
      protected override void OnClick(EventArgs e){
        var mouse=e as MouseEventArgs;
        if(IsSwitch&&mouse!=null){
          int start=TextRenderer.MeasureText("Simple",Font).Width+Height/3;
          if((mouse.X<start&&!Advanced)||(mouse.X>start+2*(Height*3/5)&&Advanced))return;
        }
        base.OnClick(e);
      }
      bool hovering;
      protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hovering=true;Invalidate();}
      protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hovering=false;Invalidate();}
      protected override void OnPaint(PaintEventArgs e)
      {
        Color backdrop=Parent==null?SystemColors.Control:Parent.BackColor;
        e.Graphics.Clear(backdrop);
        e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        int radius=Math.Max(4,Height/5);
        Color fill=!Enabled?Color.FromArgb(229,238,237):hovering?ControlPaint.Light(BackColor,0.18f):BackColor;
        Color text=Enabled?ForeColor:Muted;
        using(var shape=Rounded(new Rectangle(0,0,Width-1,Height-1),radius))
        using(var brush=new SolidBrush(fill))
        {
          e.Graphics.FillPath(brush,shape);
          if(Focused&&ShowFocusCues)
            using(var pen=new Pen(Enabled&&fill==Teal?White:Teal))e.Graphics.DrawPath(pen,shape);
        }
        if(IsSwitch){
          int h=Height*3/5,w=h*2,x=TextRenderer.MeasureText("Simple",Font).Width+Height/3;
          var track=new Rectangle(x,(Height-h)/2,w,h);
          using(var path=Rounded(track,h/2))using(var brush=new SolidBrush(Advanced?Teal:Navy))e.Graphics.FillPath(brush,path);
          int inset=Math.Max(2,h/8);
          e.Graphics.FillEllipse(Brushes.White,x+inset+(Advanced?h:0),track.Y+inset,h-2*inset,h-2*inset);
          var flags=TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine;
          TextRenderer.DrawText(e.Graphics,"Simple",Font,new Rectangle(0,0,x,Height),Advanced?Muted:Navy,flags);
          TextRenderer.DrawText(e.Graphics,"Advanced",Font,new Rectangle(x+w,0,Width-x-w,Height),Advanced?Navy:Muted,flags);
          return;
        }
        var bounds=ClientRectangle;
        string caption=Text;
        int symbol=Symbol(Text);
        if(symbol>=0){
          caption=Text.Substring(1).TrimStart();
          int side=Height*2/3;
          int left=Height/4;
          var box=new Rectangle(left,(Height-side)/2,side,side);
          int variant=BackColor==Color.MistyRose?2:ForeColor==White&&Enabled?1:0;
          DrawIcon(e.Graphics,symbol,box,variant);
          bounds=Rectangle.FromLTRB(box.Right+Height/10,0,Width-Height/10,Height);
        }
        TextRenderer.DrawText(e.Graphics,caption,Font,bounds,text,
          (symbol>=0?TextFormatFlags.Left:TextFormatFlags.HorizontalCenter)|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine);
      }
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













