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
    static M.Color SvgColor(string text){
      return (M.Color)M.ColorConverter.ConvertFromString(text);
    }
    // Each supplied SVG has one local gradient and clipping path.
    static M.Geometry Shape(XmlElement el){
      if(el.LocalName=="circle")
        return new M.EllipseGeometry(new W.Point(Number(el,"cx"),Number(el,"cy")),Number(el,"r"),Number(el,"r"));
      var shape=M.Geometry.Parse((el.GetAttribute("fill-rule")=="evenodd"||el.GetAttribute("clip-rule")=="evenodd"?"F0 ":"F1 ")+el.GetAttribute("d"));
      if(el.GetAttribute("transform")=="scale(.64)"){
        shape=shape.Clone();
        shape.Transform=new M.ScaleTransform(.64,.64);
      }
      return shape;
    }
    static void Artwork(M.DrawingContext dc,XmlElement svg){
      var stops=svg.GetElementsByTagName("stop");
      var gradient=new M.LinearGradientBrush(SvgColor(stops[0].Attributes["stop-color"].Value),
        SvgColor(stops[1].Attributes["stop-color"].Value),new W.Point(0,0),new W.Point(.35,1));
      var clip=Shape((XmlElement)svg.GetElementsByTagName("clipPath")[0].FirstChild);
      foreach(XmlElement el in svg.ChildNodes){
        if(el.LocalName=="path")PaintPart(dc,el,gradient);
        if(el.LocalName!="g")continue;
        dc.PushClip(clip);
        foreach(XmlElement part in el.ChildNodes)PaintPart(dc,part,gradient);
        dc.Pop();
      }
    }
    static void PaintPart(M.DrawingContext dc,XmlElement el,M.Brush gradient){
      string fill=el.GetAttribute("fill");
      M.Brush brush=fill.StartsWith("url(")?gradient:fill=="none"?null:new M.SolidColorBrush(SvgColor(fill));
      M.Pen pen=null;
      if(el.HasAttribute("stroke")){
        pen=new M.Pen(new M.SolidColorBrush(SvgColor(el.GetAttribute("stroke"))),Number(el,"stroke-width"));
        if(el.GetAttribute("stroke-linecap")=="round")pen.StartLineCap=pen.EndLineCap=M.PenLineCap.Round;
      }
      dc.DrawGeometry(brush,pen,Shape(el));
    }
    const int IconCount=16;
    static void RenderIcons(){
      // Reuse the supplied artwork and preserve its highlights and disabled row.
      var doc=new XmlDocument{XmlResolver=null};
      using(var input=typeof(Editor).Assembly.GetManifestResourceStream("Icons.svg"))doc.Load(input);
      if(palette!=1){
        var baseColor=Accent(palette);
        var shadow=night?Blend(baseColor,Teal,40):Teal;
        var colors=new System.Collections.Generic.Dictionary<string,Color>{
          {"#ffc400",night?baseColor:Blend(baseColor,Teal,28)},
          {"#ff8400",shadow},{"#ffce73",Blend(baseColor,White,22)},
          {"#d95c00",Blend(shadow,Navy,30)},{"#ffedac",Blend(baseColor,White,65)},
          {"#fff9e7",White},{"#fffdf6",White}
        };
        foreach(XmlAttribute attr in doc.SelectNodes("//@fill | //@stroke | //@stop-color")){
          Color c;
          if(colors.TryGetValue(attr.Value,out c))attr.Value="#"+(c.ToArgb()&0xffffff).ToString("X6");
        }
      }
      var visual=new M.DrawingVisual();
      int index=0;
      using(var dc=visual.RenderOpen()){
        foreach(XmlElement svg in doc.DocumentElement.ChildNodes){
          double scale=96.0/Double.Parse(svg.GetAttribute("viewBox").Split(' ')[2],System.Globalization.CultureInfo.InvariantCulture);
          dc.PushTransform(new M.TranslateTransform(96*(index%IconCount),96*(index/IconCount)));
          dc.PushTransform(new M.ScaleTransform(scale,scale));
          Artwork(dc,svg);
          dc.Pop();dc.Pop();
          index++;
        }
      }
            var sheet=new I.RenderTargetBitmap(IconCount*96,192,96,96,M.PixelFormats.Pbgra32);
      sheet.Render(visual);
      var bmp=new Bitmap(sheet.PixelWidth,192,System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
      var bits=bmp.LockBits(new Rectangle(0,0,bmp.Width,192),System.Drawing.Imaging.ImageLockMode.WriteOnly,bmp.PixelFormat);
      try{sheet.CopyPixels(W.Int32Rect.Empty,bits.Scan0,bits.Stride*192,bits.Stride);}
      finally{bmp.UnlockBits(bits);}

      if(icons!=null)icons.Dispose();
      icons=bmp;
    }
    static int Symbol(string text){
      if(String.IsNullOrEmpty(text))return -1;
      if(text.StartsWith("▣  Batch edit",StringComparison.Ordinal))return 15;
      if(text[0]=='✎')return 3;
      if(text[0]=='▰')return 2;
      if(text[0]=='✓'&&!text.Contains("Save"))return 14;
      if(text[0]=='ⓘ'||text[0]=='▣')return 9;
      int i="＋↻✓⇩−⚙☷▰⟲□".IndexOf(text[0]);
      return i<0?-1:i+2;
    }
 }
}
