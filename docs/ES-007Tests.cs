using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Xml.Linq;

sealed partial class Panel {
    static int checks;
    static void Check(bool ok,string name) {
        if(!ok) throw new Exception(name);
        checks++;
    }
    static DrawingImage TestPattern(double w,double h) {
        return new DrawingImage(new GeometryDrawing(Theme.Surface2,null,new RectangleGeometry(new Rect(0,0,w,h))));
    }
    static string folder;
    partial void InspectDialog(Window dialog,ref bool handled) {
        handled=true;
        var pane=(StackPanel)dialog.Content;
        var root=new StackPanel { Background=Theme.Canvas,Width=490 };
        dialog.Content=null;
        root.Children.Add(new TextBlock { Text=dialog.Title,Margin=new Thickness(20,14,0,0),Foreground=Theme.Aqua,FontSize=20 });
        root.Children.Add(pane);
        root.Children.Add(new TextBlock { Text="ES-007   /   DATOS SINTÉTICOS",Margin=new Thickness(20,0,0,14),Foreground=Theme.Muted });
        root.Measure(new Size(490,double.PositiveInfinity));
        root.Arrange(new Rect(root.DesiredSize)); root.UpdateLayout();
        var bmp=new RenderTargetBitmap(490,(int)Math.Ceiling(root.ActualHeight),96,96,PixelFormats.Pbgra32);
        bmp.Render(root);
        var png=new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bmp));
        using(var stream=File.Open(Path.Combine(folder,dialog.Title+".png"),FileMode.CreateNew)) png.Save(stream);
        if(dialog.Title=="Calibrar") {
            var scale=((StackPanel)pane.Children[6]).Children.OfType<Slider>().Single();
            Check(Pixel(outputs[1])==0 && Pixel(outputs[0])==0xffa500,"selected only");
            scale.Value=72;
            Check(frames[0].Scale==72,"slider");
            var edits=(StackPanel)pane.Children[7];
            ((Button)edits.Children[2]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(frames[1].Scale==72,"copy");
            ((Button)edits.Children[1]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(frames[0].Scale==100 && frames[0].X==0 && frames[1].Scale==72,"reset role");
            var actions=(StackPanel)pane.Children[8];
            ((Button)actions.Children[1]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(isBlack,"Negro");
        }
    }
    static int Pixel(Output window,int dpi=96) {
        var root=(Grid)window.Content;
        root.Measure(new Size(400,218)); root.Arrange(new Rect(0,0,400,218)); root.UpdateLayout();
        var bmp=new RenderTargetBitmap(400*dpi/96,218*dpi/96,dpi,dpi,PixelFormats.Pbgra32);
        bmp.Render(root);
        int[] color=new int[1];
        bmp.CopyPixels(new Int32Rect(200*dpi/96,109*dpi/96,1,1),color,4,0);
        return color[0]&0xffffff;
    }
    void CheckPath() {
        if (Path.GetDirectoryName(config)!=Path.GetDirectoryName(typeof(Panel).Assembly.Location) || File.Exists(config))
            throw new InvalidOperationException("Ruta de prueba no aislada.");
    }
    void TestDialogs() {
        CheckPath();
        background.Text=@"C:\Ensayo\Acto 1 - Fondo.mp4";
        subtitles.Text=@"C:\Ensayo\Acto 1 - Subtitulos.mp4";
        Check(System.Windows.Automation.AutomationProperties.GetAutomationId(bgPreviewImage)=="PanelPreviewFondos","id vista fondos");
        Check(System.Windows.Automation.AutomationProperties.GetAutomationId(subPreviewImage)=="PanelPreviewSubtitulos","id vista subtitulos");
        previewSession=true;
        clock=(ClockGroup)new ParallelTimeline().CreateClock(true);
        bgReady=subReady=true; duration=120; subtitlesDuration=60;
        mainImage=TestPattern(1920,1080); sideImage=TestPattern(1024,768);
        outputs.Add(new Output(mainImage,"Centro",true)); outputs.Add(new Output(sideImage,"Lateral",true));
        var previewGrid=(Grid)outputs[0].Content;
        Check(previewGrid.Children.Count==2 && previewGrid.Children[0] is Image && previewGrid.Children[1] is Border &&
            !previewGrid.Children.OfType<FrameworkElement>().Any(e=>!(e is Image) && !(e is Border)),"salida ensayo solo imagen y negro");
        var realOutput=new Output(mainImage,"Centro",false);
        var realGrid=(Grid)realOutput.Content;
        Check(realGrid.Children.Count==2 && realGrid.Children[0] is Image && realGrid.Children[1] is Border &&
            realOutput.WindowStyle==WindowStyle.None &&
            !realGrid.Children.OfType<FrameworkElement>().Any(e=>!(e is Image) && !(e is Border)),"salida fisica solo imagen y negro");
        realOutput.SetAdjustable(true);
        Check(realOutput.Adjustable && realOutput.WindowStyle==WindowStyle.None && realOutput.ResizeMode==ResizeMode.NoResize,"salida fisica ajustable sin marco");
        realOutput.SetAdjustable(false);
        Check(!realOutput.Adjustable,"bloqueo salida fisica");
        realOutput.Close();
        UpdateVisualState();
        Check(outputs.All(o=>o.Adjustable),"preparacion permite mover y redimensionar");
        isBlack=true; ApplyBlack();
        var beforeAdjust=Profile().ToString();
        mode=PanelMode.Operation; running=true; UpdateVisualState();
        Check(!outputs.Any(o=>o.Adjustable),"operacion en vivo bloquea ventanas");
        adjustBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(mode==PanelMode.Preparation && !running && outputs.All(o=>o.Adjustable),"boton Ajustar vuelve a preparacion");
        Check(isBlack && Profile().ToString()==beforeAdjust,"ajustar conserva Negro y encuadre");
        FitOutputs();
        Check(outputs.All(o=>o.Width<=400 && o.Height==218),"encajar ventanas de ensayo pequenas");
        Check(adjustBtn!=null && fitBtn!=null &&
            System.Windows.Automation.AutomationProperties.GetName(fitBtn)=="Encajar salidas en su pantalla asignada" &&
            System.Windows.Automation.AutomationProperties.GetName(adjustBtn)=="Ajustar salidas","botones ajustar y encajar");
        Check(System.Windows.Automation.AutomationProperties.GetAutomationId(outputs[0])=="SalidaEnsayoCentro","id salida centro");
        Check(System.Windows.Automation.AutomationProperties.GetAutomationId(outputs[1])=="SalidaEnsayoLateral","id salida lateral");
        Check(System.Windows.Automation.AutomationProperties.GetAutomationId((DependencyObject)((Grid)outputs[0].Content).Children[0])=="SalidaEnsayoCentroImagen","id imagen centro");
        Check(System.Windows.Automation.AutomationProperties.GetAutomationId((DependencyObject)((Grid)outputs[1].Content).Children[0])=="SalidaEnsayoLateralImagen","id imagen lateral");
        DrawFrames(-1);
        frames[0].Scale=86; isBlack=false;
        var before=Profile().ToString();
        ApplyBlack();
        DrawFrames(0);
        foreach(int dpi in new[]{96,120,144,192})
            Check(Pixel(outputs[0],dpi)==0xffa500,"cross dpi "+dpi);
        Check(Pixel(outputs[1])!=0xffa500,"other");
        SetBlack(true);
        Check(Pixel(outputs[0])==0 && Pixel(outputs[1])==0,"black");
        SetBlack(false);
        DrawFrames(-1);
        Check(Pixel(outputs[0])!=0xffa500,"clean");
        Check(outputs.All(o=>o.WindowStyle==WindowStyle.None && o.ResizeMode==ResizeMode.NoResize),"borderless");
        stablePosition=70;
        ApplyBlack();
        Check(Pixel(outputs[0])!=0 && Pixel(outputs[1])==0,"short");
        stablePosition=0;
        Calibrate();
        Check(Profile().ToString()==before && isBlack && editor==null,"cancel");
        ReplaceAct();
        Check(candidate==null && !running && Profile().ToString()==before,"cancel act");
        var original=new[]{background.Text,subtitles.Text};
        candidate=new[]{"B Fondo.mp4","B Sub.mp4"};
        subReady=false; CommitAct();
        Check(background.Text==original[0] && subtitles.Text==original[1],"one opened");
        subReady=true; subtitlesDuration=0; CommitAct();
        Check(background.Text==original[0] && subtitles.Text==original[1],"invalid duration");
        subtitlesDuration=60; CommitAct();
        Check(background.Text=="B Fondo.mp4" && subtitles.Text=="B Sub.mp4" && candidate==null,"B");
        candidate=original; CommitAct();
        Check(background.Text==original[0] && subtitles.Text==original[1] && Profile().ToString()==before,"A again");
        bool rejected=false;
        try { LocalVideo(Path.Combine(folder,"missing.mp4"),"sub"); } catch(InvalidOperationException) { rejected=true; }
        Check(rejected,"missing video");
        Save();
        var restored=new Panel();
        Check(restored.Profile().ToString()==before,"reopen");
        Check(restored.background.Text==background.Text,"paths");
        duration=2730; seek.Maximum=duration;
        clock=(ClockGroup)new ParallelTimeline { Duration=new Duration(TimeSpan.FromSeconds(duration)) }.CreateClock(true);
        clock.Controller.Begin(); clock.Controller.Pause();
        Jump(2100); Check(Current==2100 && !running,"35");
        Jump(2040); Check(Current==2040 && !running,"34");
        Jump(0); Check(Current==0 && !running,"start");
        pendingSeek=false; running=true;
        clock.Controller.SeekAlignedToLastTick(TimeSpan.FromSeconds(2730),TimeSeekOrigin.BeginTime);
        Tick();
        Check(atEnd && isBlack && !running && Current==duration,"end");
        Reset("");
    }
    [STAThread] public static void Main() {
        folder=AppDomain.CurrentDomain.BaseDirectory;
        Environment.SetEnvironmentVariable("ESCENASYNC_CONFIG",Path.Combine(folder,Guid.NewGuid()+".xml"));
        foreach(int w in new[]{1920,3840}) {
            var screen=new System.Drawing.Rectangle(0,0,w,1080);
            var fit=OutputGeometry.Fit(screen);
            Check(OutputGeometry.AtScreen(fit,screen) && fit.Width==w && fit.Height==1080,"encaje pantalla completa "+w);
        }
        var lateral=new System.Drawing.Rectangle(1920,0,1280,720);
        Check(OutputGeometry.AtScreen(OutputGeometry.Fit(lateral),lateral),"encaje pantalla lateral");
        Check(OutputGeometry.CanAdjust(true,false,false,false) && !OutputGeometry.CanAdjust(true,true,false,false) &&
            !OutputGeometry.CanAdjust(false,false,false,false) && !OutputGeometry.CanAdjust(true,false,true,false) &&
            !OutputGeometry.CanAdjust(true,false,false,true),"ajuste solo en preparacion sin vivo");
        Check(OutputGeometry.Hit(400,218,2,2)==5 && OutputGeometry.Hit(400,218,398,2)==6 &&
            OutputGeometry.Hit(400,218,2,216)==9 && OutputGeometry.Hit(400,218,398,216)==10 &&
            OutputGeometry.Hit(400,218,200,109)==0,"zonas de movimiento sin marco");
        var startRect=new System.Drawing.Rectangle(100,100,400,218);
        var rightRect=OutputGeometry.Resize(startRect,60,-20,2);
        Check(rightRect.X==100 && rightRect.Y==100 && rightRect.Width==460 && rightRect.Height==218,"redimension derecha");
        var cornerRect=OutputGeometry.Resize(startRect,-30,-20,5);
        Check(cornerRect.X==70 && cornerRect.Y==80 && cornerRect.Width==430 && cornerRect.Height==238,"redimension esquina");
        var tinyRect=OutputGeometry.Resize(startRect,1000,1000,5);
        Check(tinyRect.Width==OutputGeometry.MinWidth && tinyRect.Height==OutputGeometry.MinHeight,"tamano minimo ventana");
        var framing=new Frame { Width=1920, Height=1080, Aspect=16.0/9, Scale=80, X=120, Y=-40 };
        framing.ResizeTo(960,540);
        Check(framing.Width==960 && framing.Height==540 && framing.X==60 && framing.Y==-20 &&
            framing.Scale==80 && Math.Abs(framing.Aspect-16.0/9)<.0001,"encuadre conserva proporcion al redimensionar");
        framing.ResizeTo(1920,1080);
        Check(framing.Width==1920 && framing.Height==1080 && framing.X==120 && framing.Y==-40 &&
            framing.Scale==80,"encuadre vuelve al encajar en pantalla");
        Check(Frame.Valid(new[]{3,2,0},3),"shared");
        Check(Frame.Valid(new[]{4,2,3},4),"independent");
        Check(!Frame.Valid(new[]{2,2,0},3),"duplicate");
        Check(!Frame.Valid(new[]{2,0,3},3),"missing");
        Check(!Frame.Valid(new[]{4,2,3},3),"disconnect");
        Check(Frame.Read(null).Length==3,"legacy");
        foreach(int w in new[]{1280,1920,3840}) {
            Frame f=new Frame { Width=w, Height=1080, X=10000, Y=-10000, Scale=80, Aspect=16.0/9 };
            Rect r=f.Bounds();
            Check(r.Left>=0 && r.Top>=0 && r.Right<=w+.001 && r.Bottom<=1080,"clip");
            Check(Math.Abs(r.Width/r.Height-f.Aspect)<.001,"aspect");
            string xml=f.Xml().ToString();
            foreach(double ar in new[]{16.0/9,4.0/3,16.0/9}) {
                var inside=Frame.Fit(r,ar);
                Check(inside.Width<=r.Width+.001 && inside.Height<=r.Height+.001,"bands");
                f.Render(TestPattern(ar*900,900),false);
                Check(f.Xml().ToString()==xml,"A B A");
            }
        }
        Console.WriteLine("Geometry checks="+checks);
        new Application();
        new Panel().TestDialogs();
        Console.WriteLine("Total ES007="+checks);
    }
}
