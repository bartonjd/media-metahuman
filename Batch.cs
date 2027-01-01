using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace MediaMetadataEditor
{
  internal sealed partial class Editor
  {
    Button batchButton;
    readonly HashSet<string> batchFiles=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    void SetBatchAll()
    {
      batchFiles.Clear();batchFiles.UnionWith(queue.Items.Cast<string>());queue.Invalidate();
    }
    void PickBatch(int row,Keys keys)
    {
      if(busy!=null)return;
      if((keys&(Keys.Control|Keys.Shift))==0){
        batchFiles.Clear();queue.SelectedIndex=row;
      }else{
        int anchor=queue.SelectedIndex<0?row:queue.SelectedIndex;
        if((keys&Keys.Shift)!=0){
          if((keys&Keys.Control)==0)batchFiles.Clear();
          for(int i=Math.Min(anchor,row);i<=Math.Max(anchor,row);i++)batchFiles.Add((string)queue.Items[i]);
        }else{
          if(batchFiles.Count==0)batchFiles.Add((string)queue.Items[anchor]);
          var path=(string)queue.Items[row];
          if(!batchFiles.Add(path))batchFiles.Remove(path);
        }
      }
      queue.Invalidate();
      status.Text=batchFiles.Count==0?(HasEdits?"Unsaved changes":""):batchFiles.Count+" selected for batch editing";
    }

    static string BatchCopy(MediaTools tools,string path,Dictionary<string,string> fields,Track cover,
      bool decodeCopy,CancellationToken token,Action<string,double> report)
    {
      var file=tools.Probe(path,false,token);
      var edits=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
      foreach(var pair in fields){
        string old;file.Tags.TryGetValue(pair.Key,out old);
        if(DisplayValue(old)!=pair.Value)edits[pair.Key]=StoredValue(old,pair.Value);
      }
      if(cover!=null){
        int index=file.Tracks.FindIndex(t=>t.Cover);
        if(index<0)file.Tracks.Add(cover.Copy());else file.Tracks[index]=cover.Copy();
      }
      if(edits.Count==0&&cover==null)return null;
      var stem=Path.Combine(Path.GetDirectoryName(path),Path.GetFileNameWithoutExtension(path)+".edited");
      string ext=Path.GetExtension(path),dest=stem+ext;
      for(int n=2;File.Exists(dest)||Directory.Exists(dest);n++)dest=stem+" ("+n+")"+ext;
      bool extra=MediaTools.IsMp4(path)&&file.Tags.Keys.Concat(edits.Keys).Any(Mp4Metadata.IsExtendedKey);
      tools.Save(file,file.Tracks.Where(t=>t.Kind=="subtitle").ToArray(),edits,extra,dest,false,decodeCopy,
        msg=>{},token,report,true);
      return dest;
    }

    static readonly string[] batchKeys={"artist","author","album","album_artist","series","genre","date","narrator"};
    static readonly string[] batchNames={"Author / artist","Author tag","Album","Album artist","Series","Genre","Date","Narrator"};
    async void BatchEdit()
    {
      if(!advanced||busy!=null||queue.Items.Count<2)return;
      grid.EndEdit();
      var paths=queue.Items.Cast<string>().ToArray();
      var edits=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
      string image=null;
      using(var dialog=Dialog("Batch edit",new Size(760,520))){
        var layout=Rows(Surface,16,38,38,-1,46);
        layout.Controls.Add(LabelOf("Edit shared fields",14,Ink),0,0);
        layout.Controls.Add(LabelOf("Only checked fields change. Each verified copy is saved beside its original.",10,Muted),0,1);
        var split=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=Padding.Empty};
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,40));split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,60));
        layout.Controls.Add(split,0,2);
        var files=Rows(Canvas,8,42,-1);split.Controls.Add(files,0,0);
        var select=Flow();files.Controls.Add(select,0,0);
        var list=new CheckedListBox{CheckOnClick=true,Dock=DockStyle.Fill,BackColor=Canvas,ForeColor=Ink,
          BorderStyle=BorderStyle.None,IntegralHeight=false,HorizontalScrollbar=true,AccessibleName="Files to edit"};
        list.HandleCreated+=(s,e)=>ThemeScroll(list);
        files.Controls.Add(list,0,1);
        var selected=LabelOf("",10,Ink);
        var all=ButtonOf("All",()=>{for(int i=0;i<paths.Length;i++)list.SetItemChecked(i,true);},RailButton,Ink);
        var none=ButtonOf("None",()=>{for(int i=0;i<paths.Length;i++)list.SetItemChecked(i,false);},RailButton,Ink);
        select.Controls.AddRange(new Control[]{all,none,selected});
        for(int i=0;i<paths.Length;i++){
          string name=Path.GetFileName(paths[i]);
          if(paths.Count(p=>Path.GetFileName(p).Equals(name,StringComparison.OrdinalIgnoreCase))>1)name+="   ·   "+Path.GetDirectoryName(paths[i]);
          list.Items.Add(name,batchFiles.Contains(paths[i]));
        }
        selected.Text=list.CheckedItems.Count+" selected";
        list.ItemCheck+=(s,e)=>selected.Text=(list.CheckedItems.Count+(e.NewValue==CheckState.Checked?1:-1))+" selected";
        var form=new TableLayoutPanel{Dock=DockStyle.Fill,Margin=new Padding(10,0,0,0),ColumnCount=2,RowCount=batchKeys.Length+1};
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,155));form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        split.Controls.Add(form,1,0);
        var checks=new List<CheckBox>();var inputs=new List<TextBox>();
        for(int i=0;i<batchKeys.Length;i++){
          form.RowStyles.Add(new RowStyle(SizeType.Percent,10));
          var check=new ThemeCheck{Text=batchNames[i],AutoSize=true,Anchor=AnchorStyles.Left};
          var input=new TextBox{AccessibleName=batchNames[i],Anchor=AnchorStyles.Left|AnchorStyles.Right,BackColor=Canvas,ForeColor=Ink};
          input.TextChanged+=(s,e)=>check.Checked=input.Text.Length>0;
          checks.Add(check);inputs.Add(input);form.Controls.Add(check,0,i);form.Controls.Add(input,1,i);
        }
        form.RowStyles.Add(new RowStyle(SizeType.Percent,12));
        var artCheck=new ThemeCheck{Text="Cover art",AutoSize=true,Anchor=AnchorStyles.Left};
        Button pick=null;
        Action<string> setImage=path=>{
          if(!IsArtwork(path)||!File.Exists(path)){Notice("Choose a JPG or PNG image.");return;}
          image=path;artCheck.Checked=true;pick.Text=Path.GetFileName(path);
        };
        pick=ButtonOf("Choose or drop JPG / PNG",()=>{
          using(var file=new OpenFileDialog{Filter="Cover images|*.jpg;*.jpeg;*.png"})
            if(file.ShowDialog(dialog)==DialogResult.OK)setImage(file.FileName);
        },RailButton,Ink);
        pick.Dock=DockStyle.Fill;pick.AutoSize=false;pick.AllowDrop=true;
        pick.DragEnter+=(s,e)=>{if(e.Data.GetDataPresent(DataFormats.FileDrop))e.Effect=DragDropEffects.Copy;};
        pick.DragDrop+=(s,e)=>{var dropped=e.Data.GetData(DataFormats.FileDrop) as string[];if(dropped!=null&&dropped.Length==1)setImage(dropped[0]);};
        form.Controls.Add(artCheck,0,batchKeys.Length);form.Controls.Add(pick,1,batchKeys.Length);
        var buttons=Flow();buttons.FlowDirection=FlowDirection.RightToLeft;
        var cancelEdit=ButtonOf("Cancel",()=>dialog.DialogResult=DialogResult.Cancel,RailButton,Ink);
        var review=ButtonOf("Review changes…",()=>{
          if(list.CheckedItems.Count<2){MessageBox.Show(dialog,"Select at least two files.");return;}
          edits.Clear();
          for(int i=0;i<checks.Count;i++)if(checks[i].Checked){
            if(String.IsNullOrWhiteSpace(inputs[i].Text)){inputs[i].Focus();MessageBox.Show(dialog,"Enter a value or uncheck "+batchNames[i]+".");return;}
            edits[batchKeys[i]]=inputs[i].Text.Trim();
          }
          if(artCheck.Checked&&image==null){pick.PerformClick();return;}
          if(!artCheck.Checked&&edits.Count==0){MessageBox.Show(dialog,"Choose at least one field or cover image.");return;}
          var chosen=list.CheckedIndices.Cast<int>().Select(i=>paths[i]).ToArray();
          if(HasEdits&&media!=null&&chosen.Contains(media.Path,StringComparer.OrdinalIgnoreCase)){
            MessageBox.Show(dialog,"Save or revert the open file’s pending edits first, or uncheck it in this list.");return;
          }
          string summary=String.Join("\n",edits.Select(k=>batchNames[Array.IndexOf(batchKeys,k.Key)]+"    "+k.Value));
          if(artCheck.Checked)summary+="\nAdd or replace the first cover    "+Path.GetFileName(image);
          if(MessageBox.Show(dialog,summary+"\n\nSave verified .edited copies beside "+chosen.Length+" originals? Files already matching the edits will be skipped.",
            "Review batch",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
          paths=chosen;if(!artCheck.Checked)image=null;dialog.DialogResult=DialogResult.OK;
        },Mint,Navy);
        buttons.Controls.AddRange(new Control[]{review,cancelEdit});dialog.CancelButton=cancelEdit;
        layout.Controls.Add(buttons,0,3);dialog.Controls.Add(layout);
        dialog.Shown+=(s,e)=>FitButtons(dialog,(int)dialog.CurrentAutoScaleDimensions.Width);
        if(ShowEditorDialog(dialog)!=DialogResult.OK)return;
      }
      batchFiles.Clear();batchFiles.UnionWith(paths);queue.Invalidate();
      var saved=new List<string>();var errors=new List<string>();int skipped=0;
      bool full=decode.Checked;
      IProgress<Tuple<int,string,double>> report=new Progress<Tuple<int,string,double>>(p=>{
        if(busy==null||IsDisposed)return;
        progress.Style=ProgressBarStyle.Continuous;progress.Value=(int)(100*(p.Item1+p.Item3)/paths.Length);
        status.Text="File "+(p.Item1+1)+" of "+paths.Length+"   ·   "+p.Item2+"   ·   "+progress.Value+"%";
      });
      await Run("Preparing batch…",(tools,token)=>{
        var cover=image==null?null:tools.ReadArtwork(image,token);
        for(int i=0;i<paths.Length;i++){
          token.ThrowIfCancellationRequested();
          report.Report(Tuple.Create(i,"Reading",0d));
          try{
            string dest=BatchCopy(tools,paths[i],edits,cover,full,token,(stage,p)=>report.Report(Tuple.Create(i,stage,p)));
            if(dest==null)skipped++;else saved.Add(dest);
          }catch(OperationCanceledException){throw;}
          catch(Exception ex){errors.Add(Path.GetFileName(paths[i])+"   ·   "+ex.Message);}
        }
        return true;
      },done=>status.Text=saved.Count+" saved   ·   "+skipped+" unchanged   ·   "+errors.Count+" failed");
      if(closing||IsDisposed)return;
      foreach(var dest in saved)queue.Items.Add(dest);
      UpdateUI();
      if(errors.Count>0)Notice("These files could not be saved. The originals are unchanged.\n\n"+String.Join("\n",errors));
    }
  }
}
