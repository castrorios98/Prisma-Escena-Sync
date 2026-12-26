using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

// ES-013: recorrido completo de una función en ventanas de ensayo, con calibración propia.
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
    int dialogs;
    partial void InspectDialog(Window dialog, ref bool handled) {
        handled = true;
        var pane = (StackPanel)dialog.Content;
        dialog.Content = null;
        var root = new Border { Background = Theme.Canvas, Width = 490, Child = pane };
        root.Measure(new Size(490, double.PositiveInfinity));
        root.Arrange(new Rect(root.DesiredSize));
        Png(root, "calibrar-dialogo-" + (++dialogs));
        root.Child = null;
        dialog.Content = pane;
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
    void Next(Act a) { selectedAct = a; RefreshActList(); PrepareNextAct(); Idle(); }
    bool Holds(Act a) { return background.Text == a.Background && subtitles.Text == a.Subtitles; }

    void Run() {
        ShowActivated = false; ShowInTaskbar = false; Show();
        acts.Clear(); currentAct = pendingAct = selectedAct = null;
        var one = New("Acto primero", "A.mp4", "AS.mp4");
        var two = New("Acto segundo", "B.mp4", "BS.mp4");
        background.Text = one.Background; subtitles.Text = one.Subtitles;
        Prepare(true); Idle();
        frames[0].Scale = 82; frames[0].X = 11; frames[0].Y = -5;
        frames[1].Scale = 74; frames[1].X = -9; frames[1].Y = 7;
        DrawFrames(-1);
        string calibration = Profile().ToString();
        var windows = outputs.ToArray();
        SetBlack(false); Jump(1.5); WaitFor(() => !pendingSeek); Settle();
        Png((FrameworkElement)outputs[0].Content, "salida-centro-limpia");
        Png((FrameworkElement)outputs[1].Content, "salida-lateral-limpia");
        DrawFrames(0); Settle(); Png((FrameworkElement)outputs[0].Content, "calibracion-escuadra-y-cruz");
        DrawFrames(-1);
        SetBlack(true); Png((FrameworkElement)outputs[0].Content, "salida-negro"); SetBlack(false);
        Calibrate();
        Check(Profile().ToString() == calibration, "cerrar Calibrar sin aplicar conserva el ajuste");
        int rebuilt = 0;
        System.Collections.Specialized.NotifyCollectionChangedEventHandler count = delegate { rebuilt++; };
        ((System.Collections.Specialized.INotifyCollectionChanged)actListBox.Items).CollectionChanged += count;
        UpdateVisualState(); rebuilt = 0;
        Play(); Settle(); Settle(); Settle();
        int whilePlaying = rebuilt;
        Pause(); Jump(1.5); WaitFor(() => !pendingSeek); Settle();
        ((System.Collections.Specialized.INotifyCollectionChanged)actListBox.Items).CollectionChanged -= count;
        Console.WriteLine("cambios de la lista reproduciendo=" + whilePlaying);
        Check(whilePlaying <= 3 && currentAct.Status == "Preparado", "reproducir no reconstruye la lista en cada tic");
        Png((FrameworkElement)Content, "panel-operacion");

        // Archivo ausente y corrupto con el anterior en pausa a 1,5 s.
        File.WriteAllBytes(PathFor("roto.mp4"), new byte[] { 0, 1, 2 });
        var broken = New("Acto roto", "roto.mp4", "BS.mp4");
        var missing = New("Acto ausente", "B.mp4", "no-existe.mp4");
        string list = All(); var held = clock.CurrentTime;
        foreach (var bad in new[] { broken, missing }) {
            selectedAct = bad; PrepareNextAct(); Idle();
            Check(currentAct == one && Holds(one) && All() == list && !running && clock.CurrentTime == held &&
                Profile().ToString() == calibration && outputs.SequenceEqual(windows), bad.Name + ": se mantiene el anterior en su posicion");
        }
        selectedAct = broken; RemoveSelectedAct(); selectedAct = missing; RemoveSelectedAct();

        Next(two);
        Check(currentAct == two && Holds(two) && !running && isBlack && Profile().ToString() == calibration, "A a B conserva la calibracion");
        Next(one);
        Check(currentAct == one && Holds(one) && one.Background == PathFor("A.mp4") && two.Background == PathFor("B.mp4") &&
            Profile().ToString() == calibration && outputs.SequenceEqual(windows), "A-B-A: rutas y ajustes exactos");
        UpdateVisualState(); SwitchToPreparation(); Png((FrameworkElement)Content, "panel-preparacion-actos");

        Save(); list = All(); string current = currentAct.Id;
        var reopened = new Panel();
        Check(reopened.All() == list && reopened.currentAct.Id == current && reopened.Profile().ToString() == calibration &&
            reopened.background.Text == one.Background, "cerrar y reabrir conserva actos, archivos y calibracion");

        // Un par nuevo nunca pisa un acto: ni con «Reemplazar videos» ni cambiando los campos.
        string oneLine = one.Background + one.Subtitles, twoLine = two.Background + two.Subtitles;
        BeginAct(new[] { PathFor("A.mp4"), PathFor("BS.mp4") }); Idle();
        Check(acts.Count == 3 && currentAct != one && currentAct != two && one.Background + one.Subtitles == oneLine &&
            two.Background + two.Subtitles == twoLine && acts.IndexOf(currentAct) == acts.IndexOf(one) + 1,
            "Reemplazar videos crea otro acto y conserva el original");
        var third = currentAct;
        background.Text = PathFor("B.mp4"); subtitles.Text = PathFor("AS.mp4");
        Prepare(true); Idle();
        Check(acts.Count == 4 && third.Background == PathFor("A.mp4") && third.Subtitles == PathFor("BS.mp4") &&
            one.Background + one.Subtitles == oneLine, "cambiar los archivos y preparar crea otro acto");
        background.Text = one.Background; subtitles.Text = one.Subtitles;
        Prepare(true); Idle();
        Check(acts.Count == 4 && currentAct == one, "volver a un par conocido elige su acto sin duplicar");
        // Los subtítulos tienen reloj propio y alcanzan al fondo sin saltar.
        Check(FollowRatio(0.005, 1) == 1 && FollowRatio(0.020, 1) < 1 && FollowRatio(-0.020, 1) > 1 &&
            FollowRatio(0.005, 0.996) < 1 && FollowRatio(0.001, 0.996) == 1 && FollowRatio(2, 1) == 1,
            "corrige solo desfases reales y con margen");
        Jump(0.2); WaitFor(() => !pendingSeek); Settle();
        follow.Controller.SeekAlignedToLastTick(TimeSpan.FromSeconds(0.28), System.Windows.Media.Animation.TimeSeekOrigin.BeginTime);
        Settle();
        double before = (sub.Position - bg.Position).TotalMilliseconds;
        Play(); SetBlack(true);
        var run = Stopwatch.StartNew(); bool corrected = false;
        WaitFor(() => { corrected |= followRatio < 1; return corrected && followRatio == 1 || run.ElapsedMilliseconds > 2500; }, 30000);
        double after = (sub.Position - bg.Position).TotalMilliseconds;
        Console.WriteLine("desfase inducido ms antes=" + before.ToString("0.0") + " despues=" + after.ToString("0.0") + " corrigio=" + corrected);
        Pause();
        Check(before > 50 && corrected && after < before - 8 && followRatio == 1, "un desfase inducido se va cerrando");
        SetBlack(true);
        Check(isBlack && !running, "termina en Negro y pausa");
    }

    [STAThread] public static int Main() {
        Environment.SetEnvironmentVariable("ESCENASYNC_CONFIG", PathFor(Guid.NewGuid() + ".xml"));
        new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var p = new Panel();
        try { p.Run(); Console.WriteLine("ES013=" + passed); return 0; }
        catch (Exception e) { Console.WriteLine(e); return 1; }
        finally { p.Close(); Application.Current.Shutdown(); }
    }
}
