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
    static bool night;
    static Color Surface=Color.FromArgb(255,255,255),Header,Selection,FieldShade;
    static Color Blend(Color a,Color b,int percent)
    {
      int p=100-percent;
      return Color.FromArgb((a.R*p+b.R*percent)/100,(a.G*p+b.G*percent)/100,(a.B*p+b.B*percent)/100);
    }
    static Color RailButton=Color.FromArgb(32,66,77);
    static Color Navy=Color.FromArgb(16,43,54), Ink=Color.FromArgb(20,47,59), Muted=Color.FromArgb(75,107,119),
      Teal=Color.FromArgb(6,119,103), Mint=Color.FromArgb(81,223,189), Canvas=Color.FromArgb(243,247,247), White=Color.White;
    readonly FileQueue queue=new FileQueue();
    readonly ListBox subs=new ListBox(), audio=new ListBox(), art=new ListBox();
    readonly List<Track> order=new List<Track>();
    readonly Dictionary<string,string> changes=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    readonly DataGridView grid=new DataGridView();

    Button fields;
    readonly string[] presetNames={"Common","Audiobook","Movie & TV","Music","All tags"};
    int preset;
    void SetPreset(int index){
      preset=index;
      fields.Text=presetNames[index]+"  ▾";
      ApplyResponsiveLayout();
      if(!loading)FillGrid();
    }
    void PickPreset(){
      var menu=NewMenu();
      for(int i=0;i<presetNames.Length;i++){
        int choice=i;
        var item=new ToolStripMenuItem(presetNames[i].Replace("&","&&")){Checked=i==preset};
        item.Click+=(s,e)=>SetPreset(choice);
        menu.Items.Add(item);
      }
      menu.Closed+=(s,e)=>BeginInvoke(new Action(menu.Dispose));
      menu.Show(fields,0,fields.Height);
    }
    readonly Panel stage=new Panel(), welcome=new Panel(), work=new Panel();
    static Label MediaTitle()
    {
      var fonts=new System.Drawing.Text.PrivateFontCollection();
      byte[] bytes;
      using(var input=typeof(Editor).Assembly.GetManifestResourceStream("Rosario-Bold.ttf"))
      using(var reader=new BinaryReader(input))bytes=reader.ReadBytes((int)input.Length);
      // GDI+ can refer to the embedded font bytes for the label's lifetime.
      var pinned=System.Runtime.InteropServices.GCHandle.Alloc(bytes,System.Runtime.InteropServices.GCHandleType.Pinned);
      fonts.AddMemoryFont(pinned.AddrOfPinnedObject(),bytes.Length);
      var face=new Font(fonts.Families[0],19,FontStyle.Bold);
      var label=new Label{Font=face,ForeColor=Ink,UseMnemonic=false,UseCompatibleTextRendering=true,
        TextAlign=ContentAlignment.MiddleLeft,Margin=new Padding(0,0,0,3)};
      label.Disposed+=(s,e)=>{face.Dispose();fonts.Dispose();pinned.Free();};
      return label;
    }
    readonly Label title=MediaTitle(), details=LabelOf("Open a media file.",10,Muted),
      status=LabelOf("",10,Muted), count=LabelOf("FILES   /   0",9,Muted);
    readonly CheckBox decode=new ThemeCheck{Text="Full decode on copy",Checked=false,AutoSize=true,MaximumSize=new Size(203,0)},
      extended=new ThemeCheck{Text="Extended MP4 tags",AutoSize=true};
    readonly Button save, replace, cancel, configure, add;
    readonly TableLayoutPanel root, footer;
    readonly TableLayoutPanel sidebar, inspector;
    readonly FlowLayoutPanel compactBar, footerActions;
    readonly TableLayoutPanel footerMessages;
    Label welcomeHeading, welcomeHint, welcomeFormats;
    Badge welcomeBadge;
    bool applyingLayout, advanced;
    Button mode, compactQueue;
    readonly SaveProgress progress=new SaveProgress{Dock=DockStyle.Fill,Margin=Padding.Empty,Visible=false};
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
      Text="Media Metahuman — Metadata Editor"; Font=new Font("Segoe UI Semibold",11); ForeColor=Ink;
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

      sidebar=Rows(Surface,16,63,29,43,-1,42,43);
      var rail=sidebar;
      root.Controls.Add(rail,0,0); root.SetRowSpan(rail,3);
      var brand=Flow(); brand.Controls.Add(new Badge(34){Margin=new Padding(0,7,8,0)});
      brand.Controls.Add(LabelOf("Media\nMetahuman",13,Ink));
      rail.Controls.Add(brand,0,0); rail.Controls.Add(count,0,1);
      add=ButtonOf("＋  Add files",ChooseFiles,Mint,Navy); add.Dock=DockStyle.Top; rail.Controls.Add(add,0,2);
      ListStyle(queue,Surface);
      queue.Reorder=ReorderQueue;
      queue.Pick=PickBatch;
      queue.KeyDown+=(s,e)=>{if(e.Control&&e.KeyCode==Keys.A){SetBatchAll();e.SuppressKeyPress=true;}};
      navTips.SetToolTip(count,"Drag files to reorder, or use Alt + Up / Down.");
      queue.DrawItem+=(s,e)=>{
        if(e.Index<0)return;
        var path=(string)queue.Items[e.Index];
        DrawRow(e,queue,path,true);
        if(batchFiles.Contains(path)){
          int d=Pixels(17);var r=new Rectangle(Pixels(6),e.Bounds.Top+Pixels(5),d,d);
          using(var b=new SolidBrush(Mint))e.Graphics.FillEllipse(b,r);
          MenuTheme.Tick(e.Graphics,r,Navy);
        }
      };
      FormClosed+=(s,e)=>ClearTiles();
      queue.MouseMove+=(s,e)=>{
        int row=queue.IndexFromPoint(e.Location);
        string file=row<0?"":Path.GetFileName((string)queue.Items[row]);
        if(navTips.GetToolTip(queue)!=file)navTips.SetToolTip(queue,file);
      };
      queue.SelectedIndexChanged+=async(s,e)=>{if(!selecting && queue.SelectedItem!=null) await Open((string)queue.SelectedItem,false);};
      rail.Controls.Add(queue,0,3);
      var remove=ButtonOf("−  Remove file",RemoveFile,RailButton,Ink);
      remove.Dock=DockStyle.Bottom; rail.Controls.Add(remove,0,4);
      configure=ButtonOf("⚙  Set up FFmpeg",ChooseTools,RailButton,Ink);
      configure.Dock=DockStyle.Bottom; rail.Controls.Add(configure,0,5);

      stage.Dock=DockStyle.Fill; stage.Padding=new Padding(20); stage.Margin=Padding.Empty;
      root.Controls.Add(stage,1,1);
      BuildWelcome(); BuildWork();

      inspector=Rows(Surface,15,32,136,31,51,36,83,-1);
      root.Controls.Add(inspector,2,1);
      inspector.Controls.Add(LabelOf("FILE DETAILS",9,Muted),0,0);
      details.Dock=DockStyle.Fill; inspector.Controls.Add(details,0,1);
      inspector.Controls.Add(LabelOf("SAVE OPTIONS",9,Muted),0,2);
      inspector.Controls.Add(decode,0,3); inspector.Controls.Add(extended,0,4);
      var note=LabelOf("Extended MP4 tags use mdta. Some players only display traditional tags.",9,Muted);
      note.Dock=DockStyle.Fill; inspector.Controls.Add(note,0,5);
      extended.CheckedChanged+=(s,e)=>{
        if(loading||media==null)return;
        Remember("extended tags");
        if(historyEnabled)undo.Last().Extended=!extended.Checked;
        trackDirty=true;
      };

      footer=new TableLayoutPanel{Dock=DockStyle.Fill,BackColor=Surface,Margin=Padding.Empty,Padding=new Padding(10,5,8,4),ColumnCount=2,RowCount=2};
      footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
      footer.RowStyles.Add(new RowStyle(SizeType.Percent,100)); footer.RowStyles.Add(new RowStyle(SizeType.Absolute,0));
      footer.Paint+=(s,e)=>DrawRule(footer,e.Graphics,DockStyle.Top);
      sidebar.Paint+=(s,e)=>DrawRule(sidebar,e.Graphics,DockStyle.Right);
      inspector.Paint+=(s,e)=>DrawRule(inspector,e.Graphics,DockStyle.Left);

      root.Controls.Add(footer,1,2); root.SetColumnSpan(footer,2);
      footerMessages=Rows(Surface,0,23,8); var messages=footerMessages;
      status.AutoSize=false; status.Dock=DockStyle.Fill; status.AutoEllipsis=true;
      messages.Controls.Add(status,0,0); messages.Controls.Add(progress,0,1); footer.Controls.Add(messages,0,0);
      footerActions=Flow(); var actions=footerActions; actions.AutoSize=true;
      cancel=ButtonOf("Cancel",()=>{if(busy!=null) busy.Cancel();},Canvas,Ink);
      replace=ButtonOf("Replace original…",()=>Save(true),Canvas,Ink);
      save=ButtonOf("✓  Save copy…",()=>Save(false),Mint,Navy);
      actions.Controls.AddRange(new Control[]{cancel,replace,save}); footer.Controls.Add(actions,1,0);

      compactBar=Flow();compactBar.WrapContents=true;
      compactBar.BackColor=Surface;
      compactBar.Paint+=(s,e)=>DrawRule(compactBar,e.Graphics,DockStyle.Bottom);
      compactBar.Padding=new Padding(14,7,2,0);
      openButton=ButtonOf("▰  Open",ChooseFiles,Canvas,Ink);
      resetButton=ButtonOf("⟲  Reset",ResetMenu,Canvas,Ink);
      compactBar.Controls.AddRange(new Control[]{openButton,resetButton});
      compactQueue=ButtonOf("▣  Queue",ChooseQueued,Canvas,Ink);
      compactBar.Controls.Add(compactQueue);
      batchButton=ButtonOf("▣  Batch edit",BatchEdit,Canvas,Ink);
      compactBar.Controls.Add(batchButton);
      var preferences=ButtonOf("⚙  Settings",ShowSettings,Canvas,Ink);
      compactBar.Controls.Add(preferences);
      settingsButton=preferences;
      compactBar.Controls.Add(ButtonOf("ⓘ  Details",ShowDetails,Canvas,Ink));
      mode=ButtonOf("Simple        Advanced",ToggleMode,Canvas,Ink);
      ((HarborButton)mode).IsSwitch=true;
      compactBar.Controls.Add(mode);
      root.Controls.Add(compactBar,1,0);
      root.SetColumnSpan(compactBar,2);

      int saved=1;
      try{
        if(File.Exists(PalettePath)){
          var values=File.ReadAllLines(PalettePath);
          int index;
          if(values.Length>0&&Int32.TryParse(values[0],out index)&&index>=0&&index<names.Length)saved=index;
          if(values.Length>1&&(values[1]=="dark"||values[1]=="light"))themeMode=values[1];
          historyEnabled=values.Length<3||values[2]!="no-history";
        }
      }catch(IOException){}catch(UnauthorizedAccessException){}
      night=UseDarkTheme();ApplyPalette(saved);
      HandleCreated+=(s,e)=>ThemeTitle(this);ThemeTitle(this);
            ToggleMode(false);
      BindDrop(this);
      foreach(var page in fullTabs.Where(p=>p.Parent==null))BindDrop(page);
      KeyDown+=(s,e)=>{
        if(busy!=null) return;
        if(historyEnabled&&e.Control&&!grid.IsCurrentCellInEditMode&&(e.KeyCode==Keys.Z||e.KeyCode==Keys.Y)){
          StepHistory(e.KeyCode==Keys.Y||e.Shift);e.SuppressKeyPress=true;return;
        }
        if(e.Alt&&queue.Focused&&(e.KeyCode==Keys.Up||e.KeyCode==Keys.Down)){
          ReorderQueue(queue.SelectedIndex,queue.SelectedIndex+(e.KeyCode==Keys.Up?-1:1));e.SuppressKeyPress=true;
        }
        if(e.Control&&e.KeyCode==Keys.Tab&&media!=null&&busy==null){
          int next=activePage;
          do{next=(next+(e.Shift?nav.Length-1:1))%nav.Length;}while(!HasPage(next));
          SelectPage(next);
          nav[activePage].Focus();e.SuppressKeyPress=true;
        }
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

    static readonly string[] names={"Mint","Orange","Lime & Emerald","Slate","Electric Cobalt"};
    Button openButton,resetButton,chooseButton;
    static int palette;
    Button settingsButton;
    string PalettePath {get{return Path.Combine(Path.GetDirectoryName(settings),"palette.txt");}}
    static void DrawIcon(Graphics g,int index,Rectangle box,int variant=0)
    {
      if(icons==null)return;
      g.DrawImage(icons,box,index*96,variant==1?96:0,96,96,GraphicsUnit.Pixel);
    }

    sealed class MenuTheme:ToolStripProfessionalRenderer
    {
      protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e){
        using(var brush=new SolidBrush(e.Item.Selected?Selection:e.Item.BackColor))
          e.Graphics.FillRectangle(brush,new Rectangle(Point.Empty,e.Item.Size));
      }
      protected override void OnRenderImageMargin(ToolStripRenderEventArgs e){}
      protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e){
        using(var pen=new Pen(Blend(Surface,Ink,20)))e.Graphics.DrawRectangle(pen,0,0,e.ToolStrip.Width-1,e.ToolStrip.Height-1);
      }
      protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e){
        e.TextColor=e.Item.Enabled&&!(e.Item is ToolStripLabel)?Ink:Muted;
        var rect=e.TextRectangle;
        e.TextRectangle=new Rectangle(rect.X,0,rect.Width,e.Item.Height);
        e.TextFormat|=TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter;
        base.OnRenderItemText(e);
      }
      protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e){
        e.ArrowColor=Ink;base.OnRenderArrow(e);
      }
      protected override void OnRenderItemImage(ToolStripItemImageRenderEventArgs e){
        if(!(e.Item.Tag is Color)){base.OnRenderItemImage(e);return;}
        var r=e.ImageRectangle;
        int d=Math.Min(r.Width,r.Height)-2;
        var circle=new Rectangle(r.Left+(r.Width-d)/2,(e.Item.Height-d)/2,d,d);
        e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using(var brush=new SolidBrush((Color)e.Item.Tag))e.Graphics.FillEllipse(brush,circle);
        if(((ToolStripMenuItem)e.Item).Checked)Tick(e.Graphics,circle,Navy);
      }
      protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e){
        if(e.Item.Tag is Color){OnRenderItemImage(e);return;}
        var r=e.ImageRectangle;
        r.Y=(e.Item.Height-r.Height)/2;
        Tick(e.Graphics,r,Ink);
      }
      public static void Tick(Graphics g,Rectangle r,Color color){
        float d=Math.Min(r.Width,r.Height);
        g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using(var pen=new Pen(color,Math.Max(1.5f,d*.115f))){
          pen.StartCap=pen.EndCap=System.Drawing.Drawing2D.LineCap.Round;
          g.DrawLines(pen,new[]{new PointF(r.Left+d*.23f,r.Top+d*.52f),new PointF(r.Left+d*.43f,r.Top+d*.71f),new PointF(r.Left+d*.77f,r.Top+d*.31f)});
        }
      }
      protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e){
        using(var pen=new Pen(Blend(Surface,Ink,15)))e.Graphics.DrawLine(pen,6,e.Item.Height/2,e.Item.Width-6,e.Item.Height/2);
      }
    }
    ContextMenuStrip NewMenu(){
      var menu=new ContextMenuStrip{ImageScalingSize=new Size(Pixels(18),Pixels(18)),Font=Font,BackColor=Surface,ForeColor=Ink,Renderer=new MenuTheme()};
      menu.ItemAdded+=(s,e)=>{
        e.Item.BackColor=Surface;
        if(!(e.Item is ToolStripSeparator))e.Item.Padding=new Padding(Pixels(4),Pixels(6),Pixels(8),Pixels(6));
      };
      return menu;
    }
    void ResetMenu()
    {
      if(media==null||busy!=null)return;
      grid.EndEdit();
      var menu=NewMenu();
      if(historyEnabled){
        menu.Items.Add("Undo"+(undo.Count>0?" "+undo.Last().Label:"")+"    Ctrl+Z",null,(s,e)=>StepHistory(false)).Enabled=undo.Count>0;
        menu.Items.Add("Redo"+(redo.Count>0?" "+redo.Last().Label:"")+"    Ctrl+Y",null,(s,e)=>StepHistory(true)).Enabled=redo.Count>0;
        menu.Items.Add(new ToolStripSeparator());
      }
      menu.Items.Add("Revert edits",null,async(s,e)=>{
        if(media!=null&&busy==null&&Discard())await Open(media.Path,true);
      }).Enabled=HasEdits;
      menu.Items.Add(advanced?"Clear queue":"Close file",null,(s,e)=>{
        if(busy!=null||!Discard())return;
        selecting=true;queue.Items.Clear();selecting=false;ClearTiles();batchFiles.Clear();
        ClearHistory();media=null;changes.Clear();trackDirty=false;order.Clear();
        loading=true;grid.Rows.Clear();loading=false;
        art.Items.Clear();audio.Items.Clear();subs.Items.Clear();
        SelectPage(0);status.Text="";UpdateUI();
      });
      menu.Closed+=(s,e)=>BeginInvoke(new Action(menu.Dispose));
      menu.Show(resetButton,0,resetButton.Height);
    }

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);
    [System.Runtime.InteropServices.DllImport("uxtheme.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int SetWindowTheme(IntPtr window,string app,string id);
    static void ThemeScroll(Control bar){
      if(bar.IsHandleCreated)SetWindowTheme(bar.Handle,night?"DarkMode_Explorer":null,null);
    }
    static void ThemeTitle(Form form){
      if(!form.IsHandleCreated)return;
      int value=night?1:0;
      DwmSetWindowAttribute(form.Handle,20,ref value,4);
    }
    string themeMode="system";
    bool UseDarkTheme(){
      if(themeMode!="system")return themeMode=="dark";
      try{return Convert.ToInt32(Microsoft.Win32.Registry.GetValue(
        @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1)??1)==0;}
      catch(System.Security.SecurityException){return false;}
      catch(UnauthorizedAccessException){return false;}
    }
    protected override void WndProc(ref Message m){
      base.WndProc(ref m);
      if(m.Msg==0x1A&&themeMode=="system"&&Visible&&!Disposing&&!IsDisposed&&night!=UseDarkTheme()){
        night=UseDarkTheme();ApplyPalette(palette);
      }
    }
    void SaveTheme(int choice){
      night=UseDarkTheme();
      ApplyPalette(choice);
      try{
        Directory.CreateDirectory(Path.GetDirectoryName(settings));
        File.WriteAllLines(PalettePath,new[]{choice.ToString(),themeMode,historyEnabled?"history":"no-history"});
      }catch(IOException ex){Notice(ex.Message);}catch(UnauthorizedAccessException ex){Notice(ex.Message);}
    }
    void ShowSettings()
    {
      SettingsMenu().Show(settingsButton,0,settingsButton.Height);
    }
    ContextMenuStrip SettingsMenu()
    {
      var menu=NewMenu();
      menu.Items.Add("Set up FFmpeg…",null,(s,e)=>ChooseTools());
      var historyItem=new ToolStripMenuItem("Undo history"){Checked=historyEnabled,Enabled=busy==null};
      historyItem.Click+=(s,e)=>{historyEnabled=!historyEnabled;ClearHistory();SaveTheme(palette);};
      menu.Items.Add(historyItem);
      menu.Items.Add(new ToolStripSeparator());
      var appearance=new ToolStripMenuItem("Appearance");
      var sub=NewMenu();appearance.DropDown=sub;menu.Items.Add(appearance);
      foreach(string key in new[]{"system","light","dark"}){
        string modeKey=key;
        var theme=new ToolStripMenuItem(key=="system"?"Use Windows setting":key=="light"?"Light":"Dark"){Checked=themeMode==key};
        theme.Click+=(s,e)=>{themeMode=modeKey;SaveTheme(palette);};
        sub.Items.Add(theme);
      }
      sub.Items.Add(new ToolStripSeparator());
      sub.Items.Add(new ToolStripLabel("Accent color"){ForeColor=Muted});
      for(int i=0;i<names.Length;i++){
        int choice=i;
        var item=new ToolStripMenuItem(names[i].Replace("&","&&")){Checked=i==palette};
        var dot=new Bitmap(Pixels(16),Pixels(16));
        item.Image=dot;item.Tag=Accent(i);
        item.Disposed+=(s,e)=>dot.Dispose();
        item.ForeColor=Ink;item.BackColor=Surface;
        item.Click+=(s,e)=>SaveTheme(choice);
        sub.Items.Add(item);
      }
      menu.Closed+=(s,e)=>BeginInvoke(new Action(()=>{sub.Dispose();menu.Dispose();}));
      return menu;
    }

    static Color Accent(int i)
    {
      return Color.FromArgb(255,Color.FromArgb(new[]{0x55DFBD,0xFF8C00,0xACE365,0xB9C8DB,0x76B4FF}[i]));
    }
    void ApplyPalette(int i)
    {
      var old=new[]{Navy,Teal,Mint,Canvas,RailButton,Surface,Ink,Muted};
      palette=i;
      // Keep the surfaces neutral. Only actions and selection cues use the accent.
      Navy=Color.FromArgb(24,34,50);
      Teal=ColorTranslator.FromHtml(new[]{"#087865","#A74100","#367344","#465973","#2456BE"}[i]);
      Mint=Accent(i);
      Canvas=night?Color.FromArgb(20,25,33):Color.FromArgb(240,244,249);
      Ink=night?Color.FromArgb(238,243,250):Color.FromArgb(28,40,58);
      Muted=night?Color.FromArgb(177,191,211):Color.FromArgb(79,97,121);
      Surface=night?Color.FromArgb(32,39,51):Color.FromArgb(255,255,255);
      Header=night?Color.FromArgb(47,57,71):Color.FromArgb(226,234,244);
      Selection=Blend(Surface,Mint,night?16:13);
      FieldShade=night?Color.FromArgb(38,47,59):Color.FromArgb(243,247,251);
      RailButton=night?Color.FromArgb(45,55,69):Color.FromArgb(235,240,247);
      RenderIcons();
      var next=new[]{Navy,Teal,Mint,Canvas,RailButton,Surface,Ink,Muted};
      Recolor(this,old,next);
      foreach(var page in fullTabs.Where(p=>p.Parent==null))Recolor(page,old,next);
      ThemeTitle(this);
      gridFrame.BackColor=Blend(Surface,Ink,night?19:21);
      grid.Columns[0].DefaultCellStyle.BackColor=FieldShade;
      valueStripe=Blend(Surface,night?White:Canvas,night?3:37);
      grid.BackgroundColor=grid.DefaultCellStyle.BackColor=Surface;
      grid.DefaultCellStyle.ForeColor=grid.DefaultCellStyle.SelectionForeColor=Ink;
      grid.GridColor=Blend(Surface,Ink,night?12:10);
      grid.ColumnHeadersDefaultCellStyle.BackColor=grid.ColumnHeadersDefaultCellStyle.SelectionBackColor=Header;
      grid.ColumnHeadersDefaultCellStyle.ForeColor=grid.ColumnHeadersDefaultCellStyle.SelectionForeColor=Ink;
      grid.DefaultCellStyle.SelectionBackColor=Selection;
      sidebar.BackColor=compactBar.BackColor=queue.BackColor=Surface;
      foreach(Control b in compactBar.Controls){b.BackColor=RailButton;b.ForeColor=Ink;}
      foreach(Control b in sidebar.Controls)if(b is Button&&b!=add){b.BackColor=RailButton;b.ForeColor=Ink;}

      fields.BackColor=Surface;fields.ForeColor=Ink;
      foreach(Control child in grid.Controls)if(child is ScrollBar)ThemeScroll(child);
      ThemeScroll(queue);ThemeScroll(chapterRows);

      removeCover.BackColor=RailButton;
      removeCover.ForeColor=night?Color.FromArgb(255,163,161):Color.FromArgb(161,43,50);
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

        root.RowStyles[2].Height=stacked?Pixels(82):Pixels(53);
        sidebar.Visible=showSidebar;inspector.Visible=showInspector;compactBar.Visible=true;
        openButton.Visible=!showSidebar;compactQueue.Visible=advanced&&!showSidebar;
        batchButton.Visible=advanced;
        var detailsButton=compactBar.Controls.Cast<Control>().First(c=>c.Text.Contains("Details"));
        detailsButton.Visible=advanced&&!showInspector;
        int barWidth=ClientSize.Width-(showSidebar?Pixels(218):0);
        int required=compactBar.Padding.Horizontal+compactBar.Controls.Cast<Control>()
          .Where(b=>b.Visible).Sum(b=>b.Width+b.Margin.Horizontal);
        root.RowStyles[0].Height=Pixels(required>barWidth?89:50);
        stage.Padding=new Padding(Pixels(showSidebar?20:12));
        welcomeHeading.Text=advanced?(ClientSize.Width<Pixels(620)?"Drop media here":"Drop your media here"):"Drop a file here";
        welcomeHint.Text=advanced?"Edit tags, organize subtitles, or save cover art.":"Give it a title, tidy its tags, or add a cover.";
        welcomeHint.Visible=ClientSize.Width>=Pixels(650)&&ClientSize.Height>=Pixels(460);
        welcomeBadge.Visible=ClientSize.Height>=Pixels(410);
        welcomeFormats.Visible=ClientSize.Height>=Pixels(370);
        footer.RowStyles[0].SizeType=stacked?SizeType.Absolute:SizeType.Percent;
        footer.RowStyles[0].Height=stacked?Pixels(32):100;
        footer.RowStyles[1].SizeType=stacked?SizeType.Percent:SizeType.Absolute;
        footer.RowStyles[1].Height=stacked?100:0;
        footer.SetCellPosition(footerActions,new TableLayoutPanelCellPosition(stacked?0:1,stacked?1:0));
        footer.SetColumnSpan(footerMessages,stacked?2:1);
        footer.SetColumnSpan(footerActions,stacked?2:1);
        SizeTabs();
        grid.RowTemplate.Height=Pixels(31); grid.ColumnHeadersHeight=Pixels(35);
        var padding=grid.ColumnHeadersDefaultCellStyle.Padding;
        padding.Left=Pixels(14);grid.DefaultCellStyle.Padding=padding;grid.ColumnHeadersDefaultCellStyle.Padding=padding;
        grid.Columns[0].HeaderCell.Style.Padding=padding;
        FitFieldNames();
        foreach(DataGridViewRow row in grid.Rows)row.Height=Pixels(31);
        foreach(var list in new[]{subs,audio,art,chapterRows})list.ItemHeight=Pixels(38);
        queue.ItemHeight=Pixels(62);

      }finally{footer.ResumeLayout(true);root.ResumeLayout(true);applyingLayout=false;}
    }

    void ChooseQueued()
    {
      if(busy!=null||queue.Items.Count==0)return;
      using(var dialog=Dialog("File queue",new Size(390,260))){
        var layout=Rows(Surface,12,-1,42);
        var items=new FileQueue();
        items.Reorder=(from,to)=>{
          if(from==to)return;
          var selected=items.SelectedItem;
          var path=items.Items[from];items.Items.RemoveAt(from);items.Items.Insert(to,path);
          items.SelectedItem=selected;
        };
        ListStyle(items,Surface);
        items.ItemHeight=Pixels(62);
        items.DrawItem+=(s,e)=>DrawRow(e,items,e.Index<0?"":(string)items.Items[e.Index],true);
        foreach(string path in queue.Items)
          items.Items.Add(path);
        items.SelectedIndex=Math.Max(0,queue.SelectedIndex);
        items.DoubleClick+=(s,e)=>dialog.DialogResult=DialogResult.OK;
        layout.Controls.Add(items,0,0);DialogActions(dialog,layout,1);dialog.Controls.Add(layout);
        if(ShowEditorDialog(dialog)==DialogResult.OK&&items.SelectedIndex>=0){
          var paths=items.Items.Cast<string>().ToArray();
          if(!paths.SequenceEqual(queue.Items.Cast<string>())){Remember("queue move",null,true);ApplyOrder(paths);}
          queue.SelectedIndex=items.SelectedIndex;
        }
      }
    }

    void ShowDetails()
    {
      if(busy!=null)return;
      using(var dialog=Dialog("File details and save options",new Size(340,260))){
        var rows=Rows(Surface,12,-1,33,33,42);
        var info=LabelOf(details.Text,10,Muted);
        var full=new ThemeCheck{Text=decode.Text,Checked=decode.Checked,Enabled=decode.Enabled,AutoSize=true};
        var extra=new ThemeCheck{Text=extended.Text,Checked=extended.Checked,Enabled=extended.Enabled,AutoSize=true};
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
      if(back==Canvas&&fore==Ink)button.BackColor=RailButton;
      if(text=="↑" || text=="↓"){button.AutoSize=false;button.Size=new Size(34,33);}
      button.FlatAppearance.BorderSize=0; button.Click+=(s,e)=>action(); return button;
    }
    static void DrawRule(Control host,Graphics g,DockStyle edge){
      using(var pen=new Pen(Blend(Surface,Ink,14))){
        int r=host.Width-1,b=host.Height-1;
        if(edge==DockStyle.Right||edge==DockStyle.Left){
          int x=edge==DockStyle.Right?r:0;
          g.DrawLine(pen,x,0,x,b);
        }else{
          int y=edge==DockStyle.Bottom?b:0;
          g.DrawLine(pen,0,y,r,y);
        }
      }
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
      Color bg=dark?(selected?Selection:Surface):
        selected?Selection:e.Index%2==0?Canvas:Surface;
      using(var brush=new SolidBrush(list.BackColor))e.Graphics.FillRectangle(brush,e.Bounds);
      var row=Rectangle.Inflate(e.Bounds,-Pixels(1),-Pixels(2));
      e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
      using(var shape=Rounded(row,Pixels(10)))
      using(var brush=new SolidBrush(bg))e.Graphics.FillPath(brush,shape);
      if(selected){
        var marker=new Rectangle(row.Left+Pixels(4),row.Top+Pixels(7),Pixels(3),Math.Max(1,row.Height-Pixels(14)));
        using(var path=Rounded(marker,Pixels(2)))
        using(var brush=new SolidBrush(Mint))e.Graphics.FillPath(brush,path);
      }
      var label=Rectangle.Inflate(e.Bounds,-Pixels(10),0);
      if(dark){DrawQueueTile(e.Graphics,list,text,label,bg);((FileQueue)list).DrawInsertion(e,Mint);return;}
      if(list==audio||list==art){
        int side=Pixels(21);
        DrawIcon(e.Graphics,list==audio?13:1,new Rectangle(label.X,label.Y+(label.Height-side)/2,side,side));
        label.X+=side+Pixels(5);label.Width-=side+Pixels(5);
      }
      TextRenderer.DrawText(e.Graphics,text,Font,label,Ink,
        TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix);
      if((e.State&DrawItemState.Focus)!=0)e.DrawFocusRectangle();
    }

    void BuildWelcome()
    {
      welcome.Dock=DockStyle.Fill;
      var layout=Rows(Canvas,0,0,56,-1);
      
      layout.Controls.Add(LabelOf("Edit media metadata",23,Ink),0,1);
      var card=new Panel{Dock=DockStyle.Fill,BackColor=Canvas,Margin=Padding.Empty};
      card.Paint+=(s,e)=>{using(var pen=new Pen(Blend(Canvas,Ink,23)))
                  {
            e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using(var shape=Rounded(new Rectangle(1,1,card.Width-3,card.Height-3),Pixels(13)))
            {
              using(var brush=new SolidBrush(Surface))e.Graphics.FillPath(brush,shape);
              pen.DashStyle=System.Drawing.Drawing2D.DashStyle.Dot;e.Graphics.DrawPath(pen,shape);
            }
          }};
      var content=new TableLayoutPanel{AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,ColumnCount=1,RowCount=5,BackColor=Surface};
      welcomeBadge=new Badge(82){Anchor=AnchorStyles.None,Margin=new Padding(0,0,0,13)};
      content.Controls.Add(welcomeBadge,0,0);
      welcomeHeading=LabelOf("Drop your media here",20,Ink); CenterItem(content,welcomeHeading,1,3);
      welcomeHint=LabelOf("Edit tags, organize subtitles, or save cover art.",10,Muted); CenterItem(content,welcomeHint,2,7);
      CenterItem(content,chooseButton=ButtonOf("▰  Open file…",ChooseFiles,Mint,Navy),3,10);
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

    sealed class ThemeCheck:CheckBox
    {
      public ThemeCheck(){Cursor=Cursors.Hand;DoubleBuffered=true;}
      public override Size GetPreferredSize(Size proposed){
        var size=base.GetPreferredSize(proposed);
        int text=TextRenderer.MeasureText(Text,Font).Width;
        return new Size(text+Font.Height*6/5,Math.Max(size.Height,Font.Height+4));
      }
      protected override void OnPaint(PaintEventArgs e){
        e.Graphics.Clear(Parent==null?Surface:Parent.BackColor);
        int d=Math.Min(Font.Height*4/5,Height-2);
        if(d<4)return;
        var g=e.Graphics;
        g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        int y=(Height-d)/2;
        using(var box=Rounded(new Rectangle(1,y,d,d),d/4))
        using(var brush=new SolidBrush(Checked&&Enabled?Mint:Canvas))
        using(var line=new Pen(Checked&&Enabled?Mint:Muted,Math.Max(1,d/14f))){
          g.FillPath(brush,box);g.DrawPath(line,box);
        }
        if(Checked)using(var pen=new Pen(Enabled?Navy:Muted,d/8f)){
          pen.StartCap=pen.EndCap=System.Drawing.Drawing2D.LineCap.Round;
          g.DrawLines(pen,new[]{new PointF(d*.24f,y+d*.51f),new PointF(d*.45f,y+d*.72f),new PointF(d*.82f,y+d*.29f)});
        }
        TextRenderer.DrawText(g,Text,Font,Rectangle.FromLTRB(d+d/3,0,Width,Height),Enabled?Ink:Muted,
          TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding|TextFormatFlags.EndEllipsis);
        if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,ClientRectangle,Ink,Surface);
      }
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
        int radius=Math.Max(5,Height/3);
        bool primary=BackColor==Mint;

        Color fill=!Enabled?Blend(Surface,Ink,7):hovering?Blend(BackColor,primary?White:Mint,primary?12:15):BackColor;
        if(primary&&Enabled)fill=hovering?Blend(Selection,Mint,20):Selection;
        Color text=Enabled?(primary?Ink:ForeColor):Muted;
        using(var shape=Rounded(new Rectangle(0,0,Width-1,Height-1),radius))
        using(var brush=new SolidBrush(fill))
        {
          e.Graphics.FillPath(brush,shape);
          if(primary&&Enabled)using(var rim=new Pen(Mint,Math.Max(1,Height/28f)))e.Graphics.DrawPath(rim,shape);
          if(Focused&&ShowFocusCues)
            using(var pen=new Pen(Enabled&&fill==Teal?White:Teal))e.Graphics.DrawPath(pen,shape);
        }
        if(IsSwitch){
          int h=Height*3/5,w=h*2,x=TextRenderer.MeasureText("Simple",Font).Width+Height/3;
          var track=new Rectangle(x,(Height-h)/2,w,h);
          using(var path=Rounded(track,h/2))using(var brush=new SolidBrush(Advanced?Mint:Blend(Muted,Canvas,25)))e.Graphics.FillPath(brush,path);
          int inset=Math.Max(2,h/8);
          using(var knob=new SolidBrush(Advanced?Navy:night?Navy:White))e.Graphics.FillEllipse(knob,x+inset+(Advanced?h:0),track.Y+inset,h-2*inset,h-2*inset);
          var flags=TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine;
          TextRenderer.DrawText(e.Graphics,"Simple",Font,new Rectangle(0,0,x,Height),Advanced?Muted:Ink,flags);
          TextRenderer.DrawText(e.Graphics,"Advanced",Font,new Rectangle(x+w,0,Width-x-w,Height),Advanced?Ink:Muted,flags);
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
          int variant=Enabled?0:1;
          DrawIcon(e.Graphics,symbol,box,variant);
          bounds=Rectangle.FromLTRB(box.Right+Height/10,0,Width-Height/10,Height);
        }
        TextRenderer.DrawText(e.Graphics,caption,Font,bounds,text,
          TextFormatFlags.NoPrefix|(symbol>=0?TextFormatFlags.Left:TextFormatFlags.HorizontalCenter)|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine);
      }
    }

    sealed class Badge:Control
    {
      public Badge(int size){Size=new Size(size,size);SetStyle(ControlStyles.SupportsTransparentBackColor,true);BackColor=Color.Transparent;}
      protected override void OnPaint(PaintEventArgs e)
      {
        e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                var box=ClientRectangle;
        if(Width>Font.Height*2.3){
          using(var tile=Rounded(Rectangle.Inflate(box,-1,-1),Width/3))
          using(var brush=new SolidBrush(Selection))e.Graphics.FillPath(brush,tile);
          box.Inflate(-Width/7,-Height/7);
        }
        DrawIcon(e.Graphics,12,box);
      }
    }
  }
}
