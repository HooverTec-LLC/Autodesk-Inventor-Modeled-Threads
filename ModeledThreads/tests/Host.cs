// Keeps one private Inventor open and runs each test build dropped into the folder.
using System; using System.Diagnostics; using System.IO; using System.Linq; using System.Reflection; using System.Threading;
class Host {
 [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h,out int pid);
 [STAThread] static void Main(string[] a){
  string dir=a[0]; var before=Process.GetProcessesByName("Inventor").Select(p=>p.Id).ToList();
  Inventor.Application app=null;
  if(a.Length>1){ // start a given version directly, and accept only that process
   var p=Process.Start(a[1]); for(int i=0;i<480&&app==null;i++){ Thread.Sleep(250); try{ var x=(Inventor.Application)System.Runtime.InteropServices.Marshal.GetActiveObject("Inventor.Application"); int id; GetWindowThreadProcessId(new IntPtr(x.MainFrameHWND),out id); if(id==p.Id&&x.Ready)app=x; }catch(System.Runtime.InteropServices.COMException){} }
   if(app==null){File.WriteAllText(Path.Combine(dir,"host.txt"),"could not attach to pid "+p.Id);return;} }
  else app=(Inventor.Application)Activator.CreateInstance(Type.GetTypeFromProgID("Inventor.Application"));
  var mine=Process.GetProcessesByName("Inventor").Select(p=>p.Id).Except(before).ToList();
  if(mine.Count!=1){File.WriteAllText(Path.Combine(dir,"host.txt"),"not a private instance");return;}
  app.SilentOperation=true; File.WriteAllText(Path.Combine(dir,"host.txt"),"ready pid "+mine[0]+" "+app.SoftwareVersion.DisplayVersion);
  var last=DateTime.Now;
  try{ while((DateTime.Now-last).TotalMinutes<45){ if(File.Exists(Path.Combine(dir,"quit")))break;
   string j=Path.Combine(dir,"job.dll"); if(!File.Exists(j)){Thread.Sleep(150);continue;}
   byte[] b; try{b=File.ReadAllBytes(j);File.Delete(j);}catch(IOException){Thread.Sleep(100);continue;}
   var w=new StringWriter(); var sw=Stopwatch.StartNew();
   try{ Assembly.Load(b).GetType("Tests").GetMethod("Run").Invoke(null,new object[]{app,w,dir}); }catch(Exception e){w.WriteLine("CRASH "+(e.InnerException??e));}
   w.WriteLine("time "+sw.Elapsed.TotalSeconds.ToString("F1")+"s"); File.WriteAllText(Path.Combine(dir,"out.tmp"),w.ToString()); File.Move(Path.Combine(dir,"out.tmp"),Path.Combine(dir,"out.txt")); last=DateTime.Now; } }
  finally{ app.Quit(); File.WriteAllText(Path.Combine(dir,"host.txt"),"stopped"); } } }
