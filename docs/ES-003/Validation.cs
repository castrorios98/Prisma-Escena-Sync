using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Linq;
using System.Globalization;

using System.Linq;

// No window, process, file or clock access. Tested with synthetic BGR frames.
static class Validation {
    public sealed class Shot {
        public int W, H, Stride;
        public byte[] Data;
        public bool Valid {
            get { return W >= 120 && H >= 68 && W <= 8192 && H <= 8192 &&
                Stride >= W * 3 && Stride <= W * 3 + 3 && Data != null && Data.Length == H * Stride; }
        }
    }

    static bool Marker(Shot s, int x, int y, bool sub) {
        int i = y * s.Stride + x * 3;
        int b = s.Data[i], g = s.Data[i+1], r = s.Data[i+2];
        return sub ? r > 130 && b > 130 && g < 95 : g > 130 && r < 95 && b < 95;
    }

    public struct GeoRect {
        public double X, Y, W, H;
        public GeoRect(double x, double y, double w, double h) { X=x; Y=y; W=w; H=h; }
        public string Text() {
            return string.Format(CultureInfo.InvariantCulture, "{0:0.##},{1:0.##},{2:0.##},{3:0.##}", X, Y, X+W, Y+H);
        }
    }

    public sealed class VideoView {
        public int ShotW, ShotH;
        public double Dpi;
        public GeoRect Canvas;
        public GeoRect Video;
    }

    public sealed class Report {
        public int Frame = -1;
        public int[] Sides = new int[4];
        public int Body;
        public int BorderDense;
        public int OutsideMax;
        public string Error = "";
    }

    public static GeoRect Fit(GeoRect box, double aspect) {
        if (!(aspect > 0) || !(box.W > 0) || !(box.H > 0))
            return new GeoRect(box.X, box.Y, 0, 0);
        double w = Math.Min(box.W, box.H * aspect), h = w / aspect;
        return new GeoRect(box.X + (box.W - w) / 2, box.Y + (box.H - h) / 2, w, h);
    }

    // Same bounds as Frame.Bounds(): fit the calibration canvas, apply scale and
    // clamped offset. Coordinates are device-independent pixels converted by DPI.
    public static GeoRect FrameBounds(double width, double height, double aspect,
        double scale, double x, double y) {
        GeoRect r = Fit(new GeoRect(0, 0, width, height), aspect);
        double w = r.W * scale / 100.0, h = r.H * scale / 100.0;
        double dx = Math.Max(0, (width - w) / 2), dy = Math.Max(0, (height - h) / 2);
        x = Math.Max(-dx, Math.Min(dx, x));
        y = Math.Max(-dy, Math.Min(dy, y));
        return new GeoRect(dx + x, dy + y, w, h);
    }

    // Compute the exact effective video rectangle in the captured shot. There are
    // two Uniform fits: Frame.Render inside its calibration canvas, and the WPF
    // Image (Stretch.Uniform) inside its layout slot. For previews the captured
    // image bound is already the rendered canvas; for outputs the shot is the full
    // client rectangle. DPI scales the DIP calibration values to physical pixels.
    public static VideoView Measure(int shotW, int shotH, double canvasW, double canvasH,
        double dpi, double frameAspect, double scale, double x, double y,
        double videoAspect, bool canvasCaptured) {
        var view = new VideoView {
            ShotW = shotW, ShotH = shotH, Dpi = dpi,
            Canvas = new GeoRect(0, 0, 0, 0), Video = new GeoRect(0, 0, 0, 0)
        };
        if (shotW <= 0 || shotH <= 0 || canvasW <= 0 || canvasH <= 0 ||
            !(dpi > 0) || !(frameAspect > 0) || !(scale > 0) || !(videoAspect > 0)) return view;
        double k = dpi / 96.0, cw = canvasW * k, ch = canvasH * k;
        GeoRect canvas = canvasCaptured ? new GeoRect(0, 0, shotW, shotH) :
            Fit(new GeoRect(0, 0, shotW, shotH), cw / ch);
        GeoRect frame = FrameBounds(cw, ch, frameAspect, scale, x * k, y * k);
        GeoRect inCanvas = Fit(frame, videoAspect);
        double sx = canvas.W / cw, sy = canvas.H / ch;
        view.Canvas = canvas;
        view.Video = new GeoRect(canvas.X + inCanvas.X * sx, canvas.Y + inCanvas.Y * sy,
            inCanvas.W * sx, inCanvas.H * sy);
        return view;
    }

    // ClipGen uses Uniform, 1920x1080 with a 24px frame (12px bottom).
    // Require all four sides and interior content, not a bright label or a single pixel.
    public static Report Inspect(Shot s, bool sub, int limit, VideoView view) {
        var report = new Report();
        if (s == null || !s.Valid) { report.Error = "captura"; return report; }
        GeoRect v = view == null ?
            Fit(new GeoRect(0, 0, s.W, s.H), 1920.0 / 1080.0) : view.Video;
        if (!(v.W > 0) || !(v.H > 0) || v.X < -0.51 || v.Y < -0.51 ||
            v.X + v.W > s.W + 0.51 || v.Y + v.H > s.H + 0.51) {
            report.Error = "recorte"; return report;
        }
        double sx = v.W / 1920.0, sy = v.H / 1080.0;
        Func<int,int> X = x => (int)Math.Floor(v.X + x * sx);
        Func<int,int> Y = y => (int)Math.Floor(v.Y + y * sy);
        Func<int,int,bool> Inside = (x, y) => x >= 0 && y >= 0 && x < s.W && y < s.H;
        int[] sides = report.Sides;
        int body = 0;
        for (int j = 1; j <= 20; j++) {
            int x = X(90 * j), y = Y(48 * j);
            if (!Inside(x, Y(12)) || !Inside(x, Y(1074)) ||
                !Inside(X(12), y) || !Inside(X(1908), y)) {
                report.Error = "recorte"; return report;
            }
            if (Marker(s, x, Y(12), sub)) sides[0]++;
            if (Marker(s, x, Y(1074), sub)) sides[1]++;
            if (Marker(s, X(12), y, sub)) sides[2]++;
            if (Marker(s, X(1908), y, sub)) sides[3]++;
            for (int k = 1; k <= 10; k++) {
                int by = Y(92 * k);
                if (!Inside(x, by)) { report.Error = "recorte"; return report; }
                int i = by * s.Stride + x * 3;
                int b = s.Data[i], g = s.Data[i+1], r = s.Data[i+2];
                if (b >= 25 && b <= 155 && b > g && b > r && g >= 8 &&
                    (sub ? r >= g - 3 : g > r + 4)) body++;
            }
        }
        report.Body = body;
        if (sides.Min() < 13) { report.Error = "borde"; return report; }
        if (body < 95) { report.Error = "interior"; return report; }
        int frame = 0;
        for (int bit = 0; bit < 20; bit++) {
            int mx = X(48 + bit * 96), my = Y(1020);
            if (mx - 3 < 0 || mx + 5 >= s.W || my < 0 || my >= s.H) {
                report.Error = "marcador"; return report;
            }
            int i = my * s.Stride + mx * 3;
            int low = 255, high = 0;
            for (int j = -3; j <= 5; j++) {
                low = Math.Min(low, (int)s.Data[i + j]);
                high = Math.Max(high, (int)s.Data[i + j]);
            }
            if (low >= 180) frame |= 1 << bit;
            else if (high > 75) { report.Error = "marcador"; return report; }
        }
        if (frame >= limit) { report.Error = "limite"; return report; }
        report.Frame = frame;
        report.Error = "ok";
        return report;
    }

    public static int Decode(Shot s, bool sub, int limit, VideoView view) {
        return Inspect(s, sub, limit, view).Frame;
    }

    public static int Decode(Shot s, bool sub, int limit) {
        return Decode(s, sub, limit, null);
    }

    // Visual overlay check during playback: the whole synthetic marker border must
    // be intact (48 samples per side) and every pixel outside the effective video
    // rectangle (bars/letterbox) must be black. Overlaid controls, clock, title,
    // time bars or an unexpected guide break one of these conditions.
    public static Report Visual(Shot s, bool sub, int limit, VideoView view) {
        Report report = Inspect(s, sub, limit, view);
        if (report.Frame < 0) return report;
        GeoRect v = view == null ?
            Fit(new GeoRect(0, 0, s.W, s.H), 1920.0 / 1080.0) : view.Video;
        int dense = 0, total = 0;
        for (int j = 0; j < 48; j++) {
            int x = (int)Math.Floor(v.X + (36 + 1848.0 * j / 47.0) * v.W / 1920.0);
            int yTop = (int)Math.Floor(v.Y + 12 * v.H / 1080.0);
            int yBot = (int)Math.Floor(v.Y + 1074 * v.H / 1080.0);
            int y = (int)Math.Floor(v.Y + (36 + 1008.0 * j / 47.0) * v.H / 1080.0);
            int xLeft = (int)Math.Floor(v.X + 12 * v.W / 1920.0);
            int xRight = (int)Math.Floor(v.X + 1908 * v.W / 1920.0);
            if (x < 0 || x >= s.W || y < 0 || y >= s.H ||
                xLeft < 0 || xRight >= s.W || yTop < 0 || yBot >= s.H) {
                report.Frame = -1; report.Error = "recorte"; return report;
            }
            total += 4;
            if (Marker(s, x, yTop, sub)) dense++;
            if (Marker(s, x, yBot, sub)) dense++;
            if (Marker(s, xLeft, y, sub)) dense++;
            if (Marker(s, xRight, y, sub)) dense++;
        }
        report.BorderDense = dense;
        int max = 0;
        for (int y = 0; y < s.H; y++) {
            double py = y + 0.5;
            for (int x = 0; x < s.W; x++) {
                double px = x + 0.5;
                if (px >= v.X - 1 && px <= v.X + v.W + 1 &&
                    py >= v.Y - 1 && py <= v.Y + v.H + 1) continue;
                int i = y * s.Stride + x * 3;
                max = Math.Max(max, Math.Max((int)s.Data[i],
                    Math.Max((int)s.Data[i+1], (int)s.Data[i+2])));
            }
        }
        report.OutsideMax = max;
        if (dense < total) { report.Frame = -1; report.Error = "bordes"; return report; }
        if (max >= 8) { report.Frame = -1; report.Error = "interfaz"; return report; }
        return report;
    }

    public static int MaxPixel(Shot s) {
        if (s == null || !s.Valid) return -1;
        int max = 0;
        for (int y = 0; y < s.H; y++)
            for (int x = 0; x < s.W * 3; x++)
                max = Math.Max(max, (int)s.Data[y * s.Stride + x]);
        return max;
    }

    public static bool Frames(int[] f, int second, int clock, int seconds, bool playing) {
        if (f == null || f.Length != 4 || second < 0 || second >= seconds ||
            clock < 0 || clock >= seconds || Math.Abs(clock - second) > (playing ? 1 : 0)) return false;
        return f.All(n => n >= 0 && n < seconds * 30 &&
            Math.Abs(n - second * 30) <= (playing ? 45 : 2)) && f.Max() - f.Min() <= 1;
    }

    public static bool Black(Shot[] shots, int clock, int seconds) {
        return Black(shots, clock, seconds, null);
    }

    public static bool Black(Shot[] shots, int clock, int seconds, VideoView[] views) {
        if (shots == null || shots.Length != 4 || clock != 0 ||
            (views != null && views.Length != 4)) return false;
        int a = Decode(shots[0], false, seconds*30, views == null ? null : views[0]);
        int b = Decode(shots[1], true, seconds*30, views == null ? null : views[1]);
        // This checks every pixel of the captured output (the full client, not just
        // the effective video rectangle).
        int x = MaxPixel(shots[2]), y = MaxPixel(shots[3]);
        return a >= 0 && b >= 0 && a <= 2 && b <= 2 && Math.Abs(a-b) <= 1 &&
               x >= 0 && x < 8 && y >= 0 && y < 8;
    }

    public static bool Plain(string path, FileAttributes attributes, int links) {
        return links == 1 && (attributes & FileAttributes.ReparsePoint) == 0 &&
            path != null && System.Text.RegularExpressions.Regex.IsMatch(path,
                @"^[a-zA-Z]:\\[^/:*?""<>|\r\n]+$") &&
            path.Substring(3).Split('\\').All(p => p.Length > 0 && !p.EndsWith(".") && !p.EndsWith(" "));
    }

    public static bool Distinct(params string[] paths) {
        return paths.All(p => Plain(p,FileAttributes.Normal,1)) &&
            paths.Distinct(StringComparer.OrdinalIgnoreCase).Count() == paths.Length;
    }

    static bool Duration(XElement node,int seconds) {
        decimal value;
        return decimal.TryParse((string)node.Attribute("duration"),NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture,out value) && Math.Abs(value-seconds)<=0.04m;
    }

    public static bool Probe(int exit, string xml, bool sub, int seconds) {
        if (exit!=0 || string.IsNullOrEmpty(xml) || xml.Length>65536 ||
            (seconds!=120 && seconds!=2730)) return false;
        try {
            var settings = new System.Xml.XmlReaderSettings {
                DtdProcessing=System.Xml.DtdProcessing.Prohibit, XmlResolver=null
            };
            XElement root;
            using (var reader=System.Xml.XmlReader.Create(new StringReader(xml),settings))
                root=XElement.Load(reader);
            if (root.Name!="ffprobe") return false;
            var streams=root.Elements("streams").Single().Elements("stream").ToArray();
            var format=root.Elements("format").Single();
            if (format.Elements().Count()!=1) return false;
            var tags=format.Elements("tags").Single();
            if (tags.Elements().Count()!=1) return false;
            var tag=tags.Elements("tag").Single();
            var tagAttributes=tag.Attributes().ToArray();
            if (tagAttributes.Length!=2 ||
                tagAttributes.Any(a => a.Name!="key" && a.Name!="value") ||
                (string)tag.Attribute("key")!="comment") return false;
            var video=streams.Single(t => (string)t.Attribute("codec_type")=="video");
            if (streams.Length!=(sub?1:2) || (!sub && !streams.Any(t =>
                (string)t.Attribute("codec_type")=="audio" && (string)t.Attribute("codec_name")=="aac")))
                return false;
            return (string)tag.Attribute("value")=="ES006-v1-"+(sub?"subtitulos":"fondo") &&
                (string)video.Attribute("codec_name")=="h264" &&
                (string)video.Attribute("width")=="1920" && (string)video.Attribute("height")=="1080" &&
                (string)video.Attribute("avg_frame_rate")=="30/1" &&
                (string)video.Attribute("r_frame_rate")=="30/1" &&
                (string)video.Attribute("nb_frames")==(seconds*30).ToString(CultureInfo.InvariantCulture) &&
                Duration(video,seconds) && Duration(format,seconds);
        } catch (System.Xml.XmlException) { return false; }
          catch (InvalidOperationException) { return false; }
    }

    public sealed class UiTarget {
        public string AutomationId;
        public int ProcessId, WindowHandle, ParentWindowHandle;
        public int X, Y, W, H;
        public bool IsImage, Visible;
    }

    static bool UiInside(int[] outer, UiTarget t) {
        return outer != null && outer.Length == 4 && t.W >= 0 && t.H >= 0 &&
            outer[2] > outer[0] && outer[3] > outer[1] &&
            t.X >= outer[0] && t.Y >= outer[1] &&
            t.X + t.W <= outer[2] && t.Y + t.H <= outer[3];
    }

    public static bool UiPreview(UiTarget t, string id, int pid, int mainWindow, int[] mainClient) {
        return t != null && t.IsImage && t.Visible && t.AutomationId == id &&
            t.ProcessId == pid && t.ParentWindowHandle == mainWindow &&
            t.W >= 120 && t.H >= 68 && UiInside(mainClient, t);
    }

    public static bool UiOutput(UiTarget window, UiTarget image, string windowId, string imageId,
        int pid, int hwnd, int[] client) {
        return window != null && image != null && !window.IsImage && window.Visible &&
            window.AutomationId == windowId && window.ProcessId == pid &&
            window.WindowHandle == hwnd &&
            image.IsImage && image.Visible && image.AutomationId == imageId &&
            image.ProcessId == pid && image.ParentWindowHandle == hwnd &&
            UiInside(client, image);
    }

    public static bool UiDisjoint(int[] a, int[] b) {
        return a != null && b != null && a.Length == 4 && b.Length == 4 &&
            (a[2] <= b[0] || b[2] <= a[0] || a[3] <= b[1] || b[3] <= a[1]);
    }

    public static bool Closed(bool identity, bool sent, bool exited, bool forced, bool alive, int code) {
        return identity && sent && exited && !forced && !alive && code == 0;
    }

    public static readonly int[] JumpTargets = {75,15,45,5,60,0};
    public static int[] Checkpoints(int duration) {
        return duration == 25 ? new[] {0,15,24} : new[] {0,600,1200,1800,2400};
    }
    public static int[] Finals(int duration) {
        return duration == 25 ? new[] {20,10,70,0} : new[] {2100,2040,2100,0};
    }

    public static string[] Plan(int duration, bool jumps) {
        var plan = new List<string>();
        if (jumps) {
            foreach (int t in JumpTargets) plan.Add("salto:"+t);
        } else {
            for (int t=0; t<duration; t++) {
                if (t%20==0) plan.Add("recursos:"+t);
                if (Checkpoints(duration).Contains(t)) plan.Add("checkpoint:"+t);
            }
            foreach (int t in Finals(duration)) plan.Add("final:"+t);
            plan.Add("negro:0");
        }
        plan.Add("cierre:0");
        return plan.ToArray();
    }

    public static readonly string[] Channels = {"prev-bg","prev-sub","out-bg","out-sub"};
    public static bool Images(string[] plan,string[] saved,string[] present) {
        var expected = new HashSet<string>(StringComparer.Ordinal);
        int index=0;
        foreach (string row in plan) {
            string[] parts=row.Split(':');
            if (parts[0]=="cierre" || parts[0]=="recursos") continue;
            string tag=parts[0]=="checkpoint" ? "cp-"+parts[1] :
                parts[0]=="negro" ? "negro" : parts[0]+"-"+index++;
            foreach (string channel in Channels) expected.Add(tag+"-"+channel+".png");
        }
        return expected.Count>0 && saved.Length==expected.Count && present.Length==expected.Count
            && expected.SetEquals(saved) && expected.SetEquals(present);
    }

    public const string Header = "seccion,objetivo_s,tiempo_s_objetivo,tiempo_reloj_s,prev_fondo,prev_sub,out_fondo,out_sub,desv_entre_canales_cuadros,working_set_mb,private_mb,cpu_s,ok,notas";
    public static bool Csv(string[] lines, string[] expected, int seconds) {
        if (lines == null || expected == null || expected.Length == 0 ||
            lines.Length != expected.Length + 1 || lines[0] != Header) return false;
        for (int n = 0; n < expected.Length; n++) {
            if (lines[n+1] == null) return false;
            string[] cells = lines[n+1].Split(',');
            if (cells.Length != 14 || cells[12] != "si" || cells[13] == "" ||
                cells[0] + ":" + cells[1] != expected[n]) return false;
            bool video = cells[0] == "salto" || cells[0] == "checkpoint" || cells[0] == "final";
            for (int i = 1; i <= 11; i++) {
                if ((i >= 4 && i <= 8 && !video) || (i >= 9 && cells[0] != "recursos")) {
                    if (cells[i] != "na") return false;
                    continue;
                }
                double number;
                if (!double.TryParse(cells[i], NumberStyles.Float, CultureInfo.InvariantCulture, out number)
                    || double.IsNaN(number) || double.IsInfinity(number) || number < 0) return false;
            }
            if (video) {
                int[] values = new int[7];
                for (int k=0;k<values.Length;k++) {
                    int col=k==0 ? 1 : k+2;
                    if (!int.TryParse(cells[col],NumberStyles.None,CultureInfo.InvariantCulture,out values[k]))
                        return false;
                }
                var frames = values.Skip(2).Take(4).ToArray();
                if (values[6]!=frames.Max()-frames.Min() ||
                    !Frames(frames,values[0],values[1],seconds,cells[0]=="checkpoint"))
                    return false;
            }
        }
        return true;
    }

    public static bool Stable(long start, long now, long timeout, int samples, int hold) {
        return start >= 0 && now < timeout && samples >= 3 && now - start >= hold;
    }
}
