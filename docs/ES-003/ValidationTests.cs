using System;
using System.Linq;
using Shot = Validation.Shot;

static class ValidationTests {
    static int count;
    static void Check(bool ok,string test) {
        if (!ok) throw new Exception(test);
        count++;
    }
    static Shot Frame(bool sub,int frame,bool body) {
        var s = new Shot { W=320,H=180,Stride=960,Data=new byte[180*960] };
        for (int y=0;y<s.H;y++) for (int x=0;x<s.W;x++) {
            int i=y*s.Stride+3*x;
            if (x<4 || x>=316 || y<4 || y>=178) {
                s.Data[i]=s.Data[i+2]=(byte)(sub?255:0);
                s.Data[i+1]=(byte)(sub?0:255);
            } else if (y>=164 && y<177) {
                if ((frame & (1 << (x/16)))!=0) s.Data[i]=s.Data[i+1]=s.Data[i+2]=255;
            } else if (body) {
                s.Data[i]=(byte)(sub?48:44); s.Data[i+1]=(byte)(sub?20:30); s.Data[i+2]=(byte)(sub?26:14);
            }
        }
        return s;
    }

    static Shot ViewShot(Validation.VideoView v, bool sub, int frame, bool body) {
        int W = v.ShotW, H = v.ShotH;
        var s = new Shot { W=W, H=H, Stride=W*3, Data=new byte[W*3*H] };
        var r = v.Video;
        for (int y=0; y<H; y++) for (int x=0; x<W; x++) {
            double vx = ((x + 0.5) - r.X) / r.W * 1920.0;
            double vy = ((y + 0.5) - r.Y) / r.H * 1080.0;
            int b = 0, g = 0, rr = 0;
            if (vx >= 0 && vx < 1920 && vy >= 0 && vy < 1080) {
                bool border = vx < 24 || vx >= 1896 || vy < 24 || vy >= 1068;
                if (border) {
                    if (sub) { b = 255; g = 0; rr = 255; } else { b = 0; g = 255; rr = 0; }
                } else if (vy >= 980 && vy < 1060) {
                    int bit = (int)Math.Floor(vx / 96.0);
                    int value = (bit >= 0 && bit < 20 && ((frame >> bit) & 1) != 0) ? 255 : 0;
                    b = g = rr = value;
                } else if (body) {
                    if (sub) { b = 48; g = 20; rr = 26; } else { b = 44; g = 30; rr = 14; }
                }
            }
            int i = y * s.Stride + x * 3;
            s.Data[i] = (byte)b; s.Data[i+1] = (byte)g; s.Data[i+2] = (byte)rr;
        }
        return s;
    }

    static Shot ViewShot(Validation.VideoView v, bool sub, int frame) {
        return ViewShot(v, sub, frame, true);
    }

    static void EraseBorder(Shot s, Validation.VideoView v, int side) {
        var r = v.Video;
        for (int y=0; y<s.H; y++) for (int x=0; x<s.W; x++) {
            double vx = ((x + 0.5) - r.X) / r.W * 1920.0;
            double vy = ((y + 0.5) - r.Y) / r.H * 1080.0;
            if (vx < 0 || vx >= 1920 || vy < 0 || vy >= 1080) continue;
            bool erase = side == 0 ? vy < 24 : side == 1 ? vy >= 1068 :
                side == 2 ? vx < 24 : vx >= 1896;
            if (!erase) continue;
            int i = y * s.Stride + x * 3;
            s.Data[i] = s.Data[i+1] = s.Data[i+2] = 0;
        }
    }

    static void EraseTopRange(Shot s, Validation.VideoView v, double from, double to) {
        var r = v.Video;
        for (int y=0; y<s.H; y++) for (int x=0; x<s.W; x++) {
            double vx = ((x + 0.5) - r.X) / r.W * 1920.0;
            double vy = ((y + 0.5) - r.Y) / r.H * 1080.0;
            if (vx < from || vx > to || vy < 0 || vy >= 24) continue;
            int i = y * s.Stride + x * 3;
            s.Data[i] = s.Data[i+1] = s.Data[i+2] = 0;
        }
    }

    static void CorruptMarker(Shot s, Validation.VideoView v, int bit) {
        int x = (int)Math.Floor(v.Video.X + (48 + bit * 96) * v.Video.W / 1920.0);
        int y = (int)Math.Floor(v.Video.Y + 1020 * v.Video.H / 1080.0);
        for (int dx = -3; dx <= 5; dx++) {
            int i = y * s.Stride + (x + dx) * 3;
            s.Data[i] = s.Data[i+1] = s.Data[i+2] = 128;
        }
    }

    static Shot CropShot(Shot s, int w, int h) {
        var c = new Shot { W=w, H=h, Stride=w*3, Data=new byte[w*3*h] };
        for (int y=0; y<h; y++)
            Array.Copy(s.Data, y * s.Stride, c.Data, y * c.Stride, w * 3);
        return c;
    }

    static int Main() {
        try { Run(); return 0; }
        catch(Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
    }
    static void Run() {
        // Real ffprobe 6.1.1 XML, captured from the preserved 120 s clips.
        string xml=@"<?xml version=""1.0"" encoding=""UTF-8""?>
<ffprobe>
    <programs>
    </programs>

    <streams>
        <stream index=""0"" codec_name=""h264"" codec_type=""video"" width=""1920"" height=""1080"" r_frame_rate=""30/1"" avg_frame_rate=""30/1"" duration=""120.000000"" nb_frames=""3600""/>
        <stream index=""1"" codec_name=""aac"" codec_type=""audio"" r_frame_rate=""0/0"" avg_frame_rate=""0/0"" duration=""120.000000"" nb_frames=""5626""/>
    </streams>

    <format duration=""120.000000"">
        <tags>
            <tag key=""comment"" value=""ES006-v1-fondo""/>
        </tags>
    </format>
</ffprobe>";
        string side=@"<?xml version=""1.0"" encoding=""UTF-8""?>
<ffprobe>
    <programs>
    </programs>

    <streams>
        <stream index=""0"" codec_name=""h264"" codec_type=""video"" width=""1920"" height=""1080"" r_frame_rate=""30/1"" avg_frame_rate=""30/1"" duration=""120.000000"" nb_frames=""3600""/>
    </streams>

    <format duration=""120.000000"">
        <tags>
            <tag key=""comment"" value=""ES006-v1-subtitulos""/>
        </tags>
    </format>
</ffprobe>";
        string tagElement="<tag key=\"comment\" value=\"ES006-v1-fondo\"/>";
        Check(Validation.Probe(0,xml,false,120),"probe good");
        Check(Validation.Probe(0,side,true,120),"probe side");
        Check(!Validation.Probe(1,xml,false,120),"probe failed");
        Check(!Validation.Probe(0,null,false,120),"probe missing");
        Check(!Validation.Probe(0,"<ffprobe",false,120),"probe malformed");
        Check(!Validation.Probe(0,side,false,120),"no audio");
        Check(!Validation.Probe(0,xml.Replace("v1-fondo","v1-subtitulos"),true,120),"second audio");
        Check(!Validation.Probe(0,xml.Replace("v1-fondo","other"),false,120),"wrong role");
        Check(!Validation.Probe(0,xml,false,2730),"wrong profile");
        Check(!Validation.Probe(0,xml.Replace("120.000000","119.950000"),false,120),"duration");
        Check(!Validation.Probe(0,xml.Replace("30/1","30000/1001"),false,120),"fps");
        Check(!Validation.Probe(0,xml.Replace("1920","960"),false,120),"width");
        Check(!Validation.Probe(0,xml.Replace("3600","3599"),false,120),"frame count");
        Check(!Validation.Probe(0,xml.Replace("<tags>","").Replace("</tags>",""),false,120),"direct tag");
        Check(!Validation.Probe(0,xml.Replace("<tags>","").Replace("</tags>","").Replace(tagElement,""),false,120),"missing tags");
        Check(!Validation.Probe(0,xml.Replace(tagElement,""),false,120),"empty tags");
        Check(!Validation.Probe(0,xml.Replace("<tags>","<tags>"+tagElement+"</tags><tags>"),false,120),"duplicate tags");
        Check(!Validation.Probe(0,xml.Replace(tagElement,tagElement+tagElement),false,120),"duplicate comment");
        Check(!Validation.Probe(0,xml.Replace(tagElement,tagElement+"<tag key=\"title\" value=\"x\"/>"),false,120),"extra tag");
        Check(!Validation.Probe(0,xml.Replace("key=\"comment\" ",""),false,120),"missing key");
        Check(!Validation.Probe(0,xml.Replace(" value=\"ES006-v1-fondo\"",""),false,120),"missing value");
        Check(!Validation.Probe(0,xml.Replace("key=\"comment\"","key=\"title\""),false,120),"wrong key");
        Check(!Validation.Probe(0,xml.Replace(tagElement,tagElement.Replace("/>"," extra=\"x\"/>")),false,120),"extra attribute");
        Check(!Validation.Probe(0,xml.Replace("</ffprobe>","<format duration=\"120.000000\"><tags>"+tagElement+"</tags></format></ffprobe>"),false,120),"duplicate format");
        Check(!Validation.Probe(0,xml.Replace("ffprobe","probe"),false,120),"wrong root");
        Check(!Validation.Probe(0,xml.Replace("<ffprobe>","<!DOCTYPE ffprobe><ffprobe>"),false,120),"doctype");
        Check(!Validation.Probe(0,xml.Replace("codec_name=\"aac\"","codec_name=\"mp3\""),false,120),"audio codec");
        Check(!Validation.Probe(0,xml.Replace("height=\"1080\"","height=\"720\""),false,120),"height");
        Check(!Validation.Probe(0,xml.Replace("<format duration=\"120.000000\">","<format>"),false,120),"format duration");
        int[] mainClient={8,31,1372,872};
        var pv=new Validation.UiTarget { AutomationId="PanelPreviewFondos", ProcessId=100,
            ParentWindowHandle=200, X=46, Y=342, W=276, H=150, IsImage=true, Visible=true };
        Check(Validation.UiPreview(pv,"PanelPreviewFondos",100,200,mainClient),"ui preview ok");
        Check(!Validation.UiPreview(pv,"PanelPreviewSubtitulos",100,200,mainClient),"ui preview wrong id");
        Check(!Validation.UiPreview(pv,"PanelPreviewFondos",101,200,mainClient),"ui preview wrong pid");
        var outAsPreview=new Validation.UiTarget { AutomationId="PanelPreviewFondos", ProcessId=100,
            ParentWindowHandle=300, X=1390, Y=43, W=384, H=210, IsImage=true, Visible=true };
        Check(!Validation.UiPreview(outAsPreview,"PanelPreviewFondos",100,200,mainClient),"ui preview same pid output window");
        var notImage=new Validation.UiTarget { AutomationId="PanelPreviewFondos", ProcessId=100,
            ParentWindowHandle=200, X=46, Y=342, W=276, H=150, IsImage=false, Visible=true };
        Check(!Validation.UiPreview(notImage,"PanelPreviewFondos",100,200,mainClient),"ui preview not image");
        var hidden=new Validation.UiTarget { AutomationId="PanelPreviewFondos", ProcessId=100,
            ParentWindowHandle=200, X=46, Y=342, W=276, H=150, IsImage=true, Visible=false };
        Check(!Validation.UiPreview(hidden,"PanelPreviewFondos",100,200,mainClient),"ui preview invisible");
        var clippedLeft=new Validation.UiTarget { AutomationId="PanelPreviewFondos", ProcessId=100,
            ParentWindowHandle=200, X=7, Y=342, W=276, H=150, IsImage=true, Visible=true };
        Check(!Validation.UiPreview(clippedLeft,"PanelPreviewFondos",100,200,mainClient),"ui preview clipped left");
        var clippedBottom=new Validation.UiTarget { AutomationId="PanelPreviewFondos", ProcessId=100,
            ParentWindowHandle=200, X=46, Y=723, W=276, H=150, IsImage=true, Visible=true };
        Check(!Validation.UiPreview(clippedBottom,"PanelPreviewFondos",100,200,mainClient),"ui preview clipped bottom");
        var narrow=new Validation.UiTarget { AutomationId="PanelPreviewFondos", ProcessId=100,
            ParentWindowHandle=200, X=46, Y=342, W=119, H=150, IsImage=true, Visible=true };
        Check(!Validation.UiPreview(narrow,"PanelPreviewFondos",100,200,mainClient),"ui preview narrow");
        var shortBox=new Validation.UiTarget { AutomationId="PanelPreviewFondos", ProcessId=100,
            ParentWindowHandle=200, X=46, Y=342, W=276, H=67, IsImage=true, Visible=true };
        Check(!Validation.UiPreview(shortBox,"PanelPreviewFondos",100,200,mainClient),"ui preview short");
        var touching=new Validation.UiTarget { AutomationId="PanelPreviewFondos", ProcessId=100,
            ParentWindowHandle=200, X=8, Y=31, W=1364, H=841, IsImage=true, Visible=true };
        Check(Validation.UiPreview(touching,"PanelPreviewFondos",100,200,mainClient),"ui preview edge inside");
        foreach(double s in new[]{1.25,1.5,2.0}) {
            int[] scaledMain={(int)Math.Round(8*s),(int)Math.Round(31*s),(int)Math.Round(1372*s),(int)Math.Round(872*s)};
            var scaled=new Validation.UiTarget { AutomationId="PanelPreviewFondos", ProcessId=100,
                ParentWindowHandle=200, X=(int)Math.Round(46*s), Y=(int)Math.Round(342*s),
                W=(int)Math.Round(276*s), H=(int)Math.Round(150*s), IsImage=true, Visible=true };
            Check(Validation.UiPreview(scaled,"PanelPreviewFondos",100,200,scaledMain),"ui preview scale "+s);
            scaled.X=scaledMain[2]-scaled.W+1;
            Check(!Validation.UiPreview(scaled,"PanelPreviewFondos",100,200,scaledMain),"ui preview clip scale "+s);
        }
        Check(Validation.UiDisjoint(new[]{46,342,322,492},new[]{46,550,322,700}),"ui disjoint previews");
        Check(!Validation.UiDisjoint(new[]{46,342,322,492},new[]{46,480,322,650}),"ui overlap previews");
        var outWin=new Validation.UiTarget { AutomationId="SalidaEnsayoFondos", ProcessId=100,
            WindowHandle=300, X=1390, Y=40, W=384, H=216, IsImage=false, Visible=true };
        var outImg=new Validation.UiTarget { AutomationId="SalidaEnsayoFondosImagen", ProcessId=100,
            ParentWindowHandle=300, X=1390, Y=43, W=384, H=210, IsImage=true, Visible=true };
        int[] outClient={1390,40,1774,256};
        Check(Validation.UiOutput(outWin,outImg,"SalidaEnsayoFondos","SalidaEnsayoFondosImagen",100,300,outClient),"ui output ok");
        Check(!Validation.UiOutput(outWin,outImg,"SalidaEnsayoFondos","SalidaEnsayoFondosImagen",100,301,outClient),"ui output wrong hwnd");
        Check(!Validation.UiOutput(outWin,outImg,"SalidaEnsayoFondos","SalidaEnsayoFondosImagen",101,300,outClient),"ui output wrong pid");
        var wrongImgId=new Validation.UiTarget { AutomationId="PanelPreviewFondos", ProcessId=100,
            ParentWindowHandle=300, X=1390, Y=43, W=384, H=210, IsImage=true, Visible=true };
        Check(!Validation.UiOutput(outWin,wrongImgId,"SalidaEnsayoFondos","SalidaEnsayoFondosImagen",100,300,outClient),"ui output wrong image id");
        var clippedOut=new Validation.UiTarget { AutomationId="SalidaEnsayoFondosImagen", ProcessId=100,
            ParentWindowHandle=300, X=1391, Y=43, W=384, H=210, IsImage=true, Visible=true };
        Check(!Validation.UiOutput(outWin,clippedOut,"SalidaEnsayoFondos","SalidaEnsayoFondosImagen",100,300,outClient),"ui output clipped");
        var wrongOwner=new Validation.UiTarget { AutomationId="SalidaEnsayoFondosImagen", ProcessId=100,
            ParentWindowHandle=200, X=1390, Y=43, W=384, H=210, IsImage=true, Visible=true };
        Check(!Validation.UiOutput(outWin,wrongOwner,"SalidaEnsayoFondos","SalidaEnsayoFondosImagen",100,300,outClient),"ui output wrong ancestor");
        string local=@"C:\test\a.mp4";
        Check(Validation.Distinct(local,@"C:\test\b.mp4"),"distinct");
        Check(!Validation.Distinct(local,@"c:\TEST\A.mp4"),"collision");
        Check(!Validation.Plain(local,System.IO.FileAttributes.ReparsePoint,1),"junction");
        Check(!Validation.Plain(local,System.IO.FileAttributes.Normal,2),"hardlink");
        Check(!Validation.Distinct(@"\\invalid\file.mp4"),"network");
        Check(!Validation.Distinct(@"C:\test\..\old.mp4"),"traversal");
        var bg=Frame(false,0,true);
        var sub=Frame(true,0,true);
        var dark=new Shot {W=320,H=180,Stride=960,Data=new byte[180*960]};
        Check(Validation.Decode(null,false,3600)==-1,"null");
        Check(Validation.Decode(new Shot(),false,3600)==-1,"malformed");
        Check(Validation.Decode(bg,true,3600)==-1,"role");
        Check(Validation.Decode(Frame(false,3600,true),false,3600)==-1,"end");
        Check(Validation.Decode(Frame(true,81900-1,true),true,81900)==81899,"last");
        Check(Validation.Decode(Frame(false,0,false),false,3600)==-1,"border");
        // ES-010C: effective video geometry, bands, DPI, crop, role, markers and contract.
        double aspect = 16.0 / 9.0;
        var v400 = Validation.Measure(400,218,400,218,96,aspect,100,0,0,aspect,false);
        var f400 = ViewShot(v400,false,321);
        var r400 = Validation.Inspect(f400,false,3600,v400);
        Check(Validation.Decode(f400,false,3600,v400)==321,"geometry canvas 400x218");
        Check(r400.Error=="ok" && r400.Sides.All(x=>x==20) && r400.Body>=95,"geometry 400 report");
        Check(v400.Video.X>0 && 400-v400.Video.X-v400.Video.W>0,"geometry 400 side bars");
        var v384 = Validation.Measure(384,216,400,218,96,aspect,100,0,0,aspect,false);
        var f384 = ViewShot(v384,true,777);
        Check(Validation.Decode(f384,true,3600,v384)==777,"geometry output 384x216");
        Check(v384.Canvas.Y>0 && v384.Canvas.H<216 && v384.Video.X>0 && v384.Video.Y>0,"geometry 384 canvas and bars");
        Check(Validation.Decode(ViewShot(v384,true,777),true,3600)==-1,"single fit rejects bands");
        var v276 = Validation.Measure(276,150,400,218,96,aspect,100,0,0,aspect,true);
        var f276 = ViewShot(v276,false,901);
        Check(Validation.Decode(f276,false,3600,v276)==901,"geometry preview 276x150");
        Check(Validation.Decode(f276,false,3600,v276)!=Validation.Decode(ViewShot(v276,false,902),false,3600,v276),"geometry frame changes");
        foreach (double pct in new[]{100.0,125.0,150.0}) {
            double dp = 96.0 * pct / 100.0;
            var vp = Validation.Measure(400,218,400,218,dp,aspect,100,0,0,aspect,false);
            Check(Validation.Decode(ViewShot(vp,false,(int)pct),false,3600,vp)==(int)pct,"geometry dpi canvas "+pct);
            var vo = Validation.Measure(384,216,400,218,dp,aspect,100,0,0,aspect,false);
            Check(Validation.Decode(ViewShot(vo,true,(int)pct+1000),true,3600,vo)==(int)pct+1000,"geometry dpi output "+pct);
            var vv = Validation.Measure(276,150,400,218,dp,aspect,100,0,0,aspect,true);
            Check(Validation.Decode(ViewShot(vv,false,(int)pct+2000),false,3600,vv)==(int)pct+2000,"geometry dpi preview "+pct);
        }
        var va = Validation.Measure(400,218,400,218,96,aspect,80,20,-10,aspect,false);
        var fa = ViewShot(va,false,1111);
        Check(Validation.Decode(fa,false,3600,va)==1111,"geometry asymmetric bands");
        double leftBar = va.Video.X, rightBar = 400 - va.Video.X - va.Video.W;
        double topBar = va.Video.Y, bottomBar = 218 - va.Video.Y - va.Video.H;
        Check(Math.Abs(leftBar-rightBar)>10 && Math.Abs(topBar-bottomBar)>5,"geometry asymmetric margins exact");
        var vm = Validation.Measure(400,218,400,218,96,aspect,80,-20,10,aspect,false);
        Check(Validation.Decode(ViewShot(vm,false,1212),false,3600,vm)==1212,"geometry mirror asymmetric");
        foreach (double sc in new[]{50.0,80.0,100.0}) {
            var vs = Validation.Measure(384,216,400,218,96,aspect,sc,0,0,aspect,false);
            int fn = 700 + (int)sc;
            Check(Validation.Decode(ViewShot(vs,false,fn),false,3600,vs)==fn,"geometry frame scale "+sc);
        }
        var vc = Validation.Measure(384,216,400,218,96,aspect,100,0,0,aspect,false);
        var fc = ViewShot(vc,false,1234);
        var rc = Validation.Inspect(CropShot(fc,344,216),false,3600,vc);
        Check(rc.Frame==-1 && rc.Error=="recorte","geometry crop right rejected");
        Check(Validation.Inspect(CropShot(fc,384,186),false,3600,vc).Frame==-1,"geometry crop bottom rejected");
        Check(Validation.Decode(ViewShot(v384,true,55),false,3600,v384)==-1,"geometry wrong role sub as bg");
        Check(Validation.Decode(ViewShot(v384,false,55),true,3600,v384)==-1,"geometry wrong role bg as sub");
        for (int edge=0; edge<4; edge++) {
            var fb = ViewShot(v384,true,432);
            EraseBorder(fb,vc,edge);
            var rb = Validation.Inspect(fb,true,3600,vc);
            Check(rb.Frame==-1 && rb.Error=="borde","geometry black border side "+edge);
        }
        Check(Validation.Decode(f400,false,321,v400)==-1 && Validation.Decode(f400,false,322,v400)==321,"geometry frame limit");
        Check(Validation.Decode(ViewShot(v384,true,450),true,3600,v384)==450 &&
            Validation.Decode(ViewShot(v384,true,420),true,3600,v384)==420,"geometry frames decode");
        Check(!Validation.Frames(new[]{450,450,420,450},15,15,120,false),"geometry desfase rejected");
        Check(!Validation.Frames(new[]{450,451,452,450},15,15,120,true),"geometry sequential spread rejected");
        Check(Validation.Frames(new[]{450,450,451,450},15,15,120,true),"geometry sequential one frame accepted");
        var fm = ViewShot(v384,false,666);
        CorruptMarker(fm,v384,5);
        var rm = Validation.Inspect(fm,false,3600,v384);
        Check(rm.Frame==-1 && rm.Error=="marcador","geometry corrupt marker");
        var ri = Validation.Inspect(ViewShot(v384,false,666,false),false,3600,v384);
        Check(ri.Frame==-1 && ri.Error=="interior","geometry corruption interior");
        var wrongView = Validation.Inspect(ViewShot(v400,false,100),false,3600,v384);
        Check(wrongView.Frame==-1,"geometry wrong canvas rejected");
        var zero = Validation.Measure(384,216,400,218,0,aspect,100,0,0,aspect,false);
        Check(zero.Video.W==0 && Validation.Decode(f384,true,3600,zero)==-1,"geometry invalid dpi rejected");
        var vis400 = Validation.Visual(f400,false,3600,v400);
        Check(vis400.Error=="ok" && vis400.BorderDense==192 && vis400.OutsideMax<8,"visual clean 400x218");
        var visOut = Validation.Visual(ViewShot(v384,false,500),false,3600,v384);
        Check(visOut.Error=="ok" && visOut.BorderDense==192 && visOut.OutsideMax<8,"visual clean output");
        var barShot = ViewShot(v384,false,500);
        barShot.Data[0] = barShot.Data[1] = barShot.Data[2] = 100;
        var barResult = Validation.Visual(barShot,false,3600,v384);
        Check(barResult.Frame==-1 && barResult.Error=="interfaz","visual overlay in bar rejected");
        var patch = ViewShot(v384,false,500);
        EraseTopRange(patch,v384,50,80);
        Check(Validation.Inspect(patch,false,3600,v384).Frame==500,"visual patch not in sparse decode");
        var patchResult = Validation.Visual(patch,false,3600,v384);
        Check(patchResult.Frame==-1 && patchResult.Error=="bordes","visual border patch rejected");
        var prevVis = Validation.Visual(ViewShot(v276,true,500),true,3600,v276);
        Check(prevVis.Error=="ok" && prevVis.BorderDense==192,"visual clean preview");
        var bp = ViewShot(v276,false,0); var bs = ViewShot(v276,true,0);
        var ob = new Shot { W=384, H=216, Stride=384*3, Data=new byte[384*3*216] };
        var ob2 = new Shot { W=384, H=216, Stride=384*3, Data=new byte[384*3*216] };
        var bviews = new[]{v276,v276,v384,v384};
        Check(Validation.Black(new[]{bp,bs,ob,ob2},0,120,bviews),"black geometry full output");
        ob2.Data[0] = 8;
        Check(!Validation.Black(new[]{bp,bs,ob,ob2},0,120,bviews),"black checks full output corner");
        Check(Validation.Black(new[]{bg,sub,dark,dark},0,120),"black valid");
        for (int i=0;i<4;i++) {
            var shots=new[]{bg,sub,dark,dark}; shots[i]=null;
            Check(!Validation.Black(shots,0,120),"missing black image");
            var invalid=new int[4]; invalid[i]=-1;
            Check(!Validation.Frames(invalid,0,0,120,false),"invalid at zero");
        }
        dark.Data[3]=255;
        Check(!Validation.Black(new[]{dark,sub,bg,bg},0,120),"label");
        dark.Data[3]=8;
        Check(!Validation.Black(new[]{bg,sub,dark,dark},0,120),"threshold");
        dark.Data[3]=7;
        Check(Validation.Black(new[]{bg,sub,dark,dark},0,120),"below threshold");
        Check(!Validation.Black(new[]{bg,bg,dark,dark},0,120),"duplicated preview");
        Check(!Validation.Black(new[]{bg,Frame(true,3,true),dark,dark},0,120),"stale preview");
        Check(!Validation.Frames(new int[4],0,-1,120,false),"clock missing");
        Check(!Validation.Frames(new int[4],0,1,120,false),"clock jump");
        Check(Validation.Frames(new[]{2,2,1,1},0,0,120,false),"jump boundary");
        Check(!Validation.Frames(new[]{3,3,3,3},0,0,120,false),"jump outside");
        Check(!Validation.Frames(new[]{0,0,2,2},0,0,120,false),"spread");
        Check(Validation.Frames(new[]{45,45,45,44},0,1,120,true),"live boundary");
        Check(!Validation.Frames(new[]{46,46,46,46},0,1,120,true),"live outside");
        Check(!Validation.Stable(5,604,8000,3,600),"short stability");
        Check(Validation.Stable(5,605,8000,3,600),"stable");
        Check(!Validation.Stable(7300,8000,8000,5,600),"timeout");
        Check(Validation.Closed(true,true,true,false,false,0),"close");
        Check(!Validation.Closed(false,true,true,false,false,0),"identity");
        Check(!Validation.Closed(true,true,true,true,false,0),"force");
        Check(!Validation.Closed(true,true,false,false,false,0),"timeout");
        Check(!Validation.Closed(true,true,true,false,true,0),"residual");
        Check(!Validation.Closed(true,true,true,false,false,1),"exit");
        Check(!Validation.Closed(true,false,true,false,false,0),"not sent");

        string[] files={"cp-0-prev-bg.png","cp-0-prev-sub.png","cp-0-out-bg.png","cp-0-out-sub.png"};
        string[] single={"checkpoint:0","cierre:0"};
        Check(Validation.Images(single,files,files),"images");
        Check(!Validation.Images(single,files,files.Skip(1).ToArray()),"missing image");
        Check(!Validation.Images(single,files,new[]{files[0],files[1],files[2],files[2]}),"duplicate image");
        Check(!Validation.Images(single,files,files.Select(x=>x.Replace("out-bg","panel")).ToArray()),"panel");
        foreach (int duration in new[]{25,2730}) {
            int seconds=duration==25?120:2730;
            string[] plan=Validation.Plan(duration,false);
            Check(plan.Length==(duration==25?11:148),"count");
            string[] lines = new[]{Validation.Header}.Concat(plan.Select(p=>{
                var a=p.Split(':');
                int f=int.Parse(a[1])*30;
                string pixels=(a[0]=="final" || a[0]=="checkpoint")?
                    string.Join(",",f,f,f,f,0):"na,na,na,na,na";
                return a[0]+","+a[1]+",1,"+a[1]+","+pixels+","+
                    (a[0]=="recursos"?"1,2,3":"na,na,na")+",si,fixture";
            })).ToArray();
            Check(Validation.Csv(lines,plan,seconds),"csv");
            Check(!Validation.Csv(lines.Skip(1).ToArray(),plan,seconds),"missing header");
            Check(!Validation.Csv(lines.Where((s,i)=>i!=2).ToArray(),plan,seconds),"missing checkpoint");
            Check(!Validation.Csv(lines.Concat(new[]{lines[1]}).ToArray(),plan,seconds),"extra");
            for (int i=1;i<lines.Length;i++) {
                string row=lines[i];
                lines[i]=row+",";
                Check(!Validation.Csv(lines,plan,seconds),"15 columns");
                lines[i]=row.Substring(0,row.LastIndexOf(','));
                Check(!Validation.Csv(lines,plan,seconds),"13 columns");
                lines[i]=row.Replace(",si,",",no,");
                Check(!Validation.Csv(lines,plan,seconds),"failed");
                lines[i]=row;
            }
        }
        Console.WriteLine("C# checks="+count);
    }
}
