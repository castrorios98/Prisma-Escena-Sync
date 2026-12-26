using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using System.Xml.Linq;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;

static class Program {
    [STAThread] static void Main() {
        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        app.Run(new Panel());
    }
}

static class OutputGeometry {
    public const int MinWidth = 160, MinHeight = 90, Edge = 8;
    public static Drawing.Rectangle Fit(Drawing.Rectangle screen) {
        return new Drawing.Rectangle(screen.X, screen.Y, screen.Width, screen.Height);
    }
    public static bool CanAdjust(bool preparation, bool live, bool editorOpen, bool failed) {
        return preparation && !live && !editorOpen && !failed;
    }
    public static int Hit(double width, double height, double x, double y) {
        if (width <= 0 || height <= 0) return 0;
        int dir = 0;
        if (x <= Edge) dir |= 1; else if (x >= width - Edge) dir |= 2;
        if (y <= Edge) dir |= 4; else if (y >= height - Edge) dir |= 8;
        return dir;
    }
    public static Drawing.Rectangle Resize(Drawing.Rectangle start, int dx, int dy, int dir) {
        int left = start.Left, top = start.Top, right = start.Right, bottom = start.Bottom;
        if ((dir & 1) != 0) left = Math.Min(start.Right - MinWidth, start.Left + dx);
        if ((dir & 2) != 0) right = Math.Max(start.Left + MinWidth, start.Right + dx);
        if ((dir & 4) != 0) top = Math.Min(start.Bottom - MinHeight, start.Top + dy);
        if ((dir & 8) != 0) bottom = Math.Max(start.Top + MinHeight, start.Bottom + dy);
        return new Drawing.Rectangle(left, top, right - left, bottom - top);
    }
    public static bool AtScreen(Drawing.Rectangle bounds, Drawing.Rectangle screen) {
        return bounds.X == screen.X && bounds.Y == screen.Y &&
            bounds.Width == screen.Width && bounds.Height == screen.Height;
    }
}

sealed class Output : Window {
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y,
        int width, int height, uint flags);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out WindowRect rect);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out CursorPoint point);
    [StructLayout(LayoutKind.Sequential)] struct WindowRect { public int left, top, right, bottom; }
    [StructLayout(LayoutKind.Sequential)] struct CursorPoint { public int X, Y; }
    readonly Image picture = new Image { Stretch = Stretch.Uniform };
    readonly Border black = new Border { Background = Brushes.Black };
    bool adjustable, resizing;
    int resizeDir, resizeX, resizeY;
    Drawing.Rectangle resizeStart;
    public bool Adjustable { get { return adjustable; } }
    public event EventHandler BoundsChanged;
    public Output(ImageSource image, string title, bool preview) {
        Title = title;
        Background = Brushes.Black;
        ShowActivated = false;
        ShowInTaskbar = preview;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        Width = 480; Height = 300;
        picture.Source = image;
        var content = new Grid();
        content.Children.Add(picture);
        content.Children.Add(black);
        Content = content;
        AutomationProperties.SetName(this, title);
        string suffix = title == "Fondos" ? "Fondos" : title == "Subtítulos" ? "Subtitulos" :
            title == "Centro" ? "Centro" : "Lateral";
        string prefix = preview ? "SalidaEnsayo" : "SalidaFisica";
        AutomationProperties.SetAutomationId(this, prefix + suffix);
        AutomationProperties.SetAutomationId(picture, prefix + suffix + "Imagen");
        PreviewMouseLeftButtonDown += OnMouseDown;
        PreviewMouseMove += OnMouseMove;
        PreviewMouseLeftButtonUp += OnMouseUp;
        LostMouseCapture += delegate { if (resizing) { resizing = false; RaiseBoundsChanged(); } };
        SetBlack(true);
    }
    public void Display(ImageSource source) { picture.Source = source; }
    public void SetBlack(bool on) {
        black.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
    }
    public void SetAdjustable(bool on) {
        if (adjustable == on) return;
        adjustable = on;
        if (!on) {
            bool wasResizing = resizing;
            resizing = false;
            if (IsMouseCaptured) ReleaseMouseCapture();
            Cursor = Cursors.Arrow;
            if (wasResizing) RaiseBoundsChanged();
        }
    }
    void OnMouseDown(object sender, MouseButtonEventArgs e) {
        if (!adjustable || e.ChangedButton != MouseButton.Left) return;
        var p = e.GetPosition(this);
        int dir = OutputGeometry.Hit(ActualWidth, ActualHeight, p.X, p.Y);
        if (dir != 0) {
            IntPtr h = new WindowInteropHelper(this).Handle;
            WindowRect r; CursorPoint c;
            if (h == IntPtr.Zero || !GetWindowRect(h, out r) || !GetCursorPos(out c)) return;
            resizing = true; resizeDir = dir; resizeX = c.X; resizeY = c.Y;
            resizeStart = new Drawing.Rectangle(r.left, r.top, r.right - r.left, r.bottom - r.top);
            CaptureMouse();
        } else {
            try { DragMove(); } catch (InvalidOperationException) { }
            RaiseBoundsChanged();
        }
        e.Handled = true;
    }
    void OnMouseMove(object sender, MouseEventArgs e) {
        if (!adjustable) { if (Cursor != Cursors.Arrow) Cursor = Cursors.Arrow; return; }
        if (resizing) {
            if (e.LeftButton != MouseButtonState.Pressed) { EndResize(); return; }
            CursorPoint c;
            if (!GetCursorPos(out c)) return;
            Drawing.Rectangle next = OutputGeometry.Resize(resizeStart, c.X - resizeX, c.Y - resizeY, resizeDir);
            MoveTo(next);
            e.Handled = true;
            return;
        }
        var p = e.GetPosition(this);
        int dir = OutputGeometry.Hit(ActualWidth, ActualHeight, p.X, p.Y);
        Cursor = dir == 0 ? Cursors.SizeAll : CursorFor(dir);
    }
    void OnMouseUp(object sender, MouseButtonEventArgs e) {
        if (!resizing) return;
        EndResize();
        e.Handled = true;
    }
    void EndResize() {
        if (!resizing) return;
        resizing = false;
        if (IsMouseCaptured) ReleaseMouseCapture();
        RaiseBoundsChanged();
    }
    static Cursor CursorFor(int dir) {
        bool l = (dir & 1) != 0, r = (dir & 2) != 0, t = (dir & 4) != 0, b = (dir & 8) != 0;
        if ((l && t) || (r && b)) return Cursors.SizeNWSE;
        if ((r && t) || (l && b)) return Cursors.SizeNESW;
        if (l || r) return Cursors.SizeWE;
        if (t || b) return Cursors.SizeNS;
        return Cursors.SizeAll;
    }
    void MoveTo(Drawing.Rectangle r) {
        IntPtr h = new WindowInteropHelper(this).Handle;
        if (h == IntPtr.Zero) return;
        SetWindowPos(h, IntPtr.Zero, r.X, r.Y, r.Width, r.Height, 0x0004 | 0x0010);
    }
    void RaiseBoundsChanged() {
        var handler = BoundsChanged;
        if (handler != null) handler(this, EventArgs.Empty);
    }
    public Drawing.Rectangle BoundsPx() {
        IntPtr h = new WindowInteropHelper(this).Handle;
        WindowRect r;
        if (h != IntPtr.Zero && GetWindowRect(h, out r) && r.right > r.left && r.bottom > r.top)
            return new Drawing.Rectangle(r.left, r.top, r.right - r.left, r.bottom - r.top);
        double l = double.IsNaN(Left) ? 0 : Left, t = double.IsNaN(Top) ? 0 : Top;
        double w = ActualWidth > 0 ? ActualWidth : (double.IsNaN(Width) ? 0 : Width);
        double hgt = ActualHeight > 0 ? ActualHeight : (double.IsNaN(Height) ? 0 : Height);
        return new Drawing.Rectangle((int)Math.Round(l), (int)Math.Round(t),
            (int)Math.Round(w), (int)Math.Round(hgt));
    }
    public void Place(Forms.Screen s) {
        if (s == null) throw new ArgumentNullException("s");
        resizing = false;
        if (IsMouseCaptured) ReleaseMouseCapture();
        var b = OutputGeometry.Fit(s.Bounds);
        if (!SetWindowPos(new WindowInteropHelper(this).Handle, new IntPtr(-1),
                b.X, b.Y, b.Width, b.Height, 0x0010))
            throw new InvalidOperationException("No se pudo abrir la pantalla " + s.DeviceName + ".");
        RaiseBoundsChanged();
    }
}
sealed partial class Panel : Window {
    readonly TextBox background = new TextBox(), subtitles = new TextBox();
    readonly ComboBox center = new ComboBox(), side1 = new ComboBox(), side2 = new ComboBox();
    readonly CheckBox mute = new CheckBox { Content = "Silenciar audio del fondo" };
    readonly Slider seek = new Slider { Minimum = 0, Maximum = 1, IsMoveToPointEnabled = true };
    readonly TextBlock status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 16, 0, 0) };
    readonly TextBlock position = new TextBlock();
    readonly DispatcherTimer ticker = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
    Button play, pause, black, back, forward, restart;
    readonly List<Output> outputs = new List<Output>();
    Forms.Screen[] screens;
    ClockGroup clock;                   // fondo y audio: manda
    ClockGroup follow;                  // subtítulos: reloj propio para poder alcanzar al fondo
    double followRatio = 1;
    MediaPlayer bg, sub;
    VideoDrawing bgDrawing, subDrawing;
    DrawingImage mainImage, sideImage;
    double subtitlesDuration;
    bool bgReady, subReady, running, dragging, internalSeek, isBlack, atEnd, pendingSeek, closing;
    double duration, stablePosition, desiredPosition;
    DateTime loadDeadline, seekDeadline;
    int generation;
    string topology;
    string preparedTopology;
    readonly string config;
    sealed class TestFileId {
        public uint Volume, High, Low;
        public bool SameFile(TestFileId other) {
            return other != null && Volume == other.Volume && High == other.High && Low == other.Low;
        }
    }
    sealed class TestFileIdentity {
        public TestFileId Id;
        public long Length;
        public uint Links;
        public string Hash;
        public bool SameFile(TestFileId id) { return Id != null && Id.SameFile(id); }
        public bool SameOwned(TestFileIdentity other) {
            return other != null && Links == 1 && other.Links == 1 && SameFile(other.Id);
        }
    }
    sealed class OwnedConfig {
        public TestFileIdentity Main, Backup;
    }
    static readonly Dictionary<string, OwnedConfig> ownedConfigs = new Dictionary<string, OwnedConfig>(StringComparer.OrdinalIgnoreCase);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle handle, out ByHandleFileInformation info);
    [StructLayout(LayoutKind.Sequential)]
    struct ByHandleFileInformation {
        public uint FileAttributes;
        public uint CreationLow, CreationHigh, AccessLow, AccessHigh, WriteLow, WriteHigh;
        public uint VolumeSerialNumber, FileSizeHigh, FileSizeLow, NumberOfLinks, FileIndexHigh, FileIndexLow;
    }
    static TestFileIdentity ReadIdentity(string path) {
        if (!File.Exists(path)) return null;
        FileAttributes attrs = File.GetAttributes(path);
        if ((attrs & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
            throw new InvalidOperationException("Archivo de configuración de ensayo no verificable.");
        try {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)) {
                ByHandleFileInformation info;
                if (!GetFileInformationByHandle(stream.SafeFileHandle, out info))
                    throw new IOException("No se pudo leer la identidad del archivo.");
                string hash;
                using (var sha = System.Security.Cryptography.SHA256.Create())
                    hash = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
                return new TestFileIdentity {
                    Id = new TestFileId { Volume = info.VolumeSerialNumber, High = info.FileIndexHigh, Low = info.FileIndexLow },
                    Length = ((long)info.FileSizeHigh << 32) | info.FileSizeLow,
                    Links = info.NumberOfLinks, Hash = hash };
            }
        } catch (IOException) { throw new InvalidOperationException("Archivo de configuración de ensayo no verificable."); }
        catch (UnauthorizedAccessException) { throw new InvalidOperationException("Archivo de configuración de ensayo no verificable."); }
    }
    static string ConfigIdentityToken(string full) {
        TestFileIdentity id = ReadIdentity(full);
        if (id == null || id.Links != 1) return null;
        return id.Id.Volume.ToString("x8", CultureInfo.InvariantCulture) + ":" +
            id.Id.High.ToString("x8", CultureInfo.InvariantCulture) +
            id.Id.Low.ToString("x8", CultureInfo.InvariantCulture) + ":" +
            id.Length.ToString(CultureInfo.InvariantCulture) + ":" + id.Hash;
    }
    static bool HarnessInitialMatches(string full) {
        string token = Environment.GetEnvironmentVariable("ESCENASYNC_CONFIG_ID");
        if (string.IsNullOrEmpty(token)) return false;
        string actual = ConfigIdentityToken(full);
        return actual != null && string.Equals(token, actual, StringComparison.OrdinalIgnoreCase);
    }
    static bool IsTestMode() {
        var entry = Assembly.GetEntryAssembly();
        var point = entry == null ? null : entry.EntryPoint;
        if (point != null && point.DeclaringType == typeof(Panel)) return true;
        return Environment.GetEnvironmentVariable("ESCENASYNC_TEST") == "1";
    }
    static bool StrictTestMode() {
        var entry = Assembly.GetEntryAssembly();
        var point = entry == null ? null : entry.EntryPoint;
        return point != null && point.DeclaringType == typeof(Panel);
    }
    static string DefaultConfigPath() {
        return Path.GetFullPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "EscenaSync", "montaje.xml"));
    }
    static string TestRoot() {
        return Path.GetFullPath(AppDomain.CurrentDomain.BaseDirectory)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }
    static bool ProtectedProfile(string full) {
        string def = DefaultConfigPath(), dir = Path.GetDirectoryName(def) + Path.DirectorySeparatorChar;
        return string.Equals(full, def, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(full, def + ".bak", StringComparison.OrdinalIgnoreCase) ||
            full.StartsWith(dir, StringComparison.OrdinalIgnoreCase);
    }
    static bool HasReparse(string full) {
        string current = Path.GetPathRoot(full);
        foreach (string part in full.Substring(current.Length).Split(
            new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries)) {
            current = Path.Combine(current, part);
            if (!File.Exists(current) && !Directory.Exists(current)) break;
            try {
                if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) return true;
            } catch (IOException) { return true; } catch (UnauthorizedAccessException) { return true; }
        }
        return false;
    }
    static readonly string[] reservedDeviceNames = {
        "CON","PRN","AUX","NUL","COM1","COM2","COM3","COM4","COM5","COM6","COM7","COM8","COM9",
        "LPT1","LPT2","LPT3","LPT4","LPT5","LPT6","LPT7","LPT8","LPT9" };
    static void ValidateTestComponent(string part) {
        if (part.Length == 0 || part == "." || part == ".." || part.EndsWith(".") || part.EndsWith(" ") ||
            part.IndexOf('/') >= 0 || part.IndexOf('\\') >= 0 ||
            part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new InvalidOperationException("Nombre de configuración de ensayo no permitido.");
        int dot = part.IndexOf('.');
        string stem = dot >= 0 ? part.Substring(0, dot) : part;
        if (reservedDeviceNames.Any(n => string.Equals(n, stem, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Nombre de configuración de ensayo ambiguo.");
    }
    static string ValidateTestConfig(string input, bool forWrite) {
        if (string.IsNullOrWhiteSpace(input))
            throw new InvalidOperationException("Configuración de ensayo ausente. Defina ESCENASYNC_CONFIG antes de crear el panel.");
        string raw = input;
        if (raw != raw.Trim() || raw.Length < 4 || !char.IsLetter(raw[0]) || raw[1] != ':' || raw[2] != '\\' ||
            raw.IndexOfAny(new[] { '/', '\r', '\n', '\0' }) >= 0 || raw.IndexOf(':', 2) >= 0)
            throw new InvalidOperationException("Ruta de configuración de ensayo inválida.");
        string[] parts = raw.Substring(3).Split('\\');
        if (parts.Length == 0)
            throw new InvalidOperationException("Ruta de configuración de ensayo inválida.");
        foreach (string part in parts) ValidateTestComponent(part);
        if (parts[parts.Length - 1].EndsWith(".bak", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Nombre de configuración de ensayo ambiguo.");
        string full = Path.GetFullPath(raw);
        if (!string.Equals(full, raw, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Ruta de configuración de ensayo no canónica.");
        string drive = Path.GetPathRoot(full);
        if (string.IsNullOrEmpty(drive) || !Path.IsPathRooted(full) || full.IndexOf(':', drive.Length) >= 0)
            throw new InvalidOperationException("Ruta de configuración de ensayo inválida.");
        if (new DriveInfo(drive).DriveType != DriveType.Fixed)
            throw new InvalidOperationException("La configuración de ensayo debe estar en una unidad local.");
        string backup = full + ".bak";
        if (ProtectedProfile(full) || ProtectedProfile(backup))
            throw new InvalidOperationException("La configuración de ensayo no puede apuntar al perfil normal.");
        string root = TestRoot();
        if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("La configuración de ensayo está fuera de la raíz de ensayo.");
        if (HasReparse(full) || HasReparse(backup))
            throw new InvalidOperationException("Enlace o punto de reanálisis en la ruta de ensayo.");
        if (Directory.Exists(full) || Directory.Exists(backup))
            throw new InvalidOperationException("La ruta de configuración de ensayo es un directorio.");
        TestFileIdentity mainId = ReadIdentity(full);
        TestFileIdentity backupId = ReadIdentity(backup);
        OwnedConfig owned;
        ownedConfigs.TryGetValue(full, out owned);
        bool ownedMain = owned != null && owned.Main != null && mainId != null && mainId.SameFile(owned.Main.Id);
        bool ownedBackup = owned != null && owned.Backup != null && backupId != null && backupId.SameFile(owned.Backup.Id);
        if (!forWrite) {
            if (StrictTestMode()) {
                if (mainId != null && !ownedMain)
                    throw new InvalidOperationException("La ruta de configuración de ensayo ya existe.");
                if (backupId != null && !ownedBackup)
                    throw new InvalidOperationException("El respaldo de configuración de ensayo ya existe.");
            } else {
                if (backupId != null && !ownedBackup)
                    throw new InvalidOperationException("El respaldo de configuración de ensayo ya existe.");
                if (mainId != null && !ownedMain && !HarnessInitialMatches(full))
                    throw new InvalidOperationException("La ruta de configuración de ensayo ya existe.");
            }
            return full;
        }
        if (mainId != null && !(ownedMain && mainId.SameOwned(owned.Main)))
            throw new InvalidOperationException("El destino principal de configuración de ensayo ya existe y no fue creado por el ensayo.");
        if (backupId != null && !(ownedBackup && backupId.SameOwned(owned.Backup)))
            throw new InvalidOperationException("El respaldo de configuración de ensayo ya existe y no fue creado por el ensayo.");
        return full;
    }
    static OwnedConfig CaptureOwned(string full) {
        TestFileIdentity main = ReadIdentity(full);
        TestFileIdentity backup = ReadIdentity(full + ".bak");
        if (main == null)
            throw new InvalidOperationException("No se pudo verificar la configuración guardada.");
        return new OwnedConfig { Main = main, Backup = backup };
    }
    static string ResolveConfig() {
        string custom = Environment.GetEnvironmentVariable("ESCENASYNC_CONFIG");
        if (IsTestMode()) {
            if (string.IsNullOrWhiteSpace(custom))
                throw new InvalidOperationException("Configuración de ensayo ausente. Defina ESCENASYNC_CONFIG antes de crear el panel.");
            return ValidateTestConfig(custom, false);
        }
        if (!string.IsNullOrWhiteSpace(custom)) return Path.GetFullPath(custom.Trim());
        return DefaultConfigPath();
    }

    public Panel() : this(ResolveConfig()) { }
    internal Panel(string injectedConfig) {
        config = IsTestMode() ? ValidateTestConfig(injectedConfig, false) : Path.GetFullPath(injectedConfig);
        Title = "EscenaSync · Control de escenario";
        Width = 1380; Height = 880; MinWidth = 1080; MinHeight = 640;
        Background = Theme.Canvas; Foreground = Theme.Text;
        FontFamily = Theme.FontUi; FontSize = 14;
        UseLayoutRounding = true; SnapsToDevicePixels = true;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        BuildInterface();
        mute.Checked += delegate { if (bg != null) bg.IsMuted = true; };
        mute.Unchecked += delegate { if (bg != null) bg.IsMuted = false; };
        seek.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler(delegate { dragging = true; }));
        seek.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler(delegate {
            dragging = false; Jump(seek.Value);
        }));
        seek.ValueChanged += delegate {
            if (!internalSeek && !dragging && Ready) Jump(seek.Value);
            else if (dragging) UpdatePosition(seek.Value);
        };
        PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
            if (e.Key == Key.Escape && outputs.Count != 0) {
                e.Handled = true; Reset("Salidas cerradas con Escape.");
                SwitchToPreparation();
            }
        };
        center.SelectionChanged += SelectionChanged; side1.SelectionChanged += SelectionChanged; side2.SelectionChanged += SelectionChanged;
        background.TextChanged += SelectionChanged; subtitles.TextChanged += SelectionChanged;
        ticker.Tick += delegate { Tick(); };
        LoadScreens();
        status.Text = "Cargue los videos. Use «Ensayo en ventanas» si solo tiene una pantalla.";
        Restore();
        RefreshControls();
        UpdateVisualState();
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += DisplayChanged;
        Closed += delegate {
            closing = true;
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= DisplayChanged;
            Reset("");
        };
    }

    void SelectionChanged(object sender, RoutedEventArgs e) {
        if (committing) return;
        if (sender == background || sender == subtitles) targetAct = null;
        if (clock != null) Reset("Cambió el montaje. Prepare nuevamente las salidas.");
        UpdateVisualState();
    }
    static string DisplayId(Forms.Screen s) { return s.DeviceName; }
    static string Signature(IEnumerable<Forms.Screen> items) {
        return string.Join("|", items.OrderBy(s => s.DeviceName).Select(s => string.Format(
            CultureInfo.InvariantCulture, "{0}:{1},{2},{3},{4}:{5}", s.DeviceName,
            s.Bounds.X, s.Bounds.Y, s.Bounds.Width, s.Bounds.Height, s.Primary + ":" + MonitorKey(s))));
    }
    void LoadScreens() {
        if (screenPopup != null) screenPopup.IsOpen = false;
        screens = Forms.Screen.AllScreens.OrderBy(s => s.DeviceName).ToArray();
        topology = Signature(screens);
        foreach (var c in new[] { center, side1, side2 }) {
            c.Items.Clear(); c.Items.Add("(sin asignar)");
            for (int i = 0; i < screens.Length; i++)
                c.Items.Add(string.Format("{0} · {1} × {2}{3}", i + 1, screens[i].Bounds.Width,
                    screens[i].Bounds.Height, screens[i].Primary ? " · principal" : ""));
            c.SelectedIndex = 0;
        }
    }
    string SelectedId(ComboBox c) { return c.SelectedIndex > 0 ? DisplayId(screens[c.SelectedIndex - 1]) : ""; }
    void SelectId(ComboBox c, string value) {
        c.SelectedIndex = Array.FindIndex(screens, s => DisplayId(s) == value) + 1;
    }
    void DisplayChanged(object sender, EventArgs e) {
        if (closing) return;
        Dispatcher.BeginInvoke(new Action(delegate {
            if (closing || (Signature(Forms.Screen.AllScreens)==topology && SafeDestinations())) return;
            SetBlack(true);
            Fail(UiFailure.Disconnected, "Cambió la conexión de pantallas. Use «Identificar» y reasigne las salidas.");
            LoadScreens();
            UpdateVisualState();
        }));
    }
    void Identify() {
        if (clock != null) { status.Text = "Cierre las salidas antes de identificar pantallas."; return; }
        if (Signature(Forms.Screen.AllScreens) != topology) LoadScreens();
        var ids = new List<Window>();
        try {
            for (int i = 0; i < screens.Length; i++) {
                var output = new Output(null, "Identificar pantalla", false);
                output.Content = new Border { Background = new SolidColorBrush(Color.FromRgb(15, 36, 55)), Child =
                    new TextBlock { Text = "Pantalla " + (i + 1), FontSize = 120, Foreground = Brushes.White,
                        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
                ids.Add(output);
                output.Show(); output.Place(screens[i]);
            }
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            timer.Tick += delegate { timer.Stop(); foreach (Window w in ids) w.Close(); };
            timer.Start();
        } catch (Exception ex) {
            foreach (Window w in ids) w.Close();
            status.Text = ex.Message;
        }
    }

    void Save() {
        try {
            if (IsTestMode()) ValidateTestConfig(config, true);
            Directory.CreateDirectory(Path.GetDirectoryName(config));
            if (!ConfirmBindings()) return;
            EnsureActs();
            var actos = new XElement("actos", targetAct == null ? null : new XAttribute("seleccion", targetAct.Id), currentAct == null ? null : new XAttribute("actual", currentAct.Id),
                acts.Select(a => new XElement("acto", new XAttribute("id", a.Id),
                new XAttribute("version", a.Version),
                new XAttribute("nombre", a.Name ?? ""), new XElement("fondo", a.Background ?? ""),
                new XElement("subtitulos", a.Subtitles ?? ""))));
            AtomicSave(config, new XElement("montaje", new XAttribute("pantallas", topology),
                Profile(), new XElement("fondo", background.Text), new XElement("subtitulos", subtitles.Text),
                new XElement("centro", SelectedId(center)), new XElement("lateral1", SelectedId(side1)),
                new XElement("lateral2", SelectedId(side2)), new XElement("silencio", mute.IsChecked == true), actos));
            status.Text = "Montaje guardado en esta PC.";
            UpdateVisualState();
        } catch (Exception ex) { status.Text = "No se pudo guardar: " + ex.Message; UpdateVisualState(); }
    }
    void Restore() {
        if (!File.Exists(config) && !File.Exists(config+".bak")) {
            if (acts.Count == 0) acts.Add(new Act { Name = "Acto 1", Background = background.Text, Subtitles = subtitles.Text });
            return;
        }
        try {
            XElement x;
            bool backup=false;
            try { x=ReadProfile(config); }
            catch { x=ReadProfile(config+".bak"); backup=true; }
            background.Text = (string)x.Element("fondo") ?? ""; subtitles.Text = (string)x.Element("subtitulos") ?? "";
            frames = Frame.Read(x.Element("perfil"));
            mute.IsChecked = (bool?)x.Element("silencio") ?? false;
            var actosEl = x.Element("actos");
            acts.Clear();
            currentAct = pendingAct = selectedAct = null;
            preparedBg = preparedSubs = null;
            if (actosEl != null)
                foreach (var e in actosEl.Elements("acto")) {
                    var act = new Act { Name = (string)e.Attribute("nombre") ?? ("Acto " + (acts.Count + 1)),
                        Background = (string)e.Element("fondo") ?? "", Subtitles = (string)e.Element("subtitulos") ?? "" };
                    // Perfiles de ES-011: sin identidad guardada, se les da una nueva.
                    string id = (string)e.Attribute("id");
                    if (!string.IsNullOrEmpty(id) && acts.All(o => o.Id != id)) act.Id = id;
                    int version;
                    if (int.TryParse((string)e.Attribute("version"), out version) && version > 0) act.Version = version;
                    acts.Add(act);
                }
            if (actosEl != null)
                currentAct = acts.FirstOrDefault(a => a.Id == (string)actosEl.Attribute("actual"));
            // El par guardado cuenta como el último preparado: preparar no pisa ediciones posteriores.
            if (currentAct != null) { preparedBg = background.Text; preparedSubs = subtitles.Text; }
            if (acts.Count == 0)
                acts.Add(new Act { Name = "Acto 1", Background = background.Text, Subtitles = subtitles.Text });
            if (actosEl != null) {
                var savedTarget = acts.FirstOrDefault(a => a.Id == (string)actosEl.Attribute("seleccion"));
                if (savedTarget != null) {
                    if (currentAct != null) { preparedBg = currentAct.Background; preparedSubs = currentAct.Subtitles; }
                    SelectForPlay(savedTarget);
                }
            }
            if (backup) {
                status.Text="Montaje ilegible. Se leyó el respaldo sin modificar el original. Identifique y reasigne las pantallas antes de continuar.";
                return;
            }
            if ((string)x.Attribute("pantallas") != topology) {
                status.Text = "Se recuperaron los videos. La conexión de pantallas cambió: identifíquelas y elíjalas otra vez.";
                return;
            }
            SelectId(center, (string)x.Element("centro")); SelectId(side1, (string)x.Element("lateral1"));
            SelectId(side2, (string)x.Element("lateral2"));
            status.Text = "Montaje recuperado. Compruebe las salidas si cambió el cableado.";
        } catch { status.Text = "No se pudo leer el montaje guardado; puede configurarlo otra vez."; }
    }
    static string LocalVideo(string input, string title) {
        var p = input.Trim();
        if (p.Length < 3 || !char.IsLetter(p[0]) || p[1] != ':' || p[2] != '\\' ||
                !Path.GetExtension(p).Equals(".mp4", StringComparison.OrdinalIgnoreCase) || !File.Exists(p))
            throw new InvalidOperationException("Elija un archivo MP4 local para " + title + ".");
        return Path.GetFullPath(p);
    }
    void Prepare(bool preview, string[] next = null, Snapshot resume = null) {
        if (probe != null) return;
        bool reuse = resume != null;
        if (!preview && !reuse && Signature(Forms.Screen.AllScreens)==topology && !ConfirmBindings()) return;
        var start = next != null && reuse ? autoStart : null;
        var chosen = reuse ? pendingAct : null;   // Reset lo olvida; la transición sigue siendo suya
        Reset("", null, reuse);
        pendingAct = chosen; autoStart = start;
        candidate = next;
        fallback = resume;
        recovering = reuse && next == null;
        if (reuse) IsEnabled=false;
        previewSession = preview;
        try {
            if (Signature(Forms.Screen.AllScreens) != topology) {
                LoadScreens();
                if (!preview) throw new InvalidOperationException("Cambió la conexión. Identifique las pantallas y vuelva a elegirlas.");
            }
            if (reuse && (outputs.Count!=resume.Count || (!preview && !Placed()))) throw new InvalidOperationException("Cambió una pantalla.");
            var a = LocalVideo(recovering && targetAct != null ? preparedBg : next == null ? background.Text : next[0], "los fondos");
            var b = LocalVideo(recovering && targetAct != null ? preparedSubs : next == null ? subtitles.Text : next[1], "los subtítulos");
            var indexes = new[] { center.SelectedIndex, side1.SelectedIndex, side2.SelectedIndex };
            if (!preview && !Frame.Valid(indexes, screens.Length))
                throw new InvalidOperationException("Elija una pantalla para el centro y otra distinta para el lateral. Si usa dos laterales directos, elija también la tercera.");
            if (!preview && indexes.Where(i=>i>0).Any(i=>MonitorKey(screens[i-1]).StartsWith("@")))
                throw new InvalidOperationException("Windows no pudo identificar una pantalla. Revise la conexión.");
            if (!preview && indexes.Where(i => i > 0).Any(i => OperatorScreen(screens[i - 1])))
                throw new InvalidOperationException("Deje la pantalla del operador libre para el panel de control. Para una sola pantalla, use «Ensayo en ventanas».");
            var pair = new ParallelTimeline { FillBehavior = FillBehavior.HoldEnd };
            pair.Children.Add(new MediaTimeline(new Uri(a)) { FillBehavior = FillBehavior.HoldEnd });
            // El video con audio avanza al ritmo de la tarjeta de sonido y el mudo al del
            // sistema: con un solo reloj se separan cuadro a cuadro. Ver Align().
            var second = new ParallelTimeline { FillBehavior = FillBehavior.HoldEnd, Duration = Duration.Forever };
            second.Children.Add(new MediaTimeline(new Uri(b)) { FillBehavior = FillBehavior.Stop });
            clock = (ClockGroup)pair.CreateClock(true);
            follow = (ClockGroup)second.CreateClock(true);
            followRatio = 1;
            clock.Controller.Begin();
            follow.Controller.Begin();
            clock.Controller.Pause();
            follow.Controller.Pause();
            int revision = generation;
            bg = MakePlayer((MediaClock)clock.Children[0], true, revision);
            sub = MakePlayer((MediaClock)follow.Children[0], false, revision);
            bgDrawing = new VideoDrawing { Player = bg, Rect = new Rect(0, 0, 1920, 1080) };
            subDrawing = new VideoDrawing { Player = sub, Rect = new Rect(0, 0, 1920, 1080) };
            mainImage = new DrawingImage(bgDrawing);
            sideImage = new DrawingImage(subDrawing);
            previewSession = preview;
            preparedTopology = preview ? null : topology;
            loadDeadline = DateTime.UtcNow.AddSeconds(15);
            status.Text = "Preparando ambos videos. Las salidas permanecerán en negro hasta reproducir.";
            for (int i = 0; i < (preview ? 2 : indexes[2] > 0 ? 3 : 2); i++) {
                var image = i == 0 ? mainImage : sideImage;
                var name = i == 0 ? "Fondos" : "Subtítulos";
                if (reuse) { outputs[i].Display(image); continue; }
                var w = new Output(image, name, preview);
                if (preview) PositionPreviewOutput(w, i);
                outputs.Add(w);
                w.BoundsChanged += delegate { OnOutputBoundsChanged(); };
                w.Closed += delegate {
                    if (outputs.Contains(w)) Fail(UiFailure.OutputClosed, "Se cerró una salida; el montaje se detuvo.", w);
                };
                var destination = preview ? null : screens[indexes[i] - 1];
                if (destination != null) w.SourceInitialized += delegate { w.Place(destination); };
                w.Show();
                if (destination != null) w.Place(destination);
            }
            AttachPreviewSources();
            UpdateVisualState();
            ticker.Start();
        } catch (Exception ex) {
            string m = ex.Message ?? "";
            bool setup = m.IndexOf("pantalla", StringComparison.OrdinalIgnoreCase) >= 0 ||
                m.IndexOf("conexi", StringComparison.OrdinalIgnoreCase) >= 0;
            Fail(setup ? UiFailure.Setup : UiFailure.File, "No se pudo preparar: " + m);
        }
    }

    MediaPlayer MakePlayer(MediaClock media, bool main, int revision) {
        // Seek targets still come from the one root clock. Enable frame updates on
        // both players without resuming playback when the operator seeks in pause.
        var p = new MediaPlayer { IsMuted = !main || mute.IsChecked == true, ScrubbingEnabled = true };
        p.MediaOpened += delegate {
            if (revision != generation) return;
            if (!p.HasVideo || p.NaturalVideoWidth <= 0 || p.NaturalVideoHeight <= 0 || !p.NaturalDuration.HasTimeSpan) {
                Fail(UiFailure.File, "El archivo no tiene un video local reproducible. Pruebe MP4 H.264."); return;
            }
            Dispatcher.BeginInvoke(new Action(delegate {
                if (revision != generation || Ready) return;
                if (main) bgReady = true; else subReady = true;
                UpdateVisualState();
                if (bgReady && subReady) {
                    duration = bg.NaturalDuration.TimeSpan.TotalSeconds;
                    subtitlesDuration = sub.NaturalDuration.TimeSpan.TotalSeconds;
                    bgDrawing.Rect = new Rect(0, 0, bg.NaturalVideoWidth, bg.NaturalVideoHeight);
                    subDrawing.Rect = new Rect(0, 0, sub.NaturalVideoWidth, sub.NaturalVideoHeight);
                    if (duration <= 0 || subtitlesDuration <= 0) {
                        Fail(UiFailure.File, "Uno de los videos tiene una duración inválida."); return;
                    }
                    if (!SafeDestinations()) {
                        Fail(UiFailure.Disconnected, "Cambió una pantalla. Identifique las salidas antes de continuar."); return;
                    }
                    DrawFrames(-1);
                    if (recovering) {
                        if (duration!=fallback.Length || subtitlesDuration!=fallback.SubLength) {
                            Fail(UiFailure.File,"Duración anterior distinta."); return;
                        }
                        recoverySamples=0;
                        recoveryDeadline=DateTime.UtcNow.AddSeconds(4);
                        return;
                    }
                    var requested = autoStart; autoStart = null;
                    CommitAct();
                    FinishTransition();
                    internalSeek = true; seek.Maximum = duration; internalSeek = false;
                    UpdatePosition(0);
                    status.Text = Math.Abs(duration - subtitlesDuration) < 0.25
                        ? "Ambos videos listos. Pulse «Reproducir ambos»."
                        : "Ambos listos, pero las duraciones no coinciden. Verifique la alineación durante el ensayo.";
                    RefreshControls();
                    UpdateVisualState();
                    OnMontageReady();
                    if (aspectChanged) Notify("Cambió la proporción del video. Se conserva el marco con bandas negras. Revise las vistas previas.", "Encuadre");
                    aspectChanged = false;
                    if (requested != null && requested == currentAct && requested == targetAct && revision == generation) Play();
                }
            }));
        };
        p.MediaFailed += delegate(object sender, ExceptionEventArgs e) {
            if (revision == generation) Dispatcher.BeginInvoke(new Action(delegate {
                if (revision == generation) Fail(UiFailure.File, "Falló el video de " + (main ? "fondos" : "subtítulos") +
                    ". Revise el archivo o pruebe MP4 H.264.");
            }));
        };
        try { p.Clock = media; return p; }
        catch { p.Close(); throw; }
    }
    void CommitAct() {
        if (!Ready || duration <= 0 || subtitlesDuration <= 0) return;
        if (candidate == null) {   // primera preparación, desde los campos
            BindCurrent();
            preparedBg = background.Text; preparedSubs = subtitles.Text;
            return;
        }
        committing = true;
        try {
            background.Text = candidate[0]; subtitles.Text = candidate[1];
            if (pendingAct != null && acts.Contains(pendingAct)) {
                currentAct = selectedAct = targetAct = pendingAct;
                currentAct.Background = candidate[0];  // la misma ruta, ya normalizada
                currentAct.Subtitles = candidate[1];
            } else {
                targetAct = null;
                BindCurrent();
            }
            preparedBg = candidate[0]; preparedSubs = candidate[1];
            pendingAct = null;
        }
        finally { committing = false; candidate = null; }
    }
    bool Ready { get { return clock != null && bgReady && subReady; } }
    double Current { get {
        if (atEnd) return duration;
        if (pendingSeek) return desiredPosition;
        return clock != null && clock.CurrentTime.HasValue ?
            Math.Min(duration, clock.CurrentTime.Value.TotalSeconds) : stablePosition;
    } }
    void Tick() {
        if (recovering && Ready) {
            VerifyRecovery();
            return;
        }
        if (!Ready) {
            if (DateTime.UtcNow > loadDeadline) Fail(UiFailure.File, "Uno de los videos no quedó listo. Revise el formato y vuelva a preparar.");
            UpdateVisualState();
            return;
        }
        if (preparedTopology != null && !SafeDestinations()) {
            SetBlack(true);
            Fail(UiFailure.Disconnected, "Se desconectó una salida. Vuelva a identificar las pantallas.");
            LoadScreens(); return;
        }
        if (pendingSeek && (DateTime.UtcNow >= seekDeadline ||
            (clock.CurrentTime.HasValue && Math.Abs(clock.CurrentTime.Value.TotalSeconds - desiredPosition) < 0.15))) pendingSeek = false;
        stablePosition = Current;
        ApplyBlack();
        if (running && stablePosition >= duration) {
            atEnd = true; running = false; PauseClocks(); SetBlack(true);
            status.Text = "Terminó el video de fondos.";
        }
        Align();
        if (!dragging) {
            internalSeek = true; seek.Value = stablePosition; internalSeek = false;
            UpdatePosition(stablePosition);
        }
        UpdateVisualState();
    }
    static string Stamp(double seconds) {
        return TimeSpan.FromSeconds(Math.Max(0, seconds)).ToString(@"hh\:mm\:ss");
    }
    void UpdatePosition(double v) {
        position.Text = Stamp(v) + " / " + Stamp(duration);
        UpdateTimeText(v);
    }
    void Jump(double target) {
        if (!Ready || probe!=null || recovering) return;
        // Seek the root once; both media timelines inherit the same position.
        desiredPosition = Math.Max(0, Math.Min(target, Math.Max(0, duration - 0.001)));
        atEnd = false;
        pendingSeek = true; seekDeadline = DateTime.UtcNow.AddMilliseconds(400);
        SeekClocks(TimeSpan.FromSeconds(desiredPosition));
        internalSeek = true; seek.Value = desiredPosition; internalSeek = false;
        UpdatePosition(desiredPosition);
    }
    void Play() {
        if (!Ready || !SafeDestinations() || probe!=null || recovering || editor!=null) return;
        if (running || (targetAct != null && !CheckAct(targetAct))) return;
        if (atEnd) Jump(0);
        clock.Controller.Resume(); if (follow != null) follow.Controller.Resume();
        running = true; SetBlack(false);
        status.Text = "Reproduciendo ambos videos.";
        UpdateVisualState();
    }
    void Pause() {
        if (!Ready) return;
        PauseClocks(); running = false;
        status.Text = "Ambos videos en pausa.";
        UpdateVisualState();
    }
    void PauseClocks() {
        SetFollowRatio(1);
        clock.Controller.Pause(); if (follow != null) follow.Controller.Pause();
    }
    void SeekClocks(TimeSpan position) {
        SetFollowRatio(1);
        clock.Controller.SeekAlignedToLastTick(position, TimeSeekOrigin.BeginTime);
        if (follow != null) follow.Controller.SeekAlignedToLastTick(position, TimeSeekOrigin.BeginTime);
    }
    // Velocidad de los subtítulos según cuánto van por delante (+) del fondo, en segundos.
    // Empieza a corregir a partir de 12 ms (un cuadro son 33) y para por debajo de 3 ms.
    internal static double FollowRatio(double ahead, double current) {
        double size = Math.Abs(ahead);
        if (size > 0.5 || size < 0.003) return 1;   // medio segundo: un salto a medias
        if (current == 1 && size < 0.012) return 1;
        return ahead > 0 ? 0.996 : 1.004;
    }
    void SetFollowRatio(double ratio) {
        if (follow == null || ratio == followRatio) return;
        followRatio = ratio; follow.Controller.SpeedRatio = ratio;
    }
    void Align() {
        if (follow == null || bg == null || sub == null) return;
        SetFollowRatio(running && !pendingSeek && !atEnd && stablePosition < subtitlesDuration - 1
            ? FollowRatio((sub.Position - bg.Position).TotalSeconds, followRatio) : 1);
    }
    void ToggleBlack() { if (Ready) SetBlack(!isBlack); }
    void SetBlack(bool state) {
        if (!state && !SafeDestinations()) state = true;
        isBlack = state;
        ApplyBlack();
        black.Content = state ? "Quitar negro" : "Negro";
        UpdateVisualState();
    }
    void ApplyBlack() {
        for (int i = 0; i < outputs.Count; i++)
            outputs[i].SetBlack(isBlack || (guideOutput>=0 ? guideOutput!=i : i>0 && Current>=subtitlesDuration));
    }
    void RefreshControls() {
        play.IsEnabled = pause.IsEnabled = restart.IsEnabled = back.IsEnabled =
            forward.IsEnabled = black.IsEnabled = seek.IsEnabled = Ready;
    }
    void Reset(string message, Output alreadyClosing = null, bool keepWindows = false) {
        autoStart = null;
        generation++; ticker.Stop();
        CancelProbe(); FinishTransition();
        pendingAct = null;
        candidate = null; aspectChanged = false;
        guideOutput=-1;
        if (editor != null) editor.Close();
        failure = pendingFailure; pendingFailure = UiFailure.None;
        if (failure == UiFailure.None) failureMessage = null;
        if (clock != null) clock.Controller.Remove();
        if (follow != null) follow.Controller.Remove();
        clock = null; follow = null; followRatio = 1; preparedTopology = null;
        if (bg != null) { bg.Clock = null; bg.Close(); bg = null; }
        if (sub != null) { sub.Clock = null; sub.Close(); sub = null; }
        lockedRects.Clear();
        if (keepWindows) {
            foreach (var o in outputs) { o.SetBlack(true); o.Display(null); }
        } else {
            var previous = outputs.ToArray();
            outputs.Clear();
            foreach (Output o in previous) if (o != alreadyClosing) o.Close();
        }
        bgReady = subReady = running = dragging = atEnd = pendingSeek = false;
        duration = stablePosition = subtitlesDuration = 0;
        if (bgPreviewImage != null) bgPreviewImage.Source = null;
        if (subPreviewImage != null) subPreviewImage.Source = null;
        mainImage = sideImage = null;
        bgDrawing = subDrawing = null;
        previewSession = false;
        uiStarted = false;
        internalSeek = true; seek.Value = 0; seek.Maximum = 1; internalSeek = false;
        UpdatePosition(0); SetBlack(true); RefreshControls();
        status.Text = message;
        UpdateVisualState();
    }
}
