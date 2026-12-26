using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

// ES-014: selección real, verificación de los dos relojes y persistencia.
sealed partial class Panel {
    static int passed;
    static string dir = AppDomain.CurrentDomain.BaseDirectory;
    static string PathFor(string name) { return Path.Combine(dir, name); }
    static void Check(bool ok, string text) {
        if (!ok) throw new Exception(text);
        Console.WriteLine("OK " + (++passed) + " " + text);
    }
    partial void ObserveNotice(string message, ref bool handled) { handled = true; }
    static void Png(FrameworkElement item, string name) {
        item.UpdateLayout();
        int w = (int)Math.Ceiling(item.ActualWidth), h = (int)Math.Ceiling(item.ActualHeight);
        var visual = new DrawingVisual();
        using (var d = visual.RenderOpen()) {
            d.DrawRectangle(Theme.Canvas, null, new Rect(0, 0, w, h));
            d.DrawRectangle(new VisualBrush(item), null, new Rect(0, 0, w, h));
        }
        var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(visual);
        var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bmp));
        using (var stream = File.Create(PathFor(name + ".png"))) png.Save(stream);
    }
    void WaitFor(Func<bool> done, int ms = 19000) {
        var watch = Stopwatch.StartNew();
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
        timer.Tick += delegate { if (done() || watch.ElapsedMilliseconds > ms) frame.Continue = false; };
        timer.Start(); Dispatcher.PushFrame(frame); timer.Stop();
        if (!done()) throw new Exception("Tiempo agotado: " + status.Text);
    }
    void Settle() { var w = Stopwatch.StartNew(); WaitFor(() => w.ElapsedMilliseconds >= 400); }
    void Idle() { WaitFor(() => probe == null && fallback == null && !recovering && !pendingSeek && Ready); }
    string All() { return string.Join(";", acts.Select(a => a.Id + "|" + a.Version + "|" + a.Name + "|" + a.Background + "|" + a.Subtitles)); }
    Act New(string name, string bg_, string subs) {
        var a = new Act { Name = name, Background = PathFor(bg_), Subtitles = PathFor(subs) };
        acts.Add(a); return a;
    }
    bool Holds(Act a) { return background.Text == a.Background && subtitles.Text == a.Subtitles; }

    void Run() {
        ShowActivated = false; ShowInTaskbar = false; Show();
        acts.Clear(); currentAct = pendingAct = selectedAct = null;
        var one = New("Acto primero", "A.mp4", "AS.mp4");
        var two = New("Acto segundo", "B.mp4", "BS.mp4");
        background.Text = one.Background; subtitles.Text = one.Subtitles;
        Prepare(true); Idle();
        frames[0].Scale=82; frames[0].X=11; frames[1].Scale=74; frames[1].Y=-4; DrawFrames(-1);
        var profile=Profile().ToString(); var windows=outputs.ToArray();
        string original=All();
        SwitchToPreparation(); RefreshActList(); actListBox.SelectedItem=two;
        Check(bgName.Text=="B.mp4" && subName.Text=="BS.mp4" && Holds(two) && currentAct==one && !running, "selección B con A preparado");
        Settle(); Png((FrameworkElement)Content,"seleccion-B");
        Png(actListBox,"lista");
        StartChecked(two);
        Check(sub.IsMuted && !isBlack && !bg.IsMuted,"audio de fondo y salida visible");
        SwitchToPreparation(); actListBox.SelectedItem=one; Settle();
        Check(running && currentAct==two && Holds(one) && Pair(two), "navegar no cambia el acto en vivo");
        Png(actListBox,"lista-en-vivo");
        Pause(); SetBlack(true); StartChecked(one); Pause();
        Check(original==All(), "A B A sin sobrescritura ni reordenamiento");
        SwitchToPreparation(); actListBox.SelectedItem=two; MoveSelectedAct(-1); RefreshActList();
        Check(acts[0]==two && Holds(two),"identidad tras reordenar");
        StartChecked(two); Pause(); SetBlack(true);
        var bad=New("Incompleto","A.mp4","ausente.mp4");
        var corrupt=New("Corrupto","roto.mp4","BS.mp4");
        File.WriteAllBytes(corrupt.Background,new byte[] {1,2,3});
        SwitchToPreparation(); RefreshActList();
        foreach (var item in new[]{ bad, corrupt }) {
            actListBox.SelectedItem=item; Play(); Idle(); Settle();
            Console.WriteLine(status.Text);
            Check(!running && isBlack && currentAct==two && Pair(two) && autoStart==null &&
                Holds(item) && status.Text.Length>0, "bloqueado: "+item.Name);
        }
        actListBox.SelectedItem=one;
        Check(outputs.SequenceEqual(windows) && profile==Profile().ToString(),"salidas y calibración intactas");
        Save(); var saved=All();
        Reset("fin");
        var restored=new Panel();
        try {
            restored.ShowActivated=false; restored.Show();
            Check(restored.All()==saved && restored.Holds(restored.acts[1]) &&
                restored.targetAct==restored.acts[1] && restored.Profile().ToString()==profile,
                "reinicio conserva orden, selección distinta del preparado y perfil");
            restored.Prepare(true); restored.Idle(); restored.StartChecked(restored.acts[1]); restored.Pause();
            restored.background.Text=two.Background; restored.subtitles.Text=two.Subtitles;
            restored.Prepare(true); restored.Idle(); restored.StartChecked(restored.acts[0]); restored.Pause();
            Check(restored.targetAct==null && restored.All()==saved, "modo directo conserva lista");
        } finally { restored.Close(); }
    }
    bool Pair(Act a) {
        return bg.Clock.Timeline.Source==new Uri(a.Background) && sub.Clock.Timeline.Source==new Uri(a.Subtitles);
    }
    void StartChecked(Act a) {
        SwitchToOperation();
        play.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Idle(); Settle();
        Console.WriteLine("running="+running+" clocks="+bg.Clock.Timeline.Source+" | "+sub.Clock.Timeline.Source);
        Check(running && currentAct==a && Holds(a) && Pair(a), "reproduciendo "+a.Name);
        Png((FrameworkElement)outputs[0].Content, a.Name+"-fondo");
        Png((FrameworkElement)outputs[1].Content, a.Name+"-sub");
    }
    [STAThread] public static int Main() {
        Environment.SetEnvironmentVariable("ESCENASYNC_CONFIG", PathFor(Guid.NewGuid() + ".xml"));
        new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var p = new Panel();
        try { p.Run(); Console.WriteLine("ES014=" + passed); return 0; }
        catch (Exception e) { Console.WriteLine(e); return 1; }
        finally { p.Close(); Application.Current.Shutdown(); }
    }
}

