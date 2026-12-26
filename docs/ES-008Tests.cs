using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Xml.Linq;

sealed partial class Panel {
    static int passed;
    static string dir=AppDomain.CurrentDomain.BaseDirectory;
    static string PathFor(string name) { return Path.Combine(dir,name); }
    static void Check(bool ok,string text) {
        if (!ok) throw new Exception(text);
        Console.WriteLine("OK "+(++passed)+" "+text);
    }
    bool warned;
    partial void ObserveNotice(string message,ref bool handled) {
        handled=true; if(message.Contains("proporción")) warned=true; Console.WriteLine(message);
    }
    void WaitFor(Func<bool> done,int ms=19000) {
        var watch=Stopwatch.StartNew();
        var frame=new DispatcherFrame();
        var timer=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(30) };
        timer.Tick+=delegate { if(done() || watch.ElapsedMilliseconds>ms) frame.Continue=false; };
        timer.Start(); Dispatcher.PushFrame(frame); timer.Stop();
        if (!done()) throw new Exception("Tiempo agotado: "+status.Text);
    }
    void Settle() {
        var watch=Stopwatch.StartNew();
        WaitFor(()=>watch.ElapsedMilliseconds>=400);
    }
    static int Pixel(FrameworkElement item,string name,int dx=0,int dy=0) {
        int w=(int)item.ActualWidth,h=(int)item.ActualHeight;
        var bmp=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
        var visual=new DrawingVisual();
        using(var d=visual.RenderOpen()) d.DrawRectangle(new VisualBrush(item),null,new Rect(0,0,w,h));
        bmp.Render(visual);
        var png=new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bmp));
        using(var stream=File.Open(PathFor(name+".png"),FileMode.CreateNew)) png.Save(stream);
        int[] rgb=new int[1]; bmp.CopyPixels(new Int32Rect(w/2+dx,h/2+dy,1,1),rgb,4,0);
        Console.WriteLine(name+"="+rgb[0].ToString("X8"));
        return rgb[0]&0xffffff;
    }
    void Images(string name) {
        Settle();
        int main=Pixel(bgPreviewImage,name+"-vista-centro");
        int side=Pixel(subPreviewImage,name+"-vista-lateral");
        int mask=0xf0f0f0;
        Check((main&mask)==(name=="B"?0x0000f0:0xf00000) &&
              (side&mask)==(name=="B"?0xf0f000:0x00f000),"colores de ambas vistas "+name);
        Check(Pixel((Grid)outputs[0].Content,name+"-centro")==main &&
              Pixel((Grid)outputs[1].Content,name+"-lateral")==side,"coinciden salidas "+name);
    }
    void TestProfile() {
        if (Path.GetDirectoryName(config)!=Path.GetDirectoryName(typeof(Panel).Assembly.Location) || File.Exists(config))
            throw new InvalidOperationException("Ruta de prueba no aislada.");
        Console.WriteLine(config);
        Save();
        string first=File.ReadAllText(config);
        var data=ReadProfile(config);
        data.Element("fondo").Value="nuevo";
        try { AtomicSave(config,data,delegate { throw new IOException("corte"); }); } catch(IOException) {}
        Check(File.ReadAllText(config)==first,"corte previo al reemplazo");
        AtomicSave(config,data);
        Check(File.ReadAllText(config+".bak")==first && ReadProfile(config).Element("fondo").Value=="nuevo","reemplazo y respaldo");
        File.WriteAllText(config,"<roto");
        try { AtomicSave(config,data); } catch(System.Xml.XmlException) {}
        Check(File.ReadAllText(config)=="<roto" && File.ReadAllText(config+".bak")==first,"XML ilegible protegido");
        var backup=new Panel();
        Check(backup.status.Text.Contains("respaldo") && backup.center.SelectedIndex==0,"lectura de respaldo sin asignar");
        File.Copy(config+".bak",config,true);
        Frame f=new Frame { Width=1920,Height=1080,Aspect=1.5,Scale=80,Binding="monitorA" };
        var profile=new XElement("perfil",f.Xml(),f.Xml(),f.Xml());
        Check(Frame.Read(profile).All(x=>x.Binding=="monitorA"),"destinos persistentes");
        var r=f.Bounds();
        Check(r.X+r.Width/2==960 && r.Y+r.Height/2==540,"centro exacto");
        var video=Frame.Fit(r,4.0/3);
        Check(video.Width<r.Width && video.Height==r.Height,"bandas sin deformación");
    }
    void RunMedia() {
        var a=new[]{PathFor("A.mp4"),PathFor("AS.mp4")};
        var b=new[]{PathFor("B.mp4"),PathFor("BS.mp4")};
        background.Text=a[0]; subtitles.Text=a[1];
        ShowActivated=false; ShowInTaskbar=false; Show(); Prepare(true);
        WaitFor(()=>Ready || clock==null);
        Check(Ready && !running && isBlack,"A abierto "+status.Text);

        var windows=outputs.ToArray();
        string profile=Profile().ToString();
        Jump(1); WaitFor(()=>!pendingSeek); SetBlack(false); Settle();
        var firstClock=clock;
        var pause=clock.CurrentTime;
        Check(Math.Abs(Current-1)<.01,"pausa 1 s");
        Images("A");
        DisplayChanged(null,EventArgs.Empty); Settle();
        Check(firstClock==clock,"evento sin cambio efectivo");
        using(var bad=File.Open(PathFor("bad.mp4"),FileMode.CreateNew)) bad.WriteByte(0);
        SetBlack(true); mute.IsChecked=true;
        BeginAct(new[]{b[0],PathFor("bad.mp4")});
        WaitFor(()=>probe==null && fallback==null);
        Check(isBlack && bg.IsMuted && sub.IsMuted && pause==clock.CurrentTime && firstClock==clock,"rechazo con Negro y silencio");
        mute.IsChecked=false; SetBlack(false);
        foreach(var name in new[]{"missing.mp4","bad.mp4"}) {
            BeginAct(new[]{b[0],PathFor(name)});
            WaitFor(()=>probe==null && fallback==null);
            Check(clock==firstClock && clock.CurrentTime==pause && !isBlack && !running && Ready &&
                outputs.SequenceEqual(windows) && Profile().ToString()==profile && sub.IsMuted && !bg.IsMuted,"rechazo "+name);
        }
        BeginAct(b); limitHandler(null,EventArgs.Empty);
        Check(probe==null && firstClock==clock && pause==clock.CurrentTime,"timeout inducido");
        foreach(var pair in new[]{b,a}) {
            BeginAct(pair);
            WaitFor(()=>probe==null && fallback==null);
            Check(Ready && !running && isBlack && Current==0 && background.Text==pair[0] &&
                subtitles.Text==pair[1] && outputs.SequenceEqual(windows) && Profile().ToString()==profile &&
                sub.IsMuted && !bg.IsMuted && guideOutput==-1,"acto preparado "+pair[0]);
            Settle(); SetBlack(false); Jump(1); WaitFor(()=>!pendingSeek);
            Check(Math.Abs(Current-1)<.01,"pausa acto");
            Images(pair==b?"B":"A2");
            if (pair==b) {
                Check(warned,"advertencia cambio de aspecto");
                Jump(3); WaitFor(()=>!pendingSeek); Settle();
                Check(Pixel((Grid)outputs[1].Content,"corto")==0 && !isBlack,"lateral corto");
            }
        }
        var snap=new Snapshot { Position=clock.CurrentTime.Value,Black=false,Length=duration,SubLength=subtitlesDuration,Count=2 };
        Prepare(true,new[]{b[0],PathFor("bad.mp4")},snap);
        WaitFor(()=>fallback==null);
        Console.WriteLine("pause="+snap.Position+" current="+Current+" black="+isBlack+" ready="+Ready);
        Check(Ready && !isBlack && Math.Abs(Current-1)<.01 && outputs.SequenceEqual(windows),"fallo tras transición y recuperación");
        Images("Recuperado");
        var extra=new Output(sideImage,"Lateral simulado",true);
        outputs.Add(extra);
        frames[2]=new Frame { Width=1280,Height=1024,Scale=70,Aspect=4.0/3,X=35,Y=10 };
        DrawFrames(2); ApplyBlack();
        var root=(Grid)extra.Content;
        root.Measure(new Size(400,320)); root.Arrange(new Rect(0,0,400,320)); root.UpdateLayout();
        Settle();
        Check((Pixel(root,"tercera-guia",11,3)&0xf00000)!=0 && frames[1].Scale==100 && frames[2].Scale==70,"tercer rol con marco independiente");
        DrawFrames(-1); Settle();
        Check((Pixel(root,"tercera-limpia")&0xf0f0f0)==0x00f000,"tercer rol mismo video");
        SetBlack(true);
        root.Measure(new Size(400,320)); root.Arrange(new Rect(0,0,400,320)); root.UpdateLayout();
        Check(Pixel(root,"tercera-negro")==0,"tercer rol Negro");
        outputs.Remove(extra); extra.Close();
        Play(); WaitFor(()=>atEnd,8000);
        Check(!running && isBlack && Current==duration && Pixel((Grid)outputs[0].Content,"final")==0,"final natural de A");
        Jump(0); WaitFor(()=>!pendingSeek);
        committing=true; background.Text=PathFor("retirado.mp4"); committing=false;
        Prepare(true,new[]{b[0],PathFor("bad.mp4")},snap);
        WaitFor(()=>fallback==null);
        Check(!Ready && isBlack && !running && outputs.SequenceEqual(windows) && Pixel((Grid)outputs[0].Content,"fallo")==0,"sin anterior detenido negro");
        topology="cambio inducido";
        DisplayChanged(null,EventArgs.Empty); Settle();
        Check(outputs.Count==0 && isBlack && center.SelectedIndex==0 && side1.SelectedIndex==0,"reasignación tras cambio inducido");
    }
    [STAThread] public static int Main() {
        Environment.SetEnvironmentVariable("ESCENASYNC_CONFIG",PathFor(Guid.NewGuid()+".xml"));
        new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
        var elapsed=Stopwatch.StartNew();
        var p=new Panel();
        try {
            p.TestProfile(); p.RunMedia();
            Console.WriteLine("ES008="+passed); return 0;
        } catch(Exception e) { Console.WriteLine(e); return 1; }
        finally {
            p.Close(); Application.Current.Shutdown();
            using(var self=Process.GetCurrentProcess()) {
                self.Refresh();
                Console.WriteLine("wall_ms="+elapsed.ElapsedMilliseconds+" cpu_ms="+self.TotalProcessorTime.TotalMilliseconds+
                    " peak_working_set_bytes="+self.PeakWorkingSet64+" private_end_bytes="+self.PrivateMemorySize64);
            }
        }
    }
}
