using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Shot = Validation.Shot;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Forms;
using System.Xml.Linq;

// Arnés local ES-003: mide saltos en pausa (reloj y primer cuadro correcto en
// vistas previas y salidas de ensayo) y también sirve de base al ensayo largo.
class Harness {
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr lp);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder sb, int n);
    [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr h);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h, ref POINT p);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);
    delegate bool EnumProc(IntPtr h, IntPtr lp);
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }

    const double CanvasW = 400, CanvasH = 218, VideoAspect = 1920.0 / 1080.0;
    sealed class Channel {
        public string Title, Key;
        public IntPtr Window;
        public Rectangle Capture, Image, Client;
        public bool Preview;
        public Validation.VideoView View;
    }
    sealed class SampleResult {
        public Channel[] Channels;
        public Shot[] Shots;
        public DateTime[] CapturedAt;
        public DateTime SnapshotAt, FinishedAt;
        public long SnapshotMs;
        public long[] ElapsedMs;
        public Validation.Report[] Reports;
        public int[] Frames;
    }

    static readonly Dictionary<string, string> opt = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    static Process app;
    static IntPtr hMain, hBg, hSub;
    static AutomationElement root;
    static int pid, seconds, dpi = 96;
    static long started;
    static string directory, exe;
    static bool closeAttempted, preflightMode;
    static readonly CultureInfo CI = CultureInfo.InvariantCulture;
    static readonly List<string> rows = new List<string>();
    static readonly Dictionary<string,byte[]> images = new Dictionary<string,byte[]>();
    static string csv;
    static Stopwatch elapsed = new Stopwatch();

    static void Require(bool ok, string reason) {
        if (!ok) throw new InvalidOperationException(reason);
    }

    static FileStream Create(string path) {
        return new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
    }

    static string PathFor(string name) {
        Require((File.GetAttributes(directory) & FileAttributes.ReparsePoint) == 0, "directorio sustituido");
        return Path.Combine(directory,name);
    }

    static int Main(string[] args) {
        Thread.CurrentThread.CurrentCulture = CI;
        try {
            foreach (string arg in args) {
                int eq = arg.IndexOf('=');
                Require(eq > 0, "argumento");
                opt.Add(arg.Substring(0,eq),arg.Substring(eq+1));
            }
            directory = Path.GetFullPath(opt["work"]);
            Require(string.Equals(directory,AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar),
                StringComparison.OrdinalIgnoreCase), "directorio no exclusivo del arnes");
            exe = PathFor("EscenaSync.exe");
            bool jumps = opt["mode"] == "jumps", prep = opt["mode"] == "prep";
            bool preflight = opt["mode"] == "preflight";
            preflightMode = preflight;
            Require(jumps || prep || preflight || opt["mode"] == "long", "modo");
            int duration = int.Parse(opt["duration_s"]);
            Require(duration == 25 || duration == 2730, "duracion");
            seconds = duration == 25 ? 120 : 2730;
            Require(Screen.AllScreens.Length == 1, "Se exige una sola pantalla local de ensayo");
            var paths = new[] {opt["fondo"],opt["sub"],opt["ffmpeg"],opt["ffprobe"],exe};
            Require(Validation.Distinct(paths), "rutas no exclusivas");
            foreach (string path in paths) PlainFile(path);
            csv = PathFor("ensayo.csv");
            using (var writer = new StreamWriter(Create(csv))) writer.WriteLine(Validation.Header);
            ProbeClip(opt["fondo"],false);
            ProbeClip(opt["sub"],true);
            VerifyPattern(opt["fondo"],false);
            VerifyPattern(opt["sub"],true);
            Launch();
            if (prep) {
                var g = Geometry();
                bool prepClosed = CloseOwned();
                Require(prepClosed, "cierre no verificado");
                Console.WriteLine("PREP_OK preview_bg={0},{1},{2},{3} preview_sub={4},{5},{6},{7} out_bg={8},{9},{10},{11} out_sub={12},{13},{14},{15} pid={16} dpi={17}",
                    g[0].Capture.Left, g[0].Capture.Top, g[0].Capture.Right, g[0].Capture.Bottom,
                    g[1].Capture.Left, g[1].Capture.Top, g[1].Capture.Right, g[1].Capture.Bottom,
                    g[2].Capture.Left, g[2].Capture.Top, g[2].Capture.Right, g[2].Capture.Bottom,
                    g[3].Capture.Left, g[3].Capture.Top, g[3].Capture.Right, g[3].Capture.Bottom, pid, dpi);
                return 0;
            }
            if (preflight) {
                DoPreflight();
                bool pfClosed = CloseOwned();
                Row("cierre",0,0,null,pfClosed,"pid="+pid+";natural="+pfClosed);
                Require(pfClosed,"cierre no verificado");
                Console.WriteLine("PREFLIGHT_OK pid={0} dpi={1} cierre=0", pid, dpi);
                return 0;
            }
            if (jumps) DoJumps(); else DoLong(duration);
            bool closed = CloseOwned();
            Row("cierre",0,0,null,closed,"pid="+pid+";natural="+closed);
            Require(closed, "cierre no verificado");
            VerifyEvidence(Validation.Plan(duration,jumps));
            return 0;
        } catch (Exception ex) {
            Console.Error.WriteLine("FALLO: " + ex.Message);
            return 5;
        } finally {
            if (!closeAttempted && app != null) CloseOwned();
            if (app != null) app.Dispose();
        }
    }

    [DllImport("kernel32.dll", SetLastError=true)]
    static extern bool GetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle handle, out FileInfoNative info);
    [StructLayout(LayoutKind.Sequential)]
    struct FileInfoNative {
        public uint attrs,ctimeLo,ctimeHi,atimeLo,atimeHi,mtimeLo,mtimeHi,volume,sizeHi,sizeLo,links,indexHi,indexLo;
    }
    static void PlainFile(string path) {
        Require(Validation.Plain(path,FileAttributes.Normal,1),"ruta invalida");
        Require(new DriveInfo(Path.GetPathRoot(path)).DriveType==DriveType.Fixed,"unidad remota");
        for (var dir=new DirectoryInfo(Path.GetDirectoryName(path)); dir!=null; dir=dir.Parent)
            Require((dir.Attributes & FileAttributes.ReparsePoint)==0,"enlace en ruta");
        using (var f=File.OpenRead(path)) {
            FileInfoNative info;
            Require(GetFileInformationByHandle(f.SafeFileHandle,out info) &&
                Validation.Plain(path,File.GetAttributes(path),(int)info.links),"enlace o identidad no verificable");
        }
    }

    static void ProbeClip(string path,bool sub) {
        Require(Path.GetExtension(path).Equals(".mp4",StringComparison.OrdinalIgnoreCase),"no es MP4");
        string args="-v error -protocol_whitelist file -f mov -show_entries "+
            "stream=codec_type,codec_name,width,height,r_frame_rate,avg_frame_rate,nb_frames,duration:"+
            "format=duration:format_tags=comment -of xml \""+path+"\"";
        var psi = new ProcessStartInfo(opt["ffprobe"],args) {
            UseShellExecute=false, RedirectStandardOutput=true, RedirectStandardError=true, CreateNoWindow=true
        };
        using (var probe=Process.Start(psi)) {
            var output=probe.StandardOutput.ReadToEndAsync();
            var error=probe.StandardError.ReadToEndAsync();
            bool ended=probe.WaitForExit(15000), outputRead=output.Wait(2000), errorRead=error.Wait(2000);
            string detail=errorRead ? error.Result.Trim() : "";
            if (detail.Length>4000) detail=detail.Substring(0,4000);
            Require(ended && outputRead && errorRead, "ffprobe sin cierre o salida"+
                (detail.Length>0 ? ": "+detail : ""));
            Require(Validation.Probe(probe.ExitCode,output.Result,sub,seconds),
                "ffprobe no valido"+(detail.Length>0 ? ": "+detail : ""));
        }
    }


    static void VerifyPattern(string path, bool sub) {
        foreach (int second in new[] {0,1,seconds-1}) {
            var psi = new ProcessStartInfo(opt["ffmpeg"],
                "-nostdin -v error -xerror -protocol_whitelist file,pipe -f mov -ss "+second+
                " -i \"" + path + "\" -map 0:v:0 -an -frames:v 1 -vf scale=480:270 -pix_fmt bgr24 -f rawvideo pipe:1") {
                UseShellExecute=false, RedirectStandardOutput=true, CreateNoWindow=true
            };
            using (var reader = Process.Start(psi)) {
                var s = new Shot {W=480,H=270,Stride=1440,Data=new byte[1440*270]};
                using (var input=reader.StandardOutput.BaseStream) {
                    using (var buffer = new MemoryStream(s.Data,true)) {
                        var copy = input.CopyToAsync(buffer);
                        Require(reader.WaitForExit(10000) && copy.Wait(1000) &&
                            buffer.Position==s.Data.Length, "patron incompleto o tiempo agotado");
                    }
                }
                Require(reader.ExitCode==0 &&
                    Validation.Decode(s,sub,seconds*30)==second*30, "rol o patron incorrecto");
            }
        }
    }

    [DllImport("kernel32.dll")] static extern uint GetProcessId(IntPtr process);

    static bool SameProcess() {
        return app != null && pid > 0 && app.Id == pid && GetProcessId(app.Handle) == pid && !app.HasExited &&
            app.StartTime.ToUniversalTime().Ticks == started &&
            string.Equals(app.MainModule.FileName,exe,StringComparison.OrdinalIgnoreCase);
    }

    static void Own(IntPtr h) {
        uint owner;
        Require(h != IntPtr.Zero && GetWindowThreadProcessId(h,out owner) != 0 &&
            owner == pid && SameProcess() && IsWindowVisible(h), "identidad de ventana");
    }

    static bool CloseOwned() {
        closeAttempted = true;
        try {
            Own(hMain);
            bool sent = PostMessage(hMain,0x0010,IntPtr.Zero,IntPtr.Zero);
            bool exited = sent && app.WaitForExit(8000);
            bool alive = !app.HasExited;
            int code = exited && !alive ? app.ExitCode : -1;
            Console.WriteLine("pid={0} inicio={1} enviado={2} exited={3} alive={4} codigo={5}",
                pid,started,sent,exited,alive,code);
            return Validation.Closed(true,sent,exited,false,alive,code);
        } catch (Exception ex) {
            Console.Error.WriteLine("Cierre no comprobable: " + ex.Message);
            return false;
        }
    }

    static string ConfigIdentity(string path) {
        using (var stream = File.OpenRead(path)) {
            FileInfoNative info;
            Require(GetFileInformationByHandle(stream.SafeFileHandle,out info) && info.links==1,
                "identidad de configuracion no verificable");
            byte[] hash;
            using (var sha = System.Security.Cryptography.SHA256.Create()) hash = sha.ComputeHash(stream);
            long length = ((long)info.sizeHi << 32) | info.sizeLo;
            return info.volume.ToString("x8",CI) + ":" + info.indexHi.ToString("x8",CI) +
                info.indexLo.ToString("x8",CI) + ":" + length.ToString(CI) + ":" +
                BitConverter.ToString(hash).Replace("-","").ToLowerInvariant();
        }
    }

    static void Launch() {
        string config = PathFor("config.xml");
        using (var stream = Create(config))
            new XElement("montaje", new XAttribute("pantallas", Topology()),
                new XElement("fondo", opt["fondo"]), new XElement("subtitulos", opt["sub"]),
                new XElement("centro", ""), new XElement("lateral1", ""), new XElement("lateral2", ""),
                new XElement("silencio", false)).Save(stream);
        string configId = ConfigIdentity(config);
        var psi = new ProcessStartInfo(exe) {UseShellExecute=false, WorkingDirectory=directory};
        psi.EnvironmentVariables["ESCENASYNC_CONFIG"] = config;
        psi.EnvironmentVariables["ESCENASYNC_CONFIG_ID"] = configId;
        psi.EnvironmentVariables["ESCENASYNC_TEST"] = "1";
        app = Process.Start(psi);
        pid = app.Id;
        started = app.StartTime.ToUniversalTime().Ticks;
        Require(SameProcess(), "proceso no verificable");
        hMain = WaitWindow(pid, "EscenaSync · Control de escenario", 12000);
        Own(hMain);
        dpi = DpiFor(hMain);
        root = AutomationElement.FromHandle(hMain);
        Press("Probar en ventanas",6000);
        hBg = WaitWindow(pid,"Fondos",20000);
        hSub = WaitWindow(pid,"Subtítulos",5000);
        Own(hBg); Own(hSub);
        Require(hMain != hBg && hMain != hSub && hBg != hSub, "ventanas ambiguas");
        var wa = Screen.PrimaryScreen.WorkingArea;
        int width = Math.Min(1380, wa.Width - 430);
        Require(width >= 1060 && wa.Height >= 650, "espacio insuficiente");
        Place(hMain,wa.Left,wa.Top,width,Math.Min(880,wa.Height));
        Place(hBg,wa.Left+width+10,wa.Top+40,384,216);
        Place(hSub,wa.Left+width+10,wa.Top+280,384,216);
        var ready = Stopwatch.StartNew();
        while (ready.ElapsedMilliseconds < 20000 && Button("Reproducir")==null) Thread.Sleep(100);
        Require(Button("Reproducir")!=null, "montaje no preparado");
        Thread.Sleep(400);
        Geometry();
    }

    static void Place(IntPtr h, int x, int y, int w, int height) {
        Own(h);
        Require(SetWindowPos(h,IntPtr.Zero,x,y,w,height,0x0010), "posicion");
    }

    static string Topology() {
        var screens = Screen.AllScreens.OrderBy(s => s.DeviceName).ToArray();
        return string.Join("|", screens.Select(s => string.Format(CultureInfo.InvariantCulture, "{0}:{1},{2},{3},{4}:{5}",
            s.DeviceName, s.Bounds.X, s.Bounds.Y, s.Bounds.Width, s.Bounds.Height, s.Primary)));
    }

    static IntPtr enumFound; static int enumPid; static string enumTitle;
    static bool EnumCb(IntPtr h, IntPtr lp) {
        uint p; GetWindowThreadProcessId(h, out p);
        if (p != (uint)enumPid || !IsWindowVisible(h)) return true;
        int n = GetWindowTextLength(h); if (n <= 0) return true;
        var sb = new StringBuilder(n + 2); GetWindowText(h, sb, sb.Capacity);
        string t = sb.ToString();
        if (t == enumTitle) { enumFound = h; return false; }
        return true;
    }
    static IntPtr WaitWindow(int pid, string titlePart, int timeoutMs) {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs) {
            enumFound = IntPtr.Zero; enumPid = pid; enumTitle = titlePart;
            EnumWindows(new EnumProc(EnumCb), IntPtr.Zero);
            if (enumFound != IntPtr.Zero) return enumFound;
            Thread.Sleep(100);
        }
        return IntPtr.Zero;
    }
    static AutomationElement Button(string name) {
        Own(hMain);
        var controls = root.FindAll(TreeScope.Descendants,
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button));
        return controls.Cast<AutomationElement>().SingleOrDefault(b => b.Current.ProcessId == pid &&
            b.Current.Name == name && b.Current.IsEnabled && !b.Current.IsOffscreen);
    }

    static void Press(string name, int timeout = 3000) {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeout) {
            var b = Button(name);
            if (b != null) {
                Own(hMain);
                ((InvokePattern)b.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
                return;
            }
            Thread.Sleep(50);
        }
        throw new TimeoutException(name);
    }

    static void Seek(int target) {
        Own(hMain);
        var slider = root.FindAll(TreeScope.Descendants,
            new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Slider))
            .Cast<AutomationElement>().Single(s => s.Current.ProcessId == pid &&
                s.Current.Name == "Avance del montaje" && s.Current.IsEnabled && !s.Current.IsOffscreen);
        var range = (RangeValuePattern)slider.GetCurrentPattern(RangeValuePattern.Pattern);
        Require(target >= 0 && target < seconds && Math.Abs(range.Current.Maximum-seconds) < 0.05, "rango");
        range.SetValue(target);
    }

    static int Clock() {
        Own(hMain);
        var values = new List<int>();
        string total = TimeSpan.FromSeconds(seconds).ToString(@"hh\:mm\:ss");
        var texts = root.FindAll(TreeScope.Descendants,
            new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Text));
        foreach (AutomationElement t in texts) {
            if (t.Current.ProcessId != pid || t.Current.IsOffscreen) continue;
            string v = t.Current.Name;
            TimeSpan ts;
            if (TimeSpan.TryParseExact(v,@"hh\:mm\:ss",CI,out ts)) values.Add((int)ts.TotalSeconds);
        }
        Require(values.Count == 2 && values.Remove(seconds), "reloj ambiguo o duracion incorrecta: "+total);
        return values[0];
    }

    static Rectangle Client(IntPtr handle) {
        Own(handle);
        RECT r; POINT p = new POINT();
        Require(GetClientRect(handle,out r) && ClientToScreen(handle,ref p), "cliente");
        return new Rectangle(p.X,p.Y,r.R,r.B);
    }

    static int UiaOwnerWindow(AutomationElement e) {
        try {
            var cur = TreeWalker.ControlViewWalker.GetParent(e);
            while (cur != null) {
                var c = cur.Current;
                if (c.ControlType == ControlType.Window)
                    return c.ProcessId == pid ? c.NativeWindowHandle : 0;
                cur = TreeWalker.ControlViewWalker.GetParent(cur);
            }
        } catch (Exception) { }
        return 0;
    }

    static Validation.UiTarget UiTarget(AutomationElement e, bool image) {
        var c = e.Current;
        var b = c.BoundingRectangle;
        int l = 0, top = 0, r = 0, bottom = 0;
        if (!b.IsEmpty) {
            l = (int)Math.Round(b.Left); top = (int)Math.Round(b.Top);
            r = (int)Math.Round(b.Right); bottom = (int)Math.Round(b.Bottom);
        }
        return new Validation.UiTarget {
            AutomationId = c.AutomationId, ProcessId = c.ProcessId,
            WindowHandle = image ? 0 : c.NativeWindowHandle,
            ParentWindowHandle = image ? UiaOwnerWindow(e) : 0,
            X = l, Y = top, W = Math.Max(0, r - l), H = Math.Max(0, bottom - top),
            IsImage = image, Visible = !c.IsOffscreen
        };
    }

    static string BoxText(int[] b) { return string.Join(",", b.Select(x => x.ToString(CI))); }
    static string BoxInts(Rectangle r) { return r.Left + "," + r.Top + "," + r.Right + "," + r.Bottom; }

    static int DpiFor(IntPtr h) {
        try {
            uint value = GetDpiForWindow(h);
            if (value >= 48 && value <= 960) return (int)value;
        } catch (EntryPointNotFoundException) { } catch (DllNotFoundException) { }
        using (var g = Graphics.FromHwnd(IntPtr.Zero)) return (int)Math.Round(g.DpiX);
    }

    static Channel PreviewRect(string id, string title, int index, int[] mainClient) {
        var found = root.FindAll(TreeScope.Descendants,
            new PropertyCondition(AutomationElement.AutomationIdProperty, id));
        Require(found.Count == 1, "vista previa no identificable: " + title);
        var u = UiTarget(found[0], true);
        Require(u.IsImage && u.AutomationId == id && u.ProcessId == pid &&
            u.ParentWindowHandle == hMain.ToInt32() && u.Visible,
            "vista previa no pertenece al panel: " + title);
        Require(Validation.UiPreview(u, id, pid, hMain.ToInt32(), mainClient),
            "vista previa recortada: " + title + " rect=" + u.X + "," + u.Y + "," +
            (u.X + u.W) + "," + (u.Y + u.H) + " panel=" + BoxText(mainClient));
        var rect = new Rectangle(u.X, u.Y, u.W, u.H);
        double canvasAspect = CanvasW / CanvasH;
        Require(Math.Abs(rect.Width - rect.Height * canvasAspect) <= 2.0,
            "vista previa recortada (lienzo): " + title + " rect=" + BoxInts(rect) +
            " aspecto=" + (rect.Width / (double)rect.Height).ToString("0.###", CI));
        var view = Validation.Measure(rect.Width, rect.Height, CanvasW, CanvasH, dpi,
            VideoAspect, 100, 0, 0, VideoAspect, true);
        return new Channel {
            Title = title, Key = index == 0 ? "prev-bg" : "prev-sub", Window = hMain,
            Capture = rect, Image = rect,
            Client = Rectangle.FromLTRB(mainClient[0], mainClient[1], mainClient[2], mainClient[3]),
            Preview = true, View = view
        };
    }

    static Channel VerifyOutput(IntPtr handle, string title, string windowId, string imageId, Rectangle client, string key) {
        Own(handle);
        Require(handle != hMain, "salida ambigua: " + title);
        var scope = AutomationElement.FromHandle(handle);
        var win = UiTarget(scope, false);
        Require(scope.Current.ControlType == ControlType.Window && scope.Current.Name == title &&
            win.AutomationId == windowId && win.ProcessId == pid &&
            win.WindowHandle == handle.ToInt32() && win.Visible,
            "salida no identificada: " + title);
        var images = scope.FindAll(TreeScope.Descendants,
            new AndCondition(new PropertyCondition(AutomationElement.AutomationIdProperty, imageId),
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Image)));
        Require(images.Count == 1, "imagen de salida no identificable: " + title);
        var img = UiTarget(images[0], true);
        int[] c = { client.Left, client.Top, client.Right, client.Bottom };
        Require(Validation.UiOutput(win, img, windowId, imageId, pid, handle.ToInt32(), c),
            "salida recortada o ambigua: " + title + " rect=" + img.X + "," + img.Y + "," +
            (img.X + img.W) + "," + (img.Y + img.H) + " cliente=" + BoxText(c));
        // Output windows must contain only the video image; timeline and controls
        // belong exclusively to the operator panel.
        int outputImages = 0, chromeControls = 0;
        foreach (AutomationElement e in scope.FindAll(TreeScope.Descendants, Condition.TrueCondition)) {
            var cur = e.Current;
            if (cur.ProcessId != pid) continue;
            if (cur.ControlType == ControlType.Image && cur.AutomationId == imageId) {
                outputImages++; continue;
            }
            chromeControls++;
        }
        Require(outputImages == 1 && chromeControls == 0,
            "interfaz o controles sobre salida: " + title + " imagenes=" + outputImages +
            " otros=" + chromeControls);
        var imageRect = new Rectangle(img.X, img.Y, img.W, img.H);
        var view = Validation.Measure(client.Width, client.Height, CanvasW, CanvasH, dpi,
            VideoAspect, 100, 0, 0, VideoAspect, false);
        double ex = client.Left + view.Canvas.X, ey = client.Top + view.Canvas.Y;
        double er = ex + view.Canvas.W, eb = ey + view.Canvas.H;
        Require(Math.Abs(imageRect.Left - ex) <= 2 && Math.Abs(imageRect.Top - ey) <= 2 &&
            Math.Abs(imageRect.Right - er) <= 2 && Math.Abs(imageRect.Bottom - eb) <= 2,
            "salida recortada o lienzo no coincide: " + title + " imagen=" + BoxInts(imageRect) +
            " lienzo=" + string.Format(CI, "{0:0.##},{1:0.##},{2:0.##},{3:0.##}", ex, ey, er, eb) +
            " cliente=" + BoxText(c));
        return new Channel {
            Title = title, Key = key, Window = handle, Capture = client, Image = imageRect,
            Client = client, Preview = false, View = view
        };
    }

    static Channel[] Geometry() {
        var main = Client(hMain);
        int[] mainClient = { main.Left, main.Top, main.Right, main.Bottom };
        string[] expected = { "PanelPreviewFondos", "PanelPreviewSubtitulos" };
        var panelIds = new List<string>();
        foreach (AutomationElement e in root.FindAll(TreeScope.Descendants,
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Image))) {
            var u = UiTarget(e, true);
            if (u.ProcessId != pid || !u.Visible) continue;
            if (u.ParentWindowHandle == hBg.ToInt32() || u.ParentWindowHandle == hSub.ToInt32()) continue;
            Require(u.ParentWindowHandle == hMain.ToInt32(), "imagen de ventana no identificada");
            if (u.W < 120 || u.H < 68) continue;
            Require(expected.Contains(u.AutomationId), "vista previa no identificada: " + u.AutomationId);
            panelIds.Add(u.AutomationId);
        }
        Require(panelIds.Count == 2 && panelIds.Distinct().Count() == 2 && expected.All(panelIds.Contains),
            "vistas previas ambiguas o ausentes");
        var bgPreview = PreviewRect("PanelPreviewFondos", "Fondos", 0, mainClient);
        var subPreview = PreviewRect("PanelPreviewSubtitulos", "Subtítulos", 1, mainClient);
        Require(bgPreview.Capture.Bottom <= subPreview.Capture.Top, "previews ambiguas");
        var outBgClient = Client(hBg); var outSubClient = Client(hSub);
        var outBg = VerifyOutput(hBg, "Fondos", "SalidaEnsayoFondos", "SalidaEnsayoFondosImagen", outBgClient, "out-bg");
        var outSub = VerifyOutput(hSub, "Subtítulos", "SalidaEnsayoSubtitulos", "SalidaEnsayoSubtitulosImagen", outSubClient, "out-sub");
        var channels = new[] { bgPreview, subPreview, outBg, outSub };
        for (int i = 0; i < 4; i++) {
            Require(Screen.PrimaryScreen.WorkingArea.Contains(channels[i].Capture), "imagen fuera de pantalla");
            for (int j = 0; j < i; j++)
                Require(!channels[i].Capture.IntersectsWith(channels[j].Capture), "solapamiento");
        }
        int[] a = { bgPreview.Capture.Left, bgPreview.Capture.Top, bgPreview.Capture.Right, bgPreview.Capture.Bottom };
        int[] b = { subPreview.Capture.Left, subPreview.Capture.Top, subPreview.Capture.Right, subPreview.Capture.Bottom };
        Require(Validation.UiDisjoint(a, b), "previews ambiguas");
        return channels;
    }

    static void Visible(IntPtr owner, Rectangle area) {
        Own(owner);
        bool found = false;
        EnumWindows(delegate(IntPtr window,IntPtr ignored) {
            if (window == owner) { found = true; return false; }
            if (!IsWindowVisible(window)) return true;
            RECT bounds;
            if (!GetWindowRect(window,out bounds)) return false;
            return !area.IntersectsWith(Rectangle.FromLTRB(bounds.L,bounds.T,bounds.R,bounds.B));
        },IntPtr.Zero);
        Require(found,"ventana oculta o imposible de verificar");
    }

    static Shot Capture(Rectangle rect) {
        using (var bmp = new Bitmap(rect.Width,rect.Height,PixelFormat.Format24bppRgb)) {
            using (var g = Graphics.FromImage(bmp))
                g.CopyFromScreen(rect.Location,Point.Empty,rect.Size,CopyPixelOperation.SourceCopy);
            var d = bmp.LockBits(new Rectangle(Point.Empty,rect.Size), ImageLockMode.ReadOnly,PixelFormat.Format24bppRgb);
            try {
                var s = new Shot {W=rect.Width,H=rect.Height,Stride=d.Stride,Data=new byte[d.Stride*rect.Height]};
                Marshal.Copy(d.Scan0,s.Data,0,s.Data.Length);
                Require(s.Valid, "captura invalida");
                return s;
            } finally { bmp.UnlockBits(d); }
        }
    }

    static SampleResult Sample() {
        var channels = Geometry();
        for (int i = 0; i < 4; i++) Visible(channels[i].Window, channels[i].Capture);
        // One full-screen snapshot: the four channel pixels come from the same
        // instant. This avoids sequential-capture skew; frame limits do not change.
        Rectangle screen = Screen.PrimaryScreen.Bounds;
        var shots = new Shot[4];
        var capturedAt = new DateTime[4];
        var elapsedMs = new long[4];
        var sw = Stopwatch.StartNew();
        DateTime snapshotAt;
        long snapshotMs;
        using (var bmp = new Bitmap(screen.Width, screen.Height, PixelFormat.Format24bppRgb)) {
            using (var g = Graphics.FromImage(bmp)) {
                snapshotAt = DateTime.UtcNow;
                g.CopyFromScreen(screen.Location, Point.Empty, screen.Size, CopyPixelOperation.SourceCopy);
                snapshotMs = sw.ElapsedMilliseconds;
            }
            var data = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height),
                ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
            try {
                for (int i = 0; i < 4; i++) {
                    Rectangle r = channels[i].Capture;
                    Require(screen.Contains(r), "captura fuera de pantalla");
                    int relX = r.X - screen.X, relY = r.Y - screen.Y;
                    var s = new Shot { W = r.Width, H = r.Height, Stride = r.Width * 3,
                        Data = new byte[r.Width * 3 * r.Height] };
                    for (int y = 0; y < r.Height; y++)
                        Marshal.Copy(IntPtr.Add(data.Scan0, (relY + y) * data.Stride + relX * 3),
                            s.Data, y * s.Stride, s.Stride);
                    Require(s.Valid, "captura invalida");
                    shots[i] = s;
                    capturedAt[i] = snapshotAt;
                    elapsedMs[i] = sw.ElapsedMilliseconds;
                }
            } finally { bmp.UnlockBits(data); }
        }
        var finishedAt = DateTime.UtcNow;
        for (int i = 0; i < 4; i++) Visible(channels[i].Window, channels[i].Capture);
        var after = Geometry();
        Require(after.Select(c => c.Capture).SequenceEqual(channels.Select(c => c.Capture)),
            "geometria cambio durante captura");
        var reports = new Validation.Report[4];
        for (int i = 0; i < 4; i++)
            reports[i] = Validation.Visual(shots[i], i % 2 == 1, seconds * 30, channels[i].View);
        return new SampleResult {
            Channels = channels, Shots = shots, CapturedAt = capturedAt, SnapshotAt = snapshotAt,
            SnapshotMs = snapshotMs, FinishedAt = finishedAt,
            ElapsedMs = elapsedMs, Reports = reports, Frames = reports.Select(r => r.Frame).ToArray()
        };
    }

    static byte[] Digest(string path) {
        Require((File.GetAttributes(path) & FileAttributes.ReparsePoint)==0, "enlace en evidencia");
        using (var sha = System.Security.Cryptography.SHA256.Create())
        using (var input = File.OpenRead(path)) return sha.ComputeHash(input);
    }

    static void SaveShot(string path, Shot s) {
        using (var bmp = new Bitmap(s.W,s.H,PixelFormat.Format24bppRgb)) {
            var data = bmp.LockBits(new Rectangle(0,0,s.W,s.H), ImageLockMode.WriteOnly,PixelFormat.Format24bppRgb);
            try {
                for (int y=0;y<s.H;y++)
                    Marshal.Copy(s.Data,y*s.Stride,IntPtr.Add(data.Scan0,y*data.Stride),s.W*3);
            } finally { bmp.UnlockBits(data); }
            using (var output = Create(path)) bmp.Save(output,ImageFormat.Png);
        }
    }

    static void Save(string tag, Shot[] shots) {
        for (int i=0; i<4; i++) {
            string path = PathFor(tag+"-"+Validation.Channels[i]+".png");
            SaveShot(path, shots[i]);
            images.Add(path,Digest(path));
        }
    }

    static string Stamp(DateTime t) { return t.ToString("HH:mm:ss.fff", CI); }

    static string GlobalRect(Channel c, Validation.GeoRect r) {
        return string.Format(CI, "{0:0.##},{1:0.##},{2:0.##},{3:0.##}",
            c.Capture.Left + r.X, c.Capture.Top + r.Y,
            c.Capture.Left + r.X + r.W, c.Capture.Top + r.Y + r.H);
    }

    static string DetailLine(int i, SampleResult s) {
        var c = s.Channels[i];
        var r = s.Reports[i];
        return string.Format(CI,
            "{0} preview={1} capture={2} image={3} client={4} canvas={5} video={6} at={7} ms={8} sides={9},{10},{11},{12} body={13} dense={14} outside={15} frame={16} error={17}",
            Validation.Channels[i], c.Preview, BoxInts(c.Capture), BoxInts(c.Image), BoxInts(c.Client),
            GlobalRect(c, c.View.Canvas), GlobalRect(c, c.View.Video), Stamp(s.CapturedAt[i]), s.ElapsedMs[i],
            r.Sides[0], r.Sides[1], r.Sides[2], r.Sides[3], r.Body, r.BorderDense, r.OutsideMax,
            r.Frame, r.Error);
    }

    static void AppendLine(string path, string line) {
        using (var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read))
        using (var writer = new StreamWriter(stream)) writer.WriteLine(line);
    }

    static void LogSample(string stage, SampleResult s, int clock, int target, bool playing, string path) {
        if (path == null) return;
        int spread = s.Frames.Max() - s.Frames.Min();
        AppendLine(path, string.Format(CI,
            "muestra stage={0} clock={1} target={2} playing={3} dpi={4} pid={5} snapshot={6} snapshot_ms={7} fin={8} spread={9}",
            stage, clock, target, playing, dpi, pid, Stamp(s.SnapshotAt), s.SnapshotMs,
            Stamp(s.FinishedAt), spread));
        for (int i = 0; i < 4; i++) AppendLine(path, "  " + DetailLine(i, s));
    }

    // Save the four synthetic captures and geometry diagnostics before throwing.
    // The folder is separate from the top-level PNG evidence of a PASS.
    static void SaveFailure(string tag, SampleResult s, string reason, int clock, int target, bool playing) {
        string safe = new string(tag.Select(ch => char.IsLetterOrDigit(ch) || ch == '-' || ch == '_' ? ch : '_').ToArray());
        if (safe.Length == 0) safe = "fallo";
        string folder = Path.Combine(directory, "fallo");
        if (!Directory.Exists(folder)) Directory.CreateDirectory(folder);
        Require((File.GetAttributes(folder) & FileAttributes.ReparsePoint) == 0, "carpeta de fallo sustituida");
        for (int i = 0; i < 4; i++)
            SaveShot(Path.Combine(folder, safe + "-" + Validation.Channels[i] + ".png"), s.Shots[i]);
        string detail = "FALLO " + reason + "\r\n" +
            string.Format(CI, "stage={0} clock={1} target={2} playing={3} dpi={4} pid={5} snapshot={6} snapshot_ms={7} fin={8}\r\n",
                safe, clock, target, playing, dpi, pid, Stamp(s.SnapshotAt), s.SnapshotMs, Stamp(s.FinishedAt)) +
            string.Join("\r\n", Enumerable.Range(0, 4).Select(i => DetailLine(i, s)).ToArray()) + "\r\n";
        using (var stream = Create(Path.Combine(folder, safe + ".txt")))
        using (var writer = new StreamWriter(stream)) writer.Write(detail);
    }

    static void Row(string section, int target, int clock, int[] frames, bool ok, string note) {
        string pixels = frames == null ? "na,na,na,na,na" :
            string.Join(",",frames)+","+(frames.Max()-frames.Min());
        string resources = "na,na,na";
        if (section == "recursos") {
            app.Refresh();
            resources = string.Format(CI,"{0:F1},{1:F1},{2:F2}",app.WorkingSet64/1048576.0,
                app.PrivateMemorySize64/1048576.0,app.TotalProcessorTime.TotalSeconds);
        }
        string line = string.Format(CI,"{0},{1},{2:F3},{3},{4},{5},{6},{7}",
            section,target,elapsed.Elapsed.TotalSeconds,clock,pixels,resources,ok?"si":"no",note);
        using (var output = new FileStream(csv,FileMode.Open,FileAccess.Write,FileShare.Read)) {
            output.Seek(0,SeekOrigin.End);
            using (var writer = new StreamWriter(output)) writer.WriteLine(line);
        }
        rows.Add(line);
        Console.WriteLine(line);
    }

    static void VerifyEvidence(string[] plan) {
        string[] actual = File.ReadAllLines(csv);
        Require(Validation.Csv(actual,plan,seconds) && rows.SequenceEqual(actual.Skip(1)), "CSV incompleto o alterado");
        Require(Validation.Images(plan, images.Keys.Select(x => Path.GetFileName(x)).ToArray(),
            Directory.GetFiles(directory,"*.png").Select(x => Path.GetFileName(x)).ToArray()), "evidencia PNG");
        foreach (var pair in images) {
            Require(pair.Value.SequenceEqual(Digest(pair.Key)), "PNG alterado");
            using (var png = new Bitmap(pair.Key)) Require(png.Width>=120 && png.Height>=68,"PNG incompleto");
        }
    }

    static void Jump(string section, int index, int target, bool reveal) {
        var sw = Stopwatch.StartNew();
        if (target == 0) Press("Inicio");
        else if (section=="final" && index==2) Press("+1 min");
        else Seek(target);
        if (reveal) Press("Quitar negro");
        long first = -1;
        int samples = 0;
        SampleResult last = null;
        string plog = preflightMode ? PathFor("preflight.txt") : null;
        while (sw.ElapsedMilliseconds < 8000) {
            var sample = Sample();
            last = sample;
            int[] f = sample.Frames;
            int clock = Clock();
            if (f.Any(x => x < 0)) {
                LogSample(section + "-" + index + "-fallo", sample, clock, target, false, plog);
                SaveFailure(section + "-" + index, sample,
                    "imagen indescifrable: clock=" + clock + " errores=" +
                    string.Join("/", sample.Reports.Select(r => r.Error).ToArray()), clock, target, false);
                Require(false, "imagen indescifrable");
            }
            if (Validation.Frames(f,target,clock,seconds,false)) {
                if (first<0) first=sw.ElapsedMilliseconds;
                samples++;
                if (Validation.Stable(first,sw.ElapsedMilliseconds,8000,samples,section=="salto"?500:600)) {
                    LogSample(section + "-" + index, sample, clock, target, false, plog);
                    Save(section+"-"+index, sample.Shots);
                    Row(section,target,clock,f,true,"primer_ms="+first+";estable_ms="+sw.ElapsedMilliseconds);
                    return;
                }
            } else if (first >= 0) {
                LogSample(section + "-" + index + "-fallo", sample, clock, target, false, plog);
                SaveFailure(section + "-" + index, sample,
                    "salto inestable: clock=" + clock + " frames=" + string.Join(",", f.Select(x => x.ToString(CI)).ToArray()),
                    clock, target, false);
                Require(false, "salto inestable");
            }
            Thread.Sleep(25);
        }
        if (last != null) {
            int fc = Clock();
            LogSample(section + "-" + index + "-fallo", last, fc, target, false, plog);
            SaveFailure(section + "-" + index, last, "salto a " + target + " tiempo agotado", fc, target, false);
        }
        throw new TimeoutException("salto a "+target);
    }

    static void DoJumps() {
        Press("Reproducir",20000);
        elapsed.Start();
        Thread.Sleep(1400);
        Press("Pausar");
        for (int i=0;i<Validation.JumpTargets.Length;i++) Jump("salto",i,Validation.JumpTargets[i],false);
    }

    static void DoPreflight() {
        string log = PathFor("preflight.txt");
        var bounds = Screen.PrimaryScreen.Bounds;
        using (var writer = new StreamWriter(Create(log)))
            writer.WriteLine(string.Format(CI, "ES-010C preflight pid={0} dpi={1} pantalla={2},{3},{4},{5}",
                pid, dpi, bounds.Left, bounds.Top, bounds.Right, bounds.Bottom));
        Geometry();
        Press("Reproducir", 20000);
        Thread.Sleep(700);
        var playing = Sample();
        int playingClock = Clock();
        LogSample("preflight-reproduciendo", playing, playingClock, -1, true, log);
        AppendLine(log, "salidas_ui=solo_imagen;controles=0;titulo_visible=False;guias=False");
        if (playing.Frames.Any(x => x < 0) || playing.Frames.Max() - playing.Frames.Min() > 1) {
            SaveFailure("preflight-reproduciendo", playing,
                "reproduccion frames=" + string.Join(",", playing.Frames.Select(x => x.ToString(CI)).ToArray()) +
                " clock=" + playingClock + " errores=" +
                string.Join("/", playing.Reports.Select(r => r.Error).ToArray()), playingClock, -1, true);
            Row("preflight-reproduciendo", 0, playingClock, playing.Frames, false, "reproduccion");
            Require(false, "preflight reproduccion");
        }
        Row("preflight-reproduciendo", 0, playingClock, playing.Frames, true, "reproduccion;sin_interfaz");
        Press("Pausar");
        Thread.Sleep(250);
        var paused = Sample();
        int pausedClock = Clock();
        LogSample("preflight-pausa", paused, pausedClock, -1, false, log);
        if (paused.Frames.Any(x => x < 0) || paused.Frames.Max() - paused.Frames.Min() > 1) {
            SaveFailure("preflight-pausa", paused,
                "pausa frames=" + string.Join(",", paused.Frames.Select(x => x.ToString(CI)).ToArray()) +
                " clock=" + pausedClock, pausedClock, -1, false);
            Row("preflight-pausa", 0, pausedClock, paused.Frames, false, "pausa");
            Require(false, "preflight pausa");
        }
        Row("preflight-pausa", 0, pausedClock, paused.Frames, true, "pausa;sin_desfase");
        Jump("salto", 0, 0, false);
        Jump("salto", 1, 15, false);
        Jump("salto", 2, 0, false);
        Press("Negro");
        Thread.Sleep(600);
        var black = Sample();
        int stamp = Clock();
        var views = black.Channels.Select(c => c.View).ToArray();
        bool valid = Validation.Black(black.Shots, stamp, seconds, views);
        LogSample("preflight-negro", black, stamp, 0, false, log);
        int a = black.Reports[0].Frame, b = black.Reports[1].Frame;
        int maxBg = Validation.MaxPixel(black.Shots[2]), maxSub = Validation.MaxPixel(black.Shots[3]);
        if (!valid) {
            SaveFailure("preflight-negro", black,
                "negro no verificado prev=" + a + "," + b + " max=" + maxBg + "," + maxSub + " clock=" + stamp,
                stamp, 0, false);
            Row("preflight-negro", 0, stamp, null, false, "negro");
            Require(false, "preflight negro");
        }
        Row("preflight-negro", 0, stamp, null, true,
            "prev_bg=" + a + ";prev_sub=" + b + ";max_bg=" + maxBg + ";max_sub=" + maxSub);
        Save("preflight-negro", black.Shots);
        Press("Quitar negro");
        Thread.Sleep(500);
        var returned = Sample();
        int returnClock = Clock();
        LogSample("preflight-retorno", returned, returnClock, 0, false, log);
        bool returnedOk = returned.Frames.All(v => v >= 0) &&
            Validation.Frames(returned.Frames, 0, returnClock, seconds, false);
        if (!returnedOk) {
            SaveFailure("preflight-retorno", returned,
                "retorno de negro clock=" + returnClock + " frames=" +
                string.Join(",", returned.Frames.Select(v => v.ToString(CI)).ToArray()), returnClock, 0, false);
            Row("preflight-retorno", 0, returnClock, returned.Frames, false, "retorno");
            Require(false, "preflight retorno");
        }
        Row("preflight-retorno", 0, returnClock, returned.Frames, true, "retorno");
    }

    static void DoLong(int duration) {
        Press("Reproducir",20000);
        elapsed.Start();
        int next=0, index=0;
        int[] points = Validation.Checkpoints(duration);
        while (elapsed.Elapsed.TotalSeconds < duration) {
            double t = elapsed.Elapsed.TotalSeconds;
            if (next < duration && t >= next) {
                int clock = Clock();
                bool ok = t-next <= 1 && clock >= 0 && Math.Abs(clock-next)<=1;
                Row("recursos",next,clock,null,ok,"muestra");
                Require(ok,"reloj o muestra tardia");
                next += 20;
            }
            if (index < points.Length && t >= points[index]) {
                int target = points[index++];
                var sample = Sample();
                int[] f = sample.Frames;
                int clock = Clock();
                bool ok = Validation.Frames(f,target,clock,seconds,true);
                if (!ok) {
                    SaveFailure("checkpoint-" + target, sample,
                        "checkpoint " + target + " clock=" + clock + " frames=" +
                        string.Join(",", f.Select(x => x.ToString(CI)).ToArray()) + " errores=" +
                        string.Join("/", sample.Reports.Select(r => r.Error).ToArray()), clock, target, true);
                    Row("checkpoint",target,clock,f,ok,"en_marcha");
                    Require(false, "checkpoint "+target);
                }
                Row("checkpoint",target,clock,f,ok,"en_marcha");
                Save("cp-"+target,sample.Shots);
            }
            Thread.Sleep(50);
        }
        Require(index == points.Length && next >= duration, "faltan checkpoints o recursos");
        bool ended = duration == seconds;
        if (ended) {
            var wait = Stopwatch.StartNew();
            while (wait.ElapsedMilliseconds < 5000 &&
                   (Button("Quitar negro")==null || Clock()!=seconds)) Thread.Sleep(100);
            Require(Button("Quitar negro")!=null && Clock()==seconds, "fin natural no confirmado");
        } else Press("Pausar");
        int[] targets = Validation.Finals(duration);
        for (int i=0;i<targets.Length;i++) Jump("final",i,targets[i],ended && i==0);
        Press("Negro");
        Thread.Sleep(600);
        var black = Sample();
        int stamp = Clock();
        var views = black.Channels.Select(c => c.View).ToArray();
        bool valid = Validation.Black(black.Shots,stamp,seconds,views);
        int a = black.Reports[0].Frame, b = black.Reports[1].Frame;
        int maxBg = Validation.MaxPixel(black.Shots[2]), maxSub = Validation.MaxPixel(black.Shots[3]);
        if (!valid) {
            SaveFailure("negro", black,
                "negro no verificado prev=" + a + "," + b + " max=" + maxBg + "," + maxSub + " clock=" + stamp,
                stamp, 0, false);
            Row("negro",0,stamp,null,valid,"prev_bg="+a+";prev_sub="+b+";max_bg="+maxBg+";max_sub="+maxSub);
            Require(false, "negro no verificado");
        }
        Row("negro",0,stamp,null,valid,"prev_bg="+a+";prev_sub="+b+";max_bg="+maxBg+";max_sub="+maxSub);
        Save("negro",black.Shots);
        Press("Quitar negro");
        Thread.Sleep(400);
        var returned = Sample();
        int returnClock = Clock();
        bool returnedOk = returned.Frames.All(v => v >= 0) &&
            Validation.Frames(returned.Frames,0,returnClock,seconds,false);
        if (!returnedOk) {
            SaveFailure("retorno-negro", returned,
                "retorno de negro clock=" + returnClock + " frames=" +
                string.Join(",", returned.Frames.Select(v => v.ToString(CI)).ToArray()),
                returnClock, 0, false);
            Require(false, "retorno de negro");
        }
    }
}
