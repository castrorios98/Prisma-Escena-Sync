using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Xml.Linq;

// ES-012: identidad estable de actos. Solo ventanas de ensayo y MP4 sinteticos copiados.
sealed partial class Panel {
    static int passed;
    static string dir = AppDomain.CurrentDomain.BaseDirectory;
    static string PathFor(string name) { return Path.Combine(dir, name); }
    static void Check(bool ok, string text) {
        if (!ok) throw new Exception(text);
        Console.WriteLine("OK " + (++passed) + " " + text);
    }
    partial void ObserveNotice(string message, ref bool handled) { handled = true; }
    void WaitFor(Func<bool> done, int ms = 19000) {
        var watch = Stopwatch.StartNew();
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
        timer.Tick += delegate { if (done() || watch.ElapsedMilliseconds > ms) frame.Continue = false; };
        timer.Start(); Dispatcher.PushFrame(frame); timer.Stop();
        if (!done()) throw new Exception("Tiempo agotado: " + status.Text);
    }
    void Idle() { WaitFor(() => probe == null && fallback == null && !recovering && !pendingSeek && Ready); }
    static string Snap(Act a) { return a.Id + "|" + a.Version + "|" + a.Name + "|" + Path.GetFileName(a.Background) + "|" + Path.GetFileName(a.Subtitles); }
    string All() { return string.Join(";", acts.Select(Snap)); }
    Act New(string name, string bg_, string subs) {
        var a = new Act { Name = name, Background = PathFor(bg_), Subtitles = PathFor(subs) };
        acts.Add(a); return a;
    }
    void Select(Act a) { selectedAct = a; RefreshActList(); }
    void Next(Act a) { Select(a); PrepareNextAct(); Idle(); }
    bool Holds(string bg_, string subs) {
        return Path.GetFileName(background.Text) == bg_ && Path.GetFileName(subtitles.Text) == subs;
    }

    void Run() {
        ShowActivated = false; ShowInTaskbar = false; Show();
        acts.Clear(); currentAct = pendingAct = selectedAct = null;
        var one = New("Uno", "A.mp4", "AS.mp4");
        var two = New("Dos", "B.mp4", "BS.mp4");
        background.Text = one.Background; subtitles.Text = one.Subtitles;
        Prepare(true); Idle();
        Check(currentAct == one && !running && isBlack, "la primera preparacion enlaza el acto de sus archivos");
        var windows = outputs.ToArray();
        string calibration = Profile().ToString();
        string oneBefore = Snap(one);

        // Defecto de ES-011: preparar el siguiente escribia sus rutas sobre el acto anterior.
        Select(one); PrepareNextAct(); Idle();
        Check(currentAct == two && Holds("B.mp4", "BS.mp4"), "preparar siguiente activa el segundo");
        Check(Snap(one) == oneBefore, "el primer acto conserva sus archivos tras la transicion");
        Check(!running && isBlack && outputs.SequenceEqual(windows) && Profile().ToString() == calibration,
            "preparar no reproduce y conserva ventanas y calibracion");

        Next(one);
        Check(currentAct == one && Holds("A.mp4", "AS.mp4") && Snap(one) == oneBefore, "A-B-A vuelve al primero intacto");

        Select(two); MoveSelectedAct(-1); RefreshActList();
        Check(acts[0] == two && currentAct == one && selectedAct == two, "reordenar no cambia actual ni seleccion");
        Check(one.Status == "Preparado" && two.Status == "Pendiente", "estados siguen al acto y no a la posicion");

        DuplicateSelectedAct(); RefreshActList();
        var copy = selectedAct;
        Check(copy != two && copy.Id != two.Id && copy.Background == two.Background && acts.IndexOf(copy) == 1,
            "duplicar crea otra identidad detras del original");
        Select(one); MoveSelectedAct(-1); RefreshActList();
        Check(currentAct == one && acts[1] == one && one.Status == "Preparado" && acts[2].Status == "Siguiente",
            "siguiente se calcula despues del acto actual");
        Next(copy);
        Check(currentAct == copy && currentAct != two, "con dos actos iguales se prepara el elegido");
        UpdateVisualState(); Shot("actos");

        string list = All();
        Select(copy); RemoveSelectedAct();
        Check(All() == list, "no se quita el acto preparado");
        Select(two); RemoveSelectedAct(); RefreshActList();
        Check(!acts.Contains(two) && currentAct == copy && Holds("B.mp4", "BS.mp4") && acts.Count == 2,
            "quitar otro acto no mueve el preparado");

        // Editar el acto preparado conserva la version cargada hasta preparar de nuevo.
        copy.Background = PathFor("A.mp4"); copy.Subtitles = PathFor("AS.mp4"); copy.Version++;
        RefreshActList();
        Check(CurrentIsStale() && copy.Status.Contains("anterior") && Holds("B.mp4", "BS.mp4"),
            "edicion del actual: se declara version anterior");
        Save();
        Check(copy.Version == 2 && Path.GetFileName(copy.Background) == "A.mp4", "guardar no pisa la edicion");
        Next(copy);
        Check(currentAct == copy && Holds("A.mp4", "AS.mp4") && !CurrentIsStale(), "preparar aplica la version nueva");

        // Fallos y cancelacion.
        var bad = New("Roto", "bad.mp4", "BS.mp4");
        File.WriteAllBytes(PathFor("bad.mp4"), new byte[] { 0 });
        list = All(); var held = clock;
        Select(bad); PrepareNextAct(); Idle();
        Check(currentAct == copy && pendingAct == null && All() == list && clock == held && Holds("A.mp4", "AS.mp4"),
            "archivo roto: nada cambia");
        bad.Background = PathFor("falta.mp4"); list = All();
        Select(bad); PrepareNextAct();
        Check(currentAct == copy && pendingAct == null && All() == list, "archivo ausente: nada cambia");
        Select(one); PrepareNextAct();
        Check(probe != null && pendingAct == one, "transicion en curso");
        list = All();
        Select(bad); MoveSelectedAct(-1); RemoveSelectedAct(); DuplicateSelectedAct();
        Check(All() == list && pendingAct == one, "lista bloqueada durante la transicion");
        Reject("cancelado por prueba"); Idle();
        Check(currentAct == copy && pendingAct == null && All() == list, "cancelacion: el actual no cambia");

        SetBlack(false); Play();
        Select(one); PrepareNextAct();
        Check(pendingAct == null && currentAct == copy && All() == list, "reproduciendo no se prepara otro acto");
        Pause(); SetBlack(true);
        Check(!running && isBlack && Profile().ToString() == calibration, "pausa y Negro se conservan");

        // Persistencia: identidad, orden, version y acto actual.
        Select(one); Save(); list = All(); string current = currentAct.Id;
        // Negro prioritario y perdida de una pantalla.
        SetBlack(true); DrawFrames(-1);
        Check(isBlack && outputs.All(o => ((System.Windows.Controls.Grid)o.Content).Children[1].Visibility == Visibility.Visible),
            "redibujar no quita el Negro");
        var reopened = new Panel();
        Check(reopened.All() == list && reopened.currentAct.Id == current, "reabrir conserva identidades y acto actual");
        reopened.currentAct.Background = PathFor("B.mp4");
        string editedList = reopened.All();
        reopened.EnsureActs(); reopened.BindCurrent();
        Check(reopened.All() == editedList, "tras reabrir, preparar no pisa una edicion guardada");

        // Perfil de ES-011: actos sin identidad.
        var x = XElement.Load(config);
        x.Element("actos").Attributes().Remove();
        foreach (var e in x.Element("actos").Elements("acto")) { e.Attribute("id").Remove(); e.Attribute("version").Remove(); }
        x.Save(config);
        var old = new Panel();
        Check(old.acts.Count == acts.Count && old.acts.Select(a => a.Id).Distinct().Count() == old.acts.Count &&
            old.currentAct == null, "perfil ES-011 se lee con identidades nuevas");

        topology = "cambio inducido";
        DisplayChanged(null, EventArgs.Empty);
        WaitFor(() => outputs.Count == 0);
        Check(isBlack && !running && center.SelectedIndex == 0 && side1.SelectedIndex == 0 && All() == list,
            "desconexion: Negro, salidas sin asignar y actos intactos");
    }

    // Dibuja la seccion de actos en memoria (no captura el escritorio).
    void Shot(string name) {
        UpdateLayout();
        FrameworkElement item = actListBox;
        for (int i = 0; i < 2 && item.Parent is FrameworkElement; i++) item = (FrameworkElement)item.Parent;
        item.BringIntoView(); UpdateLayout();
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
        var last = duplicateActBtn.TransformToAncestor((Visual)duplicateActBtn.Parent).Transform(new Point(duplicateActBtn.ActualWidth, 0));
        Check(last.X <= ((FrameworkElement)duplicateActBtn.Parent).ActualWidth + 0.5 && duplicateActBtn.ActualWidth + duplicateActBtn.Margin.Left >= duplicateActBtn.DesiredSize.Width - 1,
            "los botones de la lista caben (" + name + ")");
    }

    // Geometria en pixeles, sin pantallas fisicas.
    static void PixelGeometry() {
        var left = new System.Drawing.Rectangle(-2560, -180, 2560, 1440);
        Check(OutputGeometry.Fit(left) == left && OutputGeometry.AtScreen(OutputGeometry.Fit(left), left),
            "monitor con coordenadas negativas: rectangulo completo");
        Check(!OutputGeometry.AtScreen(new System.Drawing.Rectangle(-2560, -180, 2048, 1152), left),
            "un rectangulo escalado por DPI no cuenta como encajado");
        foreach (var size in new[] { new[] { 1024, 768 }, new[] { 1920, 1080 }, new[] { 3840, 2160 } })
            foreach (double aspect in new[] { 4.0 / 3, 16.0 / 9 }) {
                var f = new Frame { Width = size[0], Height = size[1], Scale = 100, Aspect = aspect };
                var r = f.Bounds();
                Check(Math.Abs(r.Width / r.Height - aspect) < 1e-9 && r.X >= -1e-9 && r.Y >= -1e-9 &&
                    r.Right <= size[0] + 1e-9 && r.Bottom <= size[1] + 1e-9,
                    "sin distorsion " + size[0] + "x" + size[1] + " video " + aspect.ToString("0.00"));
            }
        var g = new Frame { Width = 1920, Height = 1080, Scale = 50, Aspect = 16.0 / 9, X = 192, Y = -108 };
        g.ResizeTo(1280, 720);
        Check(Math.Abs(g.X - 128) < 1e-9 && Math.Abs(g.Y + 72) < 1e-9, "calibracion proporcional al cambiar resolucion");
    }
    [STAThread] public static int Main() {
        Environment.SetEnvironmentVariable("ESCENASYNC_CONFIG", PathFor(Guid.NewGuid() + ".xml"));
        new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var p = new Panel();
        try { PixelGeometry(); p.Run(); Console.WriteLine("ES012=" + passed); return 0; }
        catch (Exception e) { Console.WriteLine(e); return 1; }
        finally { p.Close(); Application.Current.Shutdown(); }
    }
}
