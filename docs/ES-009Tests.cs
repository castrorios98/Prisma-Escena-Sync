using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Windows;
using System.Xml.Linq;

// ES-009/ES-009B: regresiones de aislamiento. Usa archivos señuelo y huellas antes/después.
sealed partial class Panel {
    static int s9passed;
    static readonly string s9base=Path.GetFullPath(AppDomain.CurrentDomain.BaseDirectory)
        .TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);
    static void S9(bool ok,string text) {
        if(!ok) throw new Exception("ES-009B: "+text);
        Console.WriteLine("OK "+(++s9passed)+" "+text);
    }
    static string S9Sha(string path) {
        if(!File.Exists(path)) return "MISSING";
        using(var sha=SHA256.Create())
        using(var file=File.OpenRead(path))
            return BitConverter.ToString(sha.ComputeHash(file)).Replace("-","").ToLowerInvariant();
    }
    static long S9Mtime(string path) { return File.Exists(path) ? File.GetLastWriteTimeUtc(path).Ticks : 0; }
    static bool S9Rejects(Action action) {
        try { action(); return false; }
        catch(InvalidOperationException) { return true; }
    }
    static bool S9IoFails(Action action) {
        try { action(); return false; }
        catch(IOException) { return true; }
        catch(UnauthorizedAccessException) { return true; }
    }
    static string S9Near() { return Path.Combine(s9base,"s9-"+Guid.NewGuid().ToString("N")+".xml"); }
    static XElement S9Doc(string marker) {
        return new XElement("montaje",new XAttribute("pantallas",""),new XElement("fondo",marker),
            new XElement("subtitulos",marker),new XElement("centro",""),new XElement("lateral1",""),
            new XElement("lateral2",""),new XElement("silencio",false));
    }
    static void S9Run(string file,string args) {
        var psi=new ProcessStartInfo(file,args) {
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true };
        using(var p=Process.Start(psi)) {
            p.StandardOutput.ReadToEnd(); p.StandardError.ReadToEnd();
            if(!p.WaitForExit(10000) || p.ExitCode!=0) throw new InvalidOperationException("proceso propio falló");
        }
    }
    static void S9Delete(string path) {
        try { if(File.Exists(path)) File.Delete(path); } catch {}
        try { if(Directory.Exists(path)) Directory.Delete(path,false); } catch {}
    }
    static int S9TmpCount(string prefix) {
        string dir=Path.GetDirectoryName(prefix);
        return Directory.Exists(dir) ? Directory.GetFiles(dir,Path.GetFileName(prefix)+".*.tmp").Length : 0;
    }
    void S9RunTests() {
        string realXml=DefaultConfigPath(), realBak=realXml+".bak";
        string realDir=Path.GetDirectoryName(realXml);
        string realHash=S9Sha(realXml), realBakHash=S9Sha(realBak);
        long realTime=S9Mtime(realXml), realBakTime=S9Mtime(realBak);
        int realCount=Directory.Exists(realDir) ? Directory.GetFiles(realDir).Length : 0;
        var cleanup=new List<string>();
        string link=null, target=null;
        string previous=Environment.GetEnvironmentVariable("ESCENASYNC_CONFIG");
        try {
            S9(realXml.EndsWith("EscenaSync\\montaje.xml",StringComparison.OrdinalIgnoreCase) &&
               ProtectedProfile(realXml) && ProtectedProfile(realBak) &&
               ProtectedProfile(Path.Combine(realDir,"otro.xml")),"perfil normal protegido");

            Environment.SetEnvironmentVariable("ESCENASYNC_CONFIG",null);
            S9(S9Rejects(delegate { new Panel(); }),"sin ESCENASYNC_CONFIG no se crea el panel");
            Environment.SetEnvironmentVariable("ESCENASYNC_CONFIG","   ");
            S9(S9Rejects(delegate { new Panel(); }),"variable vacía rechazada");
            S9(S9Sha(realXml)==realHash && S9Sha(realBak)==realBakHash,"perfil real intacto tras falta de variable");

            Environment.SetEnvironmentVariable("ESCENASYNC_CONFIG",realXml);
            S9(S9Rejects(delegate { new Panel(); }),"perfil normal rechazado en modo prueba");
            S9(S9Rejects(delegate { AtomicSave(realXml,S9Doc("intruso")); }),"AtomicSave rechaza perfil normal");
            S9(S9Rejects(delegate { ValidateTestConfig(realBak,false); }),"AtomicSave rechaza variante .bak");
            S9(S9Sha(realXml)==realHash && S9Sha(realBak)==realBakHash,"perfil real intacto tras intento directo");

            string outside=Path.Combine(Path.GetTempPath(),"es9-fuera-"+Guid.NewGuid().ToString("N")+".xml");
            Environment.SetEnvironmentVariable("ESCENASYNC_CONFIG",outside);
            S9(S9Rejects(delegate { new Panel(); }),"ruta fuera de la raíz rechazada");
            S9(S9Rejects(delegate { AtomicSave(outside,S9Doc("intruso")); }),"AtomicSave rechaza ruta fuera");
            S9(!File.Exists(outside),"ruta fuera no creada");
            string traversal=Path.Combine(s9base,"..","es9-"+Guid.NewGuid().ToString("N")+".xml");
            Environment.SetEnvironmentVariable("ESCENASYNC_CONFIG",traversal);
            S9(S9Rejects(delegate { new Panel(); }),"travesía con .. fuera de raíz rechazada");
            S9(!File.Exists(Path.GetFullPath(traversal)),"travesía no crea archivo");

            S9(S9Rejects(delegate { ValidateTestConfig("s9-relativo.xml",false); }),"ruta relativa rechazada");
            S9(S9Rejects(delegate { AtomicSave("s9-relativo.xml",S9Doc("intruso")); }),"AtomicSave rechaza ruta relativa");
            S9(!File.Exists(Path.Combine(s9base,"s9-relativo.xml")) &&
               !File.Exists(Path.Combine(Environment.CurrentDirectory,"s9-relativo.xml")),"ruta relativa no crea archivo");
            S9(S9Rejects(delegate { ValidateTestConfig("C:s9-unidad.xml",false); }),"ruta relativa a unidad rechazada");
            S9(S9Rejects(delegate { ValidateTestConfig(Path.Combine(s9base,"s9-nombre.xml."),false); }),"nombre con punto final rechazado");
            S9(S9Rejects(delegate { ValidateTestConfig(Path.Combine(s9base,"CON.xml"),false); }),"nombre de dispositivo rechazado");
            S9(S9Rejects(delegate { ValidateTestConfig(Path.Combine(s9base,"s9-fin.xml.bak"),false); }),"nombre .bak ambiguo rechazado");
            S9(S9Rejects(delegate { ValidateTestConfig(" "+S9Near(),false); }),"ruta con espacio exterior rechazada");

            string existing=S9Near(), existingBak=existing+".bak";
            string decoy="SENUELO-ES009-"+Guid.NewGuid().ToString("N");
            File.WriteAllText(existing,decoy);
            cleanup.Add(existing);
            string existingHash=S9Sha(existing);
            Environment.SetEnvironmentVariable("ESCENASYNC_CONFIG",existing);
            S9(S9Rejects(delegate { new Panel(); }),"ruta existente rechazada");
            S9(S9Rejects(delegate { AtomicSave(existing,S9Doc("intruso")); }),"AtomicSave rechaza existente ajeno");
            S9(S9Sha(existing)==existingHash && File.ReadAllText(existing)==decoy,"señuelo existente intacto");

            string onlyBak=S9Near();
            File.WriteAllText(onlyBak+".bak",decoy);
            cleanup.Add(onlyBak+".bak");
            string onlyBakHash=S9Sha(onlyBak+".bak"); long onlyBakTime=S9Mtime(onlyBak+".bak");
            Environment.SetEnvironmentVariable("ESCENASYNC_CONFIG",onlyBak);
            S9(S9Rejects(delegate { new Panel(); }),"ruta con .bak existente rechazada");
            S9(S9Rejects(delegate { AtomicSave(onlyBak,S9Doc("intruso")); }),"AtomicSave rechaza .bak ajeno sin principal");
            S9(S9Sha(onlyBak+".bak")==onlyBakHash && S9Mtime(onlyBak+".bak")==onlyBakTime &&
               File.ReadAllText(onlyBak+".bak")==decoy && !File.Exists(onlyBak),"señuelo .bak sin principal intacto");

            target=Path.Combine(s9base,"s9-destino-"+Guid.NewGuid().ToString("N"));
            link=Path.Combine(s9base,"s9-enlace-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(target);
            string targetXml=Path.Combine(target,"montaje.xml");
            File.WriteAllText(targetXml,decoy);
            cleanup.Add(targetXml);
            string targetHash=S9Sha(targetXml);
            S9Run("cmd.exe","/c mklink /J \""+link+"\" \""+target+"\"");
            S9((File.GetAttributes(link)&FileAttributes.ReparsePoint)!=0,"junction de prueba creada");
            Environment.SetEnvironmentVariable("ESCENASYNC_CONFIG",Path.Combine(link,"nuevo.xml"));
            S9(S9Rejects(delegate { new Panel(); }),"redirección por junction rechazada");
            S9(S9Rejects(delegate { AtomicSave(Path.Combine(link,"nuevo.xml"),S9Doc("intruso")); }),"AtomicSave rechaza junction");
            Environment.SetEnvironmentVariable("ESCENASYNC_CONFIG",Path.Combine(link,"montaje.xml"));
            S9(S9Rejects(delegate { new Panel(); }),"perfil vía junction rechazado");
            S9(!File.Exists(Path.Combine(target,"nuevo.xml")) && S9Sha(targetXml)==targetHash,"destino del junction intacto");
            S9Run("cmd.exe","/c rmdir \""+link+"\"");
            S9(!Directory.Exists(link) && Directory.Exists(target),"junction propia retirada");
            link=null;

            string own=S9Near();
            Environment.SetEnvironmentVariable("ESCENASYNC_CONFIG",own+":flujo");
            S9(S9Rejects(delegate { new Panel(); }),"flujo alternativo rechazado");
            Environment.SetEnvironmentVariable("ESCENASYNC_CONFIG",own);
            var p=new Panel();
            S9(p.config==own && string.Equals(Path.GetDirectoryName(p.config),s9base,StringComparison.OrdinalIgnoreCase),
                "configuración inyectada en carpeta exclusiva");
            bool failed=false;
            try { AtomicSave(own,S9Doc("corte"),delegate { throw new IOException("corte"); }); }
            catch(IOException) { failed=true; }
            S9(failed && !File.Exists(own) && !File.Exists(own+".bak"),"excepción antes del reemplazo no crea archivos");
            S9(S9Sha(realXml)==realHash && S9Sha(realBak)==realBakHash,"perfil real intacto tras excepción");
            p.Save();
            S9(File.Exists(own) && ownedConfigs.ContainsKey(own),"guardado aislado registrado");
            S9(S9Sha(realXml)==realHash && S9Sha(realBak)==realBakHash,"guardado aislado no toca perfil real");
            var p2=new Panel();
            S9(p2.config==own,"segunda instancia lee solo su configuración registrada");
            S9(S9Rejects(delegate { new Panel(outside); }),"inyección explícita fuera de raíz rechazada");
            p2.Close(); p.Close();
            cleanup.Add(own); cleanup.Add(own+".bak");
            S9(ownedConfigs.Keys.All(c=>c.StartsWith(s9base+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase) &&
                !ProtectedProfile(c)),"configuraciones registradas dentro de la raíz");

            // .bak que aparece entre dos guardados.
            string gap=S9Near();
            cleanup.Add(gap); cleanup.Add(gap+".bak");
            AtomicSave(gap,S9Doc("primero"));
            S9(File.Exists(gap) && !File.Exists(gap+".bak"),"primer guardado crea solo principal");
            string gapHash=S9Sha(gap); long gapTime=S9Mtime(gap);
            File.WriteAllText(gap+".bak",decoy);
            string gapBakHash=S9Sha(gap+".bak"); long gapBakTime=S9Mtime(gap+".bak");
            S9(S9Rejects(delegate { AtomicSave(gap,S9Doc("segundo")); }),"rechaza .bak aparecido entre guardados");
            S9(S9Sha(gap)==gapHash && S9Mtime(gap)==gapTime,"principal intacto tras .bak aparecido");
            S9(S9Sha(gap+".bak")==gapBakHash && S9Mtime(gap+".bak")==gapBakTime &&
               File.ReadAllText(gap+".bak")==decoy,"señuelo .bak entre guardados intacto");
            S9(S9TmpCount(gap)==0,"sin temporales tras rechazo de .bak");

            // .bak que aparece después de la validación y antes del reemplazo.
            string race=S9Near();
            cleanup.Add(race); cleanup.Add(race+".bak");
            AtomicSave(race,S9Doc("primero"));
            string raceHash=S9Sha(race); long raceTime=S9Mtime(race);
            bool raceRejected=false;
            try { AtomicSave(race,S9Doc("segundo"),delegate { File.WriteAllText(race+".bak",decoy); }); }
            catch(InvalidOperationException) { raceRejected=true; }
            S9(raceRejected,"rechaza .bak aparecido antes del reemplazo");
            S9(S9Sha(race)==raceHash && S9Mtime(race)==raceTime,"principal intacto antes del reemplazo");
            S9(File.ReadAllText(race+".bak")==decoy,"señuelo .bak de carrera intacto");
            S9(S9TmpCount(race)==0,"temporal limpiado tras carrera");

            // Enlace duro en el respaldo hacia un archivo ajeno.
            string hardTarget=Path.Combine(s9base,"s9-ajeno-"+Guid.NewGuid().ToString("N")+".bin");
            string ownHard=S9Near();
            cleanup.Add(hardTarget); cleanup.Add(ownHard); cleanup.Add(ownHard+".bak");
            File.WriteAllText(hardTarget,decoy);
            string hardHash=S9Sha(hardTarget); long hardTime=S9Mtime(hardTarget);
            AtomicSave(ownHard,S9Doc("primero"));
            string ownHardHash=S9Sha(ownHard); long ownHardTime=S9Mtime(ownHard);
            S9Run("cmd.exe","/c mklink /H \""+ownHard+".bak\" \""+hardTarget+"\"");
            S9(File.Exists(ownHard+".bak") && S9Sha(ownHard+".bak")==hardHash,"enlace duro señuelo creado en respaldo");
            S9(S9Rejects(delegate { AtomicSave(ownHard,S9Doc("segundo")); }),"rechaza enlace duro en respaldo");
            S9(S9Sha(hardTarget)==hardHash && S9Mtime(hardTarget)==hardTime && File.ReadAllText(hardTarget)==decoy,
               "destino ajeno del enlace duro intacto");
            S9(S9Sha(ownHard)==ownHardHash && S9Mtime(ownHard)==ownHardTime,"principal intacto con enlace duro en respaldo");

            // Junction en el respaldo hacia una carpeta ajena.
            string jTarget=Path.Combine(s9base,"s9-carpeta-"+Guid.NewGuid().ToString("N"));
            string ownJ=S9Near();
            cleanup.Add(ownJ); cleanup.Add(ownJ+".bak");
            Directory.CreateDirectory(jTarget);
            string jFile=Path.Combine(jTarget,"ajeno.xml");
            File.WriteAllText(jFile,decoy);
            cleanup.Add(jFile);
            string jHash=S9Sha(jFile); long jTime=S9Mtime(jFile);
            AtomicSave(ownJ,S9Doc("primero"));
            string ownJHash=S9Sha(ownJ); long ownJTime=S9Mtime(ownJ);
            S9Run("cmd.exe","/c mklink /J \""+ownJ+".bak\" \""+jTarget+"\"");
            S9((File.GetAttributes(ownJ+".bak")&FileAttributes.ReparsePoint)!=0,"junction señuelo creada en respaldo");
            S9(S9Rejects(delegate { AtomicSave(ownJ,S9Doc("segundo")); }),"rechaza junction en respaldo");
            S9(S9Sha(jFile)==jHash && S9Mtime(jFile)==jTime,"carpeta ajena del respaldo intacta");
            S9(S9Sha(ownJ)==ownJHash && S9Mtime(ownJ)==ownJTime,"principal intacto con junction en respaldo");
            S9Run("cmd.exe","/c rmdir \""+ownJ+".bak\"");
            try { if(Directory.Exists(jTarget)) Directory.Delete(jTarget,true); } catch {}

            // Identidad de archivo propio sustituido por un señuelo.
            string hijack=S9Near();
            cleanup.Add(hijack); cleanup.Add(hijack+".bak");
            AtomicSave(hijack,S9Doc("primero"));
            S9(ownedConfigs.ContainsKey(hijack) && ownedConfigs[hijack].Main!=null,"identidad registrada tras guardar");
            File.Delete(hijack);
            File.WriteAllText(hijack,decoy);
            string hijackHash=S9Sha(hijack);
            Environment.SetEnvironmentVariable("ESCENASYNC_CONFIG",hijack);
            S9(S9Rejects(delegate { new Panel(); }),"segunda instancia rechaza archivo recreado en ruta propia");
            S9(S9Rejects(delegate { AtomicSave(hijack,S9Doc("intruso")); }),"AtomicSave rechaza identidad sustituida");
            S9(S9Sha(hijack)==hijackHash && File.ReadAllText(hijack)==decoy,"señuelo sustituto intacto");
            Environment.SetEnvironmentVariable("ESCENASYNC_CONFIG",own);

            // Error durante el reemplazo con respaldo propio bloqueado.
            string rep=S9Near();
            cleanup.Add(rep); cleanup.Add(rep+".bak");
            AtomicSave(rep,S9Doc("uno"));
            AtomicSave(rep,S9Doc("dos"));
            S9(ownedConfigs.ContainsKey(rep) && ownedConfigs[rep].Main!=null && ownedConfigs[rep].Backup!=null,
               "identidad de principal y respaldo registrada");
            string repMainHash=S9Sha(rep); long repMainTime=S9Mtime(rep);
            string repBakHash=S9Sha(rep+".bak"); long repBakTime=S9Mtime(rep+".bak");
            bool replaceFailed=false;
            using(var held=new FileStream(rep+".bak",FileMode.Open,FileAccess.Read,FileShare.ReadWrite)) {
                try { AtomicSave(rep,S9Doc("tres")); }
                catch(IOException) { replaceFailed=true; }
                catch(UnauthorizedAccessException) { replaceFailed=true; }
            }
            S9(replaceFailed,"error durante el reemplazo detectado");
            S9(S9Sha(rep)==repMainHash && S9Mtime(rep)==repMainTime,"principal intacto tras fallo de reemplazo");
            S9(S9Sha(rep+".bak")==repBakHash && S9Mtime(rep+".bak")==repBakTime,"respaldo intacto tras fallo de reemplazo");
            S9(S9TmpCount(rep)==0,"temporal limpiado tras fallo de reemplazo");
            AtomicSave(rep,S9Doc("tres"));
            S9(ReadProfile(rep).Element("fondo").Value=="tres" &&
               ReadProfile(rep+".bak").Element("fondo").Value=="dos","tercer guardado reemplaza solo respaldo propio");

            S9(S9Sha(realXml)==realHash && S9Sha(realBak)==realBakHash,"huellas SHA del perfil real sin cambios");
            S9(S9Mtime(realXml)==realTime && S9Mtime(realBak)==realBakTime,"fechas del perfil real sin cambios");
            S9((Directory.Exists(realDir)?Directory.GetFiles(realDir).Length:0)==realCount,"sin archivos nuevos junto al perfil real");
        } finally {
            Environment.SetEnvironmentVariable("ESCENASYNC_CONFIG",previous);
            if(link!=null && Directory.Exists(link)) S9Run("cmd.exe","/c rmdir \""+link+"\"");
            foreach(string file in cleanup) S9Delete(file);
            if(target!=null) { try { if(Directory.Exists(target)) Directory.Delete(target,true); } catch {} }
        }
    }
    // Modo no estricto con token: como el arnés con ESCENASYNC_TEST=1.
    internal static int S9ProbeMain() {
        s9passed=0;
        var cleanup=new List<string>();
        string previousCfg=Environment.GetEnvironmentVariable("ESCENASYNC_CONFIG");
        string previousTest=Environment.GetEnvironmentVariable("ESCENASYNC_TEST");
        string previousId=Environment.GetEnvironmentVariable("ESCENASYNC_CONFIG_ID");
        string decoy="SENUELO-ARNES-"+Guid.NewGuid().ToString("N");
        try {
            string config=Path.Combine(s9base,"s9p-inicial-"+Guid.NewGuid().ToString("N")+".xml");
            cleanup.Add(config); cleanup.Add(config+".bak");
            using(var stream=new FileStream(config,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                S9Doc("inicial").Save(stream);
            string token=ConfigIdentityToken(config);
            string initialHash=S9Sha(config); long initialTime=S9Mtime(config);
            Environment.SetEnvironmentVariable("ESCENASYNC_TEST","1");
            Environment.SetEnvironmentVariable("ESCENASYNC_CONFIG",config);
            Environment.SetEnvironmentVariable("ESCENASYNC_CONFIG_ID",token);
            var panel=new Panel();
            S9(panel.config==config,"arnés lee la configuración inicial que creó");
            S9(panel.background.Text=="inicial","contenido inicial restaurado en el panel");
            panel.Save();
            S9(panel.status.Text.StartsWith("No se pudo guardar") && S9Sha(config)==initialHash &&
               S9Mtime(config)==initialTime,"panel no obtiene permiso para sobrescribir");
            S9(S9Rejects(delegate { AtomicSave(config,S9Doc("intruso")); }),"AtomicSave rechaza inicial del arnés");
            S9(S9Sha(config)==initialHash && S9Mtime(config)==initialTime,"configuración inicial del arnés intacta");
            panel.Close();

            Environment.SetEnvironmentVariable("ESCENASYNC_CONFIG_ID",null);
            S9(S9Rejects(delegate { new Panel(); }),"inicial ajena sin token rechazada");
            Environment.SetEnvironmentVariable("ESCENASYNC_CONFIG_ID",token);

            string tampered=Path.Combine(s9base,"s9p-alterada-"+Guid.NewGuid().ToString("N")+".xml");
            cleanup.Add(tampered); cleanup.Add(tampered+".bak");
            using(var stream=new FileStream(tampered,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                S9Doc("inicial").Save(stream);
            string tamperedToken=ConfigIdentityToken(tampered);
            File.AppendAllText(tampered," ");
            string tamperedHash=S9Sha(tampered);
            Environment.SetEnvironmentVariable("ESCENASYNC_CONFIG",tampered);
            Environment.SetEnvironmentVariable("ESCENASYNC_CONFIG_ID",tamperedToken);
            S9(S9Rejects(delegate { new Panel(); }),"inicial alterada tras crearse rechazada");
            S9(S9Sha(tampered)==tamperedHash,"inicial alterada no fue sobrescrita");
            Environment.SetEnvironmentVariable("ESCENASYNC_CONFIG_ID",token);

            string withBak=Path.Combine(s9base,"s9p-respaldo-"+Guid.NewGuid().ToString("N")+".xml");
            cleanup.Add(withBak); cleanup.Add(withBak+".bak");
            using(var stream=new FileStream(withBak,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                S9Doc("inicial").Save(stream);
            string bakToken=ConfigIdentityToken(withBak);
            File.WriteAllText(withBak+".bak",decoy);
            string bakHash=S9Sha(withBak+".bak"); long bakTime=S9Mtime(withBak+".bak");
            Environment.SetEnvironmentVariable("ESCENASYNC_CONFIG",withBak);
            Environment.SetEnvironmentVariable("ESCENASYNC_CONFIG_ID",bakToken);
            S9(S9Rejects(delegate { new Panel(); }),"inicial con .bak ajeno rechazada");
            S9(S9Sha(withBak+".bak")==bakHash && S9Mtime(withBak+".bak")==bakTime &&
               File.ReadAllText(withBak+".bak")==decoy,".bak ajeno junto a inicial intacto");

            string recreated=Path.Combine(s9base,"s9p-recreada-"+Guid.NewGuid().ToString("N")+".xml");
            cleanup.Add(recreated); cleanup.Add(recreated+".bak");
            using(var stream=new FileStream(recreated,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                S9Doc("inicial").Save(stream);
            string recreatedToken=ConfigIdentityToken(recreated);
            string recreatedContent=File.ReadAllText(recreated);
            File.Delete(recreated);
            File.WriteAllText(recreated,recreatedContent);
            Environment.SetEnvironmentVariable("ESCENASYNC_CONFIG",recreated);
            Environment.SetEnvironmentVariable("ESCENASYNC_CONFIG_ID",recreatedToken);
            S9(S9Rejects(delegate { new Panel(); }),"inicial recreada con otra identidad rechazada");
            S9(File.ReadAllText(recreated)==recreatedContent,"inicial recreada no fue sobrescrita");

            string own=Path.Combine(s9base,"s9p-propia-"+Guid.NewGuid().ToString("N")+".xml");
            cleanup.Add(own); cleanup.Add(own+".bak");
            AtomicSave(own,S9Doc("uno"));
            AtomicSave(own,S9Doc("dos"));
            S9(ownedConfigs.ContainsKey(own) && ownedConfigs[own].Main!=null && ownedConfigs[own].Backup!=null,
               "modo arnés registra identidad de archivos propios");
            Environment.SetEnvironmentVariable("ESCENASYNC_CONFIG",own);
            Environment.SetEnvironmentVariable("ESCENASYNC_CONFIG_ID",null);
            var ownPanel=new Panel();
            S9(ownPanel.config==own && ownPanel.background.Text=="dos","modo arnés lee configuración propia guardada");
            ownPanel.Close();
        } finally {
            Environment.SetEnvironmentVariable("ESCENASYNC_CONFIG",previousCfg);
            Environment.SetEnvironmentVariable("ESCENASYNC_TEST",previousTest);
            Environment.SetEnvironmentVariable("ESCENASYNC_CONFIG_ID",previousId);
            foreach(string file in cleanup) S9Delete(file);
        }
        return s9passed;
    }
    [STAThread] public static int Main() {
        Environment.SetEnvironmentVariable("ESCENASYNC_CONFIG",S9Near());
        new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
        var p=new Panel();
        var watch=Stopwatch.StartNew();
        try {
            p.S9RunTests();
            Console.WriteLine("ES009="+s9passed);
            return 0;
        } catch(Exception e) { Console.WriteLine(e); return 1; }
        finally {
            p.Close(); Application.Current.Shutdown();
            Console.WriteLine("wall_ms="+watch.ElapsedMilliseconds);
        }
    }
}
static class Es9Probe {
    [STAThread] public static int Main() {
        Environment.SetEnvironmentVariable("ESCENASYNC_TEST","1");
        new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
        try {
            int count=Panel.S9ProbeMain();
            Console.WriteLine("ES009B-probe="+count);
            return 0;
        } catch(Exception e) { Console.WriteLine(e); return 1; }
        finally { Application.Current.Shutdown(); }
    }
}
