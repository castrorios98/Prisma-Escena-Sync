using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using System.Xml.Linq;
using Forms=System.Windows.Forms;

sealed partial class Panel {
    sealed class Snapshot {
        public TimeSpan Position;
        public bool Black, End, Started, Muted;
        public double Length, SubLength;
        public int Count;
        public string Error;
    }
    Snapshot fallback;
    bool recovering;
    DateTime recoveryDeadline;
    int recoverySamples;
    MediaPlayer probe;
    readonly DispatcherTimer limit=new DispatcherTimer { Interval=TimeSpan.FromSeconds(15) };
    EventHandler limitHandler;
    partial void ObserveNotice(string message,ref bool handled);
    void Notify(string message,string caption) {
        bool handled=false;
        ObserveNotice(message,ref handled);
        if (!handled && !closing) MessageBox.Show(this,message,caption);
    }
    void BeginAct(string[] paths) {
        if (!Ready || running || pendingSeek || editor!=null || probe!=null || fallback!=null || !SafeDestinations()) return;
        try {
            var pair=new[]{LocalVideo(paths[0],"fondo"),LocalVideo(paths[1],"subtítulos")};
            IsEnabled=false;
            status.Text="Comprobando ambos archivos. El acto actual permanece en pausa.";
            UpdateVisualState();
            ProbeFile(pair,0);
        } catch(Exception ex) { Reject(ex.Message); }
    }
    void CancelProbe() {
        limit.Stop();
        if (limitHandler!=null) limit.Tick-=limitHandler;
        limitHandler=null;
        var p=probe; probe=null;
        if (p!=null) p.Close();
    }
    void Reject(string reason) {
        CancelProbe();
        pendingAct=autoStart=null;
        IsEnabled=true;
        status.Text="Cambio cancelado. "+reason;
        UpdateVisualState();
        Notify(status.Text,"Reemplazar videos");
    }
    // A single muted, clockless probe at a time. No changes to the paused group.
    void ProbeFile(string[] pair,int i) {
        var p=probe=new MediaPlayer { IsMuted=true, Volume=0 };
        limitHandler=delegate { if (probe==p) Reject("Tiempo de apertura agotado."); };
        limit.Tick+=limitHandler;
        p.MediaFailed+=delegate { if (probe==p) Reject("El decodificador rechazó "+Path.GetFileName(pair[i])); };
        p.MediaOpened+=delegate {
            if (probe!=p) return;
            if (!p.HasVideo || p.NaturalVideoWidth<=0 || p.NaturalVideoHeight<=0 ||
                !p.NaturalDuration.HasTimeSpan || p.NaturalDuration.TimeSpan<=TimeSpan.Zero) {
                Reject("Video o duración inválida."); return;
            }
            Dispatcher.BeginInvoke(new Action(delegate {
                if (probe!=p) return;
                CancelProbe();
                if (!SafeDestinations()) { Fail(UiFailure.Disconnected,"Revise las pantallas."); LoadScreens(); return; }
                if (i==0) {
                    try { ProbeFile(pair,1); } catch(Exception ex) { Reject(ex.Message); }
                    return;
                }
                var saved=new Snapshot { Position=TimeSpan.FromSeconds(Current),Black=isBlack,
                    End=atEnd,Started=uiStarted,Muted=mute.IsChecked==true,Count=outputs.Count,
                    Length=duration,SubLength=subtitlesDuration };
                if (!atEnd && clock.CurrentTime.HasValue) saved.Position=clock.CurrentTime.Value;
                SetBlack(true);
                Prepare(previewSession,pair,saved);
            }));
        };
        limit.Start();
        p.Open(new Uri(pair[i]));
    }
    void FinishTransition() {
        fallback=null; recovering=false; pendingAct=null; IsEnabled=true;
    }
    void VerifyRecovery() {
        if (!SafeDestinations()) { Fail(UiFailure.Disconnected,"Revise las pantallas."); LoadScreens(); return; }
        var saved=fallback;
        if (DateTime.UtcNow>=recoveryDeadline) {
            StopInBlack("No se confirmó la pausa anterior. Detenido en negro."); return;
        }
        if (!clock.IsPaused || !clock.CurrentTime.HasValue ||
            Math.Abs((clock.CurrentTime.Value-saved.Position).TotalMilliseconds)>1 ||
            bg.Clock==null || sub.Clock==null || !sub.IsMuted || bg.IsMuted!=saved.Muted) {
            recoverySamples=0;
            if (clock.IsPaused) SeekClocks(saved.Position);
            return;
        }
        if (++recoverySamples<3) return;
        stablePosition=saved.Position.TotalSeconds;
        atEnd=saved.End; uiStarted=saved.Started;
        internalSeek=true; seek.Maximum=duration; seek.Value=stablePosition; internalSeek=false;
        UpdatePosition(stablePosition);
        FinishTransition();
        SetBlack(saved.Black); RefreshControls();
        status.Text=saved.Error+" Ambos archivos anteriores se abrieron y el reloj está en pausa en "+Stamp(stablePosition)+". Verifique la imagen.";
        UpdateVisualState(); Notify(status.Text,"Cambio cancelado");
    }
    void StopInBlack(string reason) {
        pendingFailure=UiFailure.File; failureMessage=reason;
        Reset(reason,null,true);
        Notify(reason,"Cambio detenido");
    }

    string Destination(int i) {
        var s=Assigned(i);
        return Signature(new[]{s});
    }
    bool ConfirmBindings() {
        var copy=(Frame[])frames.Clone();
        var roles=new[]{center,side1,side2};
        for(int i=0;i<3;i++) {
            if (roles[i].SelectedIndex<=0 || copy[i].Scale==0) continue;
            string id=Destination(i);
            if (copy[i].Binding==id && !MonitorKey(Assigned(i)).StartsWith("@")) continue;
            string role=new[]{"Centro","Lateral 1","Lateral 2"}[i];
            var answer=MessageBox.Show(this,role+" · pantalla "+roles[i].SelectedIndex+
                ". El destino cambió o el perfil no identifica el monitor. ¿Reutilizar su ajuste? Pulse «No» para restablecer solo este rol o «Cancelar» para conservar el montaje.",
                "Confirmar calibración",MessageBoxButton.YesNoCancel,MessageBoxImage.Warning,MessageBoxResult.Cancel);
            if (answer==MessageBoxResult.Cancel) return false;
            if (answer==MessageBoxResult.No) copy[i]=new Frame();
            else copy[i].Binding=id;
        }
        frames=copy;
        return true;
    }
    static XElement ReadProfile(string path) {
        var root=XElement.Load(path);
        if (root.Name!="montaje" || root.Element("fondo")==null || root.Element("subtitulos")==null)
            throw new InvalidDataException("Montaje ilegible.");
        Frame.Read(root.Element("perfil"));
        if (root.Element("silencio")!=null) System.Xml.XmlConvert.ToBoolean(root.Element("silencio").Value);
        return root;
    }
    static void AtomicSave(string path,XElement data,Action beforeReplace=null) {
        string guarded=IsTestMode()?ValidateTestConfig(path,true):null;
        string backupPath=path+".bak";
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        bool own=false;
        try {
            using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                own=true;
                data.Save(file);
                file.Flush(true);
            }
            ReadProfile(temp);
            if (beforeReplace!=null) beforeReplace();
            if (guarded!=null) ValidateTestConfig(path,true);
            if (File.Exists(path)) {
                ReadProfile(path);
                if (guarded!=null) ValidateTestConfig(path,true);
                File.Replace(temp,path,backupPath);
            } else {
                if (guarded!=null) ValidateTestConfig(path,true);
                File.Move(temp,path);
            }
            own=false;
            if (guarded!=null) ownedConfigs[guarded]=CaptureOwned(guarded);
        } finally { if (own) File.Delete(temp); }
    }
}
