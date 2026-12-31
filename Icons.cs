using System;
using System.Drawing;
using System.Xml;
using W=System.Windows;
using M=System.Windows.Media;
using I=System.Windows.Media.Imaging;
namespace MediaMetadataEditor {
 internal sealed partial class Editor {
    static Bitmap icons;
    static double Number(XmlNode node,string key){
      return Double.Parse(node.Attributes[key].Value,System.Globalization.CultureInfo.InvariantCulture);
    }
    static void RenderIcons(){
      var doc=new XmlDocument{XmlResolver=null};
      using(var input=typeof(Editor).Assembly.GetManifestResourceStream("Icons.svg"))doc.Load(input);
      var visual=new M.DrawingVisual();
      int count=0;
      using(var dc=visual.RenderOpen()){
        dc.PushTransform(new M.ScaleTransform(4,4));
        var mid=ColorTranslator.FromHtml(new[]{"#158579","#A76600","#48841D","#677487","#356CC2"}[palette]);
        for(int variant=0;variant<3;variant++){
          count=0;
          foreach(XmlNode icon in doc.DocumentElement.ChildNodes){
            dc.PushTransform(new M.TranslateTransform(24*count++,24*variant));
            foreach(XmlNode n in icon.ChildNodes){
              if(n.Name=="title")continue;
              bool light=n.Attributes["fill"].Value=="#54E3BC";
              var c=variant==1?(light?White:Mint):
                variant==2?(light?Color.FromArgb(207,66,71):Color.DarkRed):light?mid:Navy;
              var brush=new M.SolidColorBrush(M.Color.FromRgb(c.R,c.G,c.B));
              if(n.Name=="path")dc.DrawGeometry(brush,null,M.Geometry.Parse(n.Attributes["d"].Value));
              if(n.Name=="rect")dc.DrawRoundedRectangle(brush,null,new W.Rect(Number(n,"x"),Number(n,"y"),Number(n,"width"),Number(n,"height")),Number(n,"rx"),Number(n,"rx"));
              if(n.Name=="circle")dc.DrawEllipse(brush,null,new W.Point(Number(n,"cx"),Number(n,"cy")),Number(n,"r"),Number(n,"r"));
            }
            dc.Pop();
          }
        }
        dc.Pop();
      }
      var sheet=new I.RenderTargetBitmap(count*96,288,96,96,M.PixelFormats.Pbgra32);
      sheet.Render(visual);
      var bmp=new Bitmap(sheet.PixelWidth,288,System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
      var bits=bmp.LockBits(new Rectangle(0,0,bmp.Width,288),System.Drawing.Imaging.ImageLockMode.WriteOnly,bmp.PixelFormat);
      try{sheet.CopyPixels(W.Int32Rect.Empty,bits.Scan0,bits.Stride*288,bits.Stride);}
      finally{bmp.UnlockBits(bits);}
      if(icons!=null)icons.Dispose();
      icons=bmp;
    }
    static int Symbol(string text){
      if(String.IsNullOrEmpty(text))return -1;
      if(text[0]=='✎')return 3;
      int i="＋↻✓⇩−⚙☷▰⟲□".IndexOf(text[0]);
      return i<0?-1:i+2;
    }
 }
}
