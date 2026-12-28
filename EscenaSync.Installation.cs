using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Xml.Linq;
using Forms = System.Windows.Forms;

struct Frame {
    public string Binding;
    public double X, Y, Scale, Aspect;
    public int Width, Height;
    public static bool Valid(int[] ids, int count) {
        return ids[0] > 0 && ids[1] > 0 && ids.All(i => i >= 0 && i <= count)
            && ids.Where(i => i > 0).Distinct().Count() == ids.Count(i => i > 0);
    }
    public static Rect Fit(Rect box, double aspect) {
        double w = Math.Min(box.Width, box.Height * aspect), h = w / aspect;
        return new Rect(box.X + (box.Width-w)/2, box.Y + (box.Height-h)/2, w, h);
    }
    public void ResizeTo(int width,int height) {
        if (Width>0 && Height>0 && (Width!=width || Height!=height)) {
            X*=width/(double)Width; Y*=height/(double)Height;
        }
        Width=width; Height=height;
    }
    public Rect Bounds() {
        var r = Fit(new Rect(0,0,Width,Height), Aspect);
        double w = r.Width * Scale / 100, h = r.Height * Scale / 100;
        double dx = Math.Max(0,(Width-w)/2), dy = Math.Max(0,(Height-h)/2);
        X = Math.Max(-dx,Math.Min(dx,X)); Y = Math.Max(-dy,Math.Min(dy,Y));
        return new Rect(dx+X,dy+Y,w,h);
    }
    public XElement Xml() {
        return new XElement("salida",new XAttribute("destino",Binding??""),new XAttribute("x",X),new XAttribute("y",Y),
            new XAttribute("escala",Scale),new XAttribute("aspecto",Aspect),
            new XAttribute("ancho",Width),new XAttribute("alto",Height));
    }
    public static Frame[] Read(XElement root) {
        if (root == null) return new Frame[3];
        var a = root.Elements("salida").Select(e => new Frame {
            Binding=(string)e.Attribute("destino"), X=(double)e.Attribute("x"), Y=(double)e.Attribute("y"), Scale=(double)e.Attribute("escala"),
            Aspect=(double)e.Attribute("aspecto"), Width=(int)e.Attribute("ancho"), Height=(int)e.Attribute("alto")
        }).ToArray();
        if (a.Length != 3 || a.Any(f => !(Math.Abs(f.X)<=100000 && Math.Abs(f.Y)<=100000 &&
            ((f.Width==0 && f.Height==0 && f.Scale==0 && f.Aspect==0) ||
            (f.Width>0 && f.Height>0 && f.Scale>=5 && f.Scale<=100 && f.Aspect>0 && f.Aspect<1000))))) throw new FormatException();
        return a;
    }
    public DrawingImage Render(DrawingImage video, bool guides) {
        var g = new DrawingGroup();
        Rect r = Bounds();
        using (var d = g.Open()) {
            d.DrawRectangle(Brushes.Black,null,new Rect(0,0,Width,Height));
            d.DrawImage(video, Fit(r,video.Width/video.Height));
            if (guides) {
                double t = Math.Min(Math.Min(r.Width,r.Height)/12,Math.Max(2,Width/500.0));
                r.Inflate(-t,-t);
                d.DrawRectangle(null,new Pen(Theme.Text,t),r);
                var p = new Pen(Brushes.Orange,2*t);
                double l = Math.Min(r.Width,r.Height)*.12;
                foreach (int x in new[]{-1,1}) foreach(int y in new[]{-1,1}) {
                    Point c = new Point(x>0?r.Left:r.Right,y>0?r.Top:r.Bottom);
                    d.DrawLine(p,c,c+new Vector(l*x,0)); d.DrawLine(p,c,c+new Vector(0,l*y));
                }
                var mid = new Point(r.X+r.Width/2,r.Y+r.Height/2);
                d.DrawLine(p,mid-new Vector(l,0),mid+new Vector(l,0));
                d.DrawLine(p,mid-new Vector(0,l),mid+new Vector(0,l));
            }
        }
        return new DrawingImage(g);
    }
}

sealed class Act {
    // La identidad no depende de la posición en la lista; la versión cambia con sus archivos.
    public string Id = Guid.NewGuid().ToString("N");
    public int Version = 1;
    public string Name = "";
    public string Background = "";
    public string Subtitles = "";
    public string Status = "";
    public string Fondo { get { return Background; } set { Background = value; } }
    public string Subtitulos { get { return Subtitles; } set { Subtitles = value; } }
    public override string ToString() {
        string title = string.IsNullOrWhiteSpace(Name) ? "Acto" : Name;
        return string.IsNullOrEmpty(Status) ? title : title + " · " + Status;
    }
}

sealed partial class Panel {
    Frame[] frames = new Frame[3];
    string[] candidate;
    bool committing, aspectChanged;
    Window editor;
    int guideOutput=-1;
    readonly Image sample = new Image { Height=180, Stretch=Stretch.Uniform };
    XElement Profile() { return new XElement("perfil",frames.Select(f=>f.Xml())); }

    [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
    struct Device {
        public int size;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] public string name;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string description;
        public int flags;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string id;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string key;
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern bool EnumDisplayDevices(string name,int index,ref Device device,int flags);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(System.Drawing.Point point,int flags);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr monitor,int type,out uint x,out uint y);
    static string MonitorKey(Forms.Screen s) {
        var device = new Device { size=Marshal.SizeOf(typeof(Device)) };
        string id = EnumDisplayDevices(s.DeviceName,0,ref device,1) ? device.id : "";
        uint x,y;
        try {
            if (GetDpiForMonitor(MonitorFromPoint(s.Bounds.Location,0),0,out x,out y)==0)
                return id+"@"+x+"x"+y;
        } catch (DllNotFoundException) {} catch (EntryPointNotFoundException) {}
        return id+"@?";
    }
    [StructLayout(LayoutKind.Sequential)] struct Area { public int left,top,right,bottom; }
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out Area r);
    readonly Dictionary<Output,System.Drawing.Rectangle> lockedRects = new Dictionary<Output,System.Drawing.Rectangle>();
    Forms.Screen Assigned(int i) { return screens[new[]{center,side1,side2}[i].SelectedIndex-1]; }
    bool OperatorScreen(Forms.Screen s) {
        IntPtr h=new WindowInteropHelper(this).Handle;
        return h==IntPtr.Zero ? s.Primary : Forms.Screen.FromHandle(h).DeviceName==s.DeviceName;
    }
    bool SafeDestinations() {
        if (preparedTopology==null) return true;
        try { return Signature(Forms.Screen.AllScreens)==preparedTopology && Placed(); }
        catch (System.ComponentModel.Win32Exception) { return false; }
    }
    bool Placed() {
        if (previewSession) return true;
        for (int i=0;i<outputs.Count;i++) {
            if (OperatorScreen(Assigned(i))) return false;
            IntPtr h=new WindowInteropHelper(outputs[i]).Handle;
            Area r;
            if (h==IntPtr.Zero || !GetWindowRect(h,out r) || r.right<=r.left || r.bottom<=r.top) return false;
            System.Drawing.Rectangle locked;
            if (lockedRects.TryGetValue(outputs[i],out locked) &&
                (r.left!=locked.X || r.top!=locked.Y || r.right!=locked.Right || r.bottom!=locked.Bottom)) return false;
        }
        return true;
    }
    System.Drawing.Rectangle OutputBounds(int i) {
        if (previewSession) return new System.Drawing.Rectangle(0,0,400,218);
        if (i>=0 && i<outputs.Count) {
            IntPtr h=new WindowInteropHelper(outputs[i]).Handle;
            Area r;
            if (h!=IntPtr.Zero && GetWindowRect(h,out r) && r.right>r.left && r.bottom>r.top)
                return new System.Drawing.Rectangle(r.left,r.top,r.right-r.left,r.bottom-r.top);
        }
        return Assigned(i).Bounds;
    }
    void DrawFrames(int selected) {
        for(int i=0;i<outputs.Count;i++) {
            var v=i==0?mainImage:sideImage;
            var b=OutputBounds(i);
            Frame f=frames[i];
            if (!previewSession) f.Binding=Destination(i);
            if (f.Scale==0) { f.Scale=100; f.Aspect=v.Width/v.Height; }
            if (editor==null && selected<0 && Math.Abs(f.Aspect-v.Width/v.Height)>.001) aspectChanged=true;
            if (!previewSession) f.ResizeTo(b.Width,b.Height);
            else if (f.Width==0) { f.Width=b.Width; f.Height=b.Height; }
            var image=f.Render(v,i==selected);
            frames[i]=f;
            outputs[i].Display(image);
            if(i==0) bgPreviewImage.Source=image;
            if(i==1 || i==selected) subPreviewImage.Source=image;
            if(i==selected) sample.Source=image;
        }
    }

    void PositionPreviewOutput(Output w,int i) {
        w.WindowStartupLocation=WindowStartupLocation.Manual;
        if (IsVisible) w.Owner=this;
        double panelWidth=ActualWidth>0?ActualWidth:1380;
        w.Width=Math.Min(400,Math.Max(OutputGeometry.MinWidth,(panelWidth-54)/2));
        w.Height=218;
        double baseLeft=double.IsNaN(Left)?0:Left, baseTop=double.IsNaN(Top)?0:Top;
        double l=baseLeft+20+i*(w.Width+12), t=baseTop+54;
        var wa=Forms.Screen.PrimaryScreen.WorkingArea;
        l=Math.Max(wa.Left,Math.Min(l,wa.Right-w.Width));
        t=Math.Max(wa.Top,Math.Min(t,wa.Bottom-w.Height));
        w.Left=l; w.Top=t;
    }
    void OnOutputBoundsChanged() {
        if (!previewSession && Ready) { DrawFrames(-1); ApplyBlack(); }
        UpdateVisualState();
    }
    void FitOutputs() {
        if (outputs.Count==0) return;
        if (running || outputs.Any(o=>!o.Adjustable)) {
            status.Text=previewSession || mode==PanelMode.Operation ? "Use «Ajustar salidas» y pause la reproducción para encajar las salidas." : "Pause la reproducción para encajar las salidas.";
            UpdateVisualState();
            return;
        }
        try {
            if (previewSession) {
                for (int i=0;i<outputs.Count;i++) PositionPreviewOutput(outputs[i],i);
            } else {
                for (int i=0;i<outputs.Count;i++) {
                    var s=Assigned(i);
                    if (OperatorScreen(s)) throw new InvalidOperationException("La pantalla asignada está reservada para el panel.");
                    outputs[i].Place(s);
                }
            }
            if (!previewSession && Ready) { DrawFrames(-1); ApplyBlack(); }
            status.Text=previewSession ? "Ventanas de ensayo encajadas en tamaño pequeño." : "Salidas encajadas a pantalla completa en su pantalla asignada.";
            UpdateVisualState();
        } catch(Exception ex) {
            status.Text="No se pudieron encajar las salidas: "+ex.Message;
            UpdateVisualState();
        }
    }

    Window Dialog(string title,StackPanel content) {
        return new Window { Title=title, WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Width=490, SizeToContent=SizeToContent.Height, Background=Theme.Canvas, Foreground=Theme.Text,
            FontFamily=Theme.FontUi, FontSize=14, Content=content, ResizeMode=ResizeMode.NoResize };
    }
    Button ActionButton(StackPanel row,string label,Action action) {
        var b=Theme.SecondaryButton(label,IconArrow);
        b.Padding=new Thickness(7,4,7,4); b.Margin=new Thickness(2);
        b.Click+=delegate { action(); }; row.Children.Add(b); return b;
    }
    partial void InspectDialog(Window dialog, ref bool handled);
    bool ShowEditor(Window w) {
        bool handled=false;
        InspectDialog(w,ref handled);
        if (handled) return false;
        w.Owner=this;
        return w.ShowDialog()==true;
    }
    void ReplaceAct() {
        if(!Ready || running || pendingSeek || probe!=null || recovering) { MessageBox.Show(this,"Prepare ambos videos y pause antes de cambiar de acto."); return; }
        var pane=new StackPanel { Margin=new Thickness(20) };
        var w=Dialog("Reemplazar videos",pane);
        var paths=new[]{background.Text,subtitles.Text};
        pane.Children.Add(new TextBlock { Text="Nuevo acto · se conservan las pantallas y los ajustes",Foreground=Theme.Amber });
        for(int i=0;i<2;i++) {
            int k=i;
            var label=new TextBlock { Foreground=Theme.Text, Text=paths[i], TextTrimming=TextTrimming.CharacterEllipsis, Margin=new Thickness(4) };
            ActionButton(pane,i==0?"Elegir fondo":"Elegir subtítulos",delegate {
                var pick=new Microsoft.Win32.OpenFileDialog { Filter="Video MP4|*.mp4" };
                if(pick.ShowDialog(w)==true) label.Text=paths[k]=pick.FileName;
            });
            pane.Children.Add(label);
        }
        var row=new StackPanel { Orientation=Orientation.Horizontal };
        pane.Children.Add(row);
        ActionButton(row,"Preparar acto",delegate {
            try { LocalVideo(paths[0],"fondo"); LocalVideo(paths[1],"subtítulos"); }
            catch(Exception ex) { MessageBox.Show(w,ex.Message); return; }
            w.DialogResult=true;
        });
        ActionButton(row,"Cancelar",w.Close);
        int rev=generation;
        if(ShowEditor(w) && rev==generation && Ready) BeginAct(paths);
    }

    void AddAct() {
        var act = new Act { Name = "Acto " + (acts.Count + 1) };
        if (EditActDialog(act)) { acts.Add(act); SelectForPlay(act); }
    }
    void DuplicateSelectedAct() {
        if (selectedAct == null || !acts.Contains(selectedAct) || ActsBusy()) return;
        var copy = new Act { Name = selectedAct.Name + " (copia)", Background = selectedAct.Background,
            Subtitles = selectedAct.Subtitles };
        acts.Insert(acts.IndexOf(selectedAct) + 1, copy);
        SelectForPlay(copy);
    }
    void EditSelectedAct() {
        if (selectedAct == null || !acts.Contains(selectedAct) || ActsBusy()) return;
        var act = selectedAct;
        if (!EditActDialog(act)) return;
        SelectForPlay(act);
        if (act == currentAct && CurrentIsStale())
            status.Text = "El acto actual cambió. Se conserva la versión preparada hasta que prepare la nueva.";
    }
    // Mientras se comprueba, prepara o recupera un par, la lista no se toca.
    bool ActsBusy() {
        bool busy = pendingAct != null || probe != null || fallback != null || recovering || pendingSeek;
        if (busy) status.Text = "Espere a que termine el cambio de acto antes de modificar la lista.";
        return busy;
    }
    bool CurrentIsStale() {
        return currentAct != null && preparedBg != null &&
            (currentAct.Background != preparedBg || currentAct.Subtitles != preparedSubs);
    }
    bool EditActDialog(Act act) {
        var pane = new StackPanel { Margin = new Thickness(20) };
        var w = Dialog("Acto", pane);
        pane.Children.Add(Theme.Txt("Nombre", 11, Theme.Text2));
        var nameBox = new TextBox { Text = act.Name, Margin = new Thickness(0, 2, 0, 8) };
        pane.Children.Add(nameBox);
        pane.Children.Add(Theme.Txt("Video de fondos", 11, Theme.Text2));
        var bgPath = act.Background ?? "";
        var bgLabel = new TextBlock { Text = bgPath, Foreground = Theme.Text, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(4, 2, 4, 4) };
        pane.Children.Add(bgLabel);
        ActionButton(pane, "Elegir fondo", delegate {
            var pick = new Microsoft.Win32.OpenFileDialog { Filter = "Video MP4 (*.mp4)|*.mp4", CheckFileExists = true };
            if (pick.ShowDialog(w) == true) { bgPath = pick.FileName; bgLabel.Text = bgPath; }
        });
        pane.Children.Add(Theme.Txt("Video de subtítulos", 11, Theme.Text2));
        var subPath = act.Subtitles ?? "";
        var subLabel = new TextBlock { Text = subPath, Foreground = Theme.Text, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(4, 2, 4, 4) };
        pane.Children.Add(subLabel);
        ActionButton(pane, "Elegir subtítulos", delegate {
            var pick = new Microsoft.Win32.OpenFileDialog { Filter = "Video MP4 (*.mp4)|*.mp4", CheckFileExists = true };
            if (pick.ShowDialog(w) == true) { subPath = pick.FileName; subLabel.Text = subPath; }
        });
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        pane.Children.Add(row);
        ActionButton(row, "Guardar", delegate {
            try { LocalVideo(bgPath, "fondo"); LocalVideo(subPath, "subtítulos"); }
            catch (Exception ex) { MessageBox.Show(w, ex.Message); return; }
            w.DialogResult = true;
        });
        ActionButton(row, "Cancelar", w.Close).IsCancel = true;
        int rev = generation;
        if (ShowEditor(w) && rev == generation) {
            act.Name = string.IsNullOrWhiteSpace(nameBox.Text) ? act.Name : nameBox.Text.Trim();
            if (act.Background != bgPath || act.Subtitles != subPath) act.Version++;
            act.Background = bgPath;
            act.Subtitles = subPath;
            return true;
        }
        return false;
    }
    void RemoveSelectedAct() {
        if (selectedAct == null || !acts.Contains(selectedAct) || ActsBusy()) return;
        if (selectedAct == currentAct) {
            status.Text = "No se puede quitar el acto preparado. Prepare otro acto primero.";
            UpdateVisualState();
            return;
        }
        int at = acts.IndexOf(selectedAct);
        acts.RemoveAt(at);
        if (acts.Count == 0) targetAct = selectedAct = null;
        else SelectForPlay(currentAct ?? acts[Math.Min(at, acts.Count - 1)]);
    }
    void MoveSelectedAct(int delta) {
        if (selectedAct == null || !acts.Contains(selectedAct) || ActsBusy()) return;
        int from = acts.IndexOf(selectedAct), target = from + delta;
        if (target < 0 || target >= acts.Count) return;
        acts.RemoveAt(from);
        acts.Insert(target, selectedAct);
    }
    Act NextAct() {
        int at = currentAct == null ? -1 : acts.IndexOf(currentAct);
        return at + 1 < acts.Count ? acts[at + 1] : null;
    }
    Act targetAct, autoStart;
    void SelectForPlay(Act act) {
        if (act == null) return;
        if (probe != null || fallback != null || (clock != null && !Ready)) return;
        targetAct = selectedAct = act;
        // Cambiar los campos no debe desmontar las salidas ni tocar los relojes.
        committing = true;
        try { background.Text = act.Background; subtitles.Text = act.Subtitles; }
        finally { committing = false; }
        status.Text = running ? "La reproducción continúa. Pause y pulse Reproducir para cambiar de acto."
            : "Seleccionado: " + act.Name;
        try { LocalVideo(act.Background, "fondo"); LocalVideo(act.Subtitles, "subtítulos"); }
        catch (Exception ex) { status.Text = "Acto incompleto: " + ex.Message; }
    }
    bool CheckAct(Act act) {
        try {
            if (!acts.Contains(act) || background.Text != act.Background || subtitles.Text != act.Subtitles)
                throw new InvalidOperationException("Vuelva a seleccionar el acto.");
            string a = LocalVideo(act.Background, "fondo"), b = LocalVideo(act.Subtitles, "subtítulos");
            if (currentAct != act || CurrentIsStale()) {
                if (pendingSeek || pendingAct != null || fallback != null)
                    throw new InvalidOperationException("Espere a que termine la operación.");
                pendingAct = autoStart = act;
                BeginAct(new[] { a, b });
                if (probe == null && pendingAct != null) {
                    pendingAct = autoStart = null;
                    throw new InvalidOperationException("Compruebe las salidas.");
                }
                return false;
            }
            if (bg.Clock == null || sub.Clock == null || bg.Clock.Timeline.Source != new Uri(a) ||
                sub.Clock.Timeline.Source != new Uri(b) || duration <= 0 || subtitlesDuration <= 0)
                throw new InvalidOperationException("Los dos videos no coinciden con el acto. Prepare nuevamente.");
            return true;
        } catch (Exception ex) {
            status.Text = "Reproducción bloqueada. " + ex.Message;
            UpdateVisualState(); Notify(status.Text, "Lista de actos"); return false;
        }
    }
    void PrepareNextAct() {
        if (!Ready && clock == null) { status.Text = "Prepare primero un montaje antes de preparar el siguiente acto."; UpdateVisualState(); return; }
        if (ActsBusy()) { UpdateVisualState(); return; }
        // El seleccionado, salvo que ya sea el preparado sin cambios; entonces, el siguiente.
        var act = selectedAct != null && acts.Contains(selectedAct) ? selectedAct : null;
        if (act == null || act == currentAct && !CurrentIsStale()) act = NextAct();
        if (act == null) {
            status.Text = "No hay siguiente acto en la lista.";
            UpdateVisualState();
            return;
        }
        try { LocalVideo(act.Background, "fondo"); LocalVideo(act.Subtitles, "subtítulos"); }
        catch (Exception ex) { status.Text = "No se pudo preparar el acto: " + ex.Message; UpdateVisualState(); return; }
        pendingAct = act;
        BeginAct(new[] { act.Background, act.Subtitles });
        if (probe == null && fallback == null && pendingAct == act) {
            // BeginAct se negó sin avisar (por ejemplo, reproduciendo): nada queda pendiente.
            pendingAct = null;
            status.Text = "No se preparó nada: pause la reproducción y compruebe las salidas.";
        }
        UpdateVisualState();
    }
    void RefreshActList() {
        if (actListBox == null) return;
        if (acts.Count == 0) acts.Add(new Act { Name = "Acto 1" });
        if (selectedAct == null || !acts.Contains(selectedAct))
            selectedAct = currentAct != null && acts.Contains(currentAct) ? currentAct : acts[0];
        var next = NextAct();
        for (int i = 0; i < acts.Count; i++) {
            var a = acts[i];
            if (a == currentAct)
                a.Status = !Ready ? "Actual, sin preparar" : CurrentIsStale() ? "Preparado (versión anterior)" :
                    running ? "En reproducción" : "Preparado";
            else if (a == pendingAct) a.Status = "Preparando";
            else a.Status = currentAct != null && a == next ? "Siguiente" : "Pendiente";
            if (string.IsNullOrWhiteSpace(a.Name)) a.Name = "Acto " + (i + 1);
        }
        // Se llama en cada tic del reloj: la lista solo se rehace si algo visible cambió.
        string shown = string.Join("\n", acts.Select(a => a.Id + "|" + a));
        updatingActList = true;
        if (shown != shownActs || !actListBox.Items.Cast<object>().SequenceEqual(acts)) {
            actListBox.Items.Clear();
            foreach (var a in acts) actListBox.Items.Add(a);
            shownActs = shown;
        }
        if (!ReferenceEquals(actListBox.SelectedItem, selectedAct)) actListBox.SelectedItem = selectedAct;
        updatingActList = false;
        if (actsStatus != null)
            actsStatus.Text = (targetAct == null ? "Directo" : "Seleccionado: " + targetAct.Name) + " · " + (!Ready || currentAct == null ? "sin acto preparado" :
                (running ? "En reproducción: " : "Preparado: ") + currentAct.Name);
    }
    // Solo crea el primer acto o rellena el único vacío. Nunca pisa archivos de otro.
    void EnsureActs() {
        if (acts.Count == 0) acts.Add(new Act { Name = "Acto 1" });
        if (acts.Count == 1 && currentAct == null && acts[0].Background.Length == 0 && acts[0].Subtitles.Length == 0) {
            acts[0].Background = background.Text;
            acts[0].Subtitles = subtitles.Text;
        }
    }
    // Tras preparar los archivos de los campos o «Reemplazar videos»: a qué acto corresponden.
    // Un par nuevo es otro acto; nunca se escribe sobre los archivos de uno existente.
    void BindCurrent() {
        EnsureActs();
        Func<Act, bool> same = a => a.Background == background.Text && a.Subtitles == subtitles.Text;
        var match = currentAct != null && same(currentAct) ? currentAct : acts.FirstOrDefault(same);
        if (targetAct != null && acts.Contains(targetAct) && same(targetAct)) match = targetAct;
        if (match != null) currentAct = match;
        else if (currentAct == null || background.Text != preparedBg || subtitles.Text != preparedSubs) {
            var act = new Act { Name = "Acto " + (acts.Count + 1), Background = background.Text, Subtitles = subtitles.Text };
            acts.Insert(currentAct == null ? acts.Count : acts.IndexOf(currentAct) + 1, act);
            currentAct = selectedAct = act;
        }
    }

    void Calibrate() {
        if(!Ready || running || pendingSeek || atEnd || !SafeDestinations()) {
            MessageBox.Show(this,"Prepare las salidas o pruebe en ventanas. En Operación, pause o vuelva a Inicio y regrese a Preparación."); return;
        }
        bool oldBlack=isBlack, applied=false;
        var old=(Frame[])frames.Clone();
        var pane=new StackPanel { Margin=new Thickness(16) };
        var w=editor=Dialog("Calibrar",pane);
        var role=new ComboBox { Height=30, ItemsSource=outputs.Count==2 ?
            new[]{"Centro","Subtítulos compartidos"} : new[]{"Centro","Lateral 1","Lateral 2"}, SelectedIndex=0 };
        pane.Children.Add(role);
        pane.Children.Add(new TextBlock { Foreground=Theme.Text2,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,6,0,6),
            Text=outputs.Count==2 ? "Con splitter ambos proyectores comparten ajuste. Para separarlos use salidas independientes o ajuste cada proyector físicamente." : "Ajuste independiente por pantalla. El video conserva su proporción." });
        pane.Children.Add(sample);
        var info=new TextBlock { Foreground=Theme.Text2,Margin=new Thickness(0,6,0,6) };
        pane.Children.Add(info);
        int index=0;
        bool updating=false;
        var sliders=new Slider[3];
        Action refresh=delegate {
            updating=true;
            guideOutput=isBlack?-1:index;
            DrawFrames(guideOutput);
            ApplyBlack();
            var f=frames[index];
            if(isBlack) sample.Source=index==0?bgPreviewImage.Source:subPreviewImage.Source;
            var r=f.Bounds();
            info.Text=string.Format("{0} × {1} px   ·   X {2:0.#}   Y {3:0.#}   ·   {4:0.#}%  {5}",f.Width,f.Height,f.X,f.Y,f.Scale,isBlack?"· NEGRO":"");
            sliders[0].Maximum=Math.Max(0,(f.Width-r.Width)/2);
            sliders[1].Maximum=Math.Max(0,(f.Height-r.Height)/2);
            sliders[0].Minimum=-sliders[0].Maximum; sliders[1].Minimum=-sliders[1].Maximum;
            sliders[0].Value=f.X; sliders[1].Value=f.Y; sliders[2].Value=f.Scale;
            updating=false;
        };
        for(int i=0;i<3;i++) {
            int k=i;
            var row=new StackPanel { Orientation=Orientation.Horizontal };
            pane.Children.Add(row);
            row.Children.Add(new TextBlock { Foreground=Theme.Text,Text=new[]{"X (px)","Y (px)","Escala %"}[i],Width=78 });
            var s=sliders[i]=new Slider { Width=340, Minimum=i==2?5:0, Maximum=100, SmallChange=i==2?.1:1 };
            row.Children.Add(s);
            s.ValueChanged+=delegate {
                if(updating) return;
                if(k==0) frames[index].X=s.Value;
                if(k==1) frames[index].Y=s.Value;
                if(k==2) frames[index].Scale=s.Value;
                refresh();
            };
        }
        role.SelectionChanged+=delegate { index=role.SelectedIndex; refresh(); };
        var edits=new StackPanel { Orientation=Orientation.Horizontal };
        pane.Children.Add(edits);
        ActionButton(edits,"Centrar",delegate { frames[index].X=frames[index].Y=0; refresh(); });
        ActionButton(edits,"Restablecer",delegate { frames[index]=new Frame(); refresh(); });
        ActionButton(edits,"Copiar a todas",delegate {
            var f=frames[index];
            for(int i=0;i<outputs.Count;i++) {
                frames[i].X=f.X*frames[i].Width/f.Width; frames[i].Y=f.Y*frames[i].Height/f.Height;
                frames[i].Scale=f.Scale; frames[i].Aspect=f.Aspect;
            }
            refresh();
        });
        var actions=new StackPanel { Orientation=Orientation.Horizontal };
        pane.Children.Add(actions);
        ActionButton(actions,"Ver guías",delegate { SetBlack(false); refresh(); });
        ActionButton(actions,"Negro",delegate { oldBlack=true; SetBlack(true); refresh(); });
        ActionButton(actions,"Aplicar",delegate { applied=true; w.Close(); });
        ActionButton(actions,"Cancelar",w.Close).IsCancel=true;
        int rev=generation;
        refresh();
        try { ShowEditor(w); }
        finally {
            guideOutput=-1; editor=null; pane.Children.Remove(sample); sample.Source=null;
            if(!applied) frames=old;
            if(rev==generation && Ready) { SetBlack(oldBlack); DrawFrames(-1); }
        }
    }
}
