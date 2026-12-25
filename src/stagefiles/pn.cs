using System; using System.Collections; using System.Collections.Generic; using System.Reflection; using System.IO; using System.Globalization;
static class P { const BindingFlags All=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance;
static object G(object o,string n){ var p=o.GetType().GetProperty(n,All); return p==null?null:p.GetValue(o,null); }
static string N(object o){ return Convert.ToDouble(o).ToString("0.##",CultureInfo.InvariantCulture); }
static int Main(string[] a){ var d=AppDomain.CurrentDomain.BaseDirectory; var core=Assembly.LoadFrom(Path.Combine(d,"AcrLauncher.Core.dll")); var con=Assembly.LoadFrom(Path.Combine(d,"AcrLauncher.Content.dll"));
con.GetType("AcrLauncher.Content.ContentReader").GetMethod("InitOodle",All).Invoke(null,new object[]{a[2]});
var game=core.GetType("AcrLauncher.Core.GameInstall").GetMethod("FromFolder",All).Invoke(null,new object[]{a[0]});
var RT=con.GetType("AcrLauncher.Content.ContentReader"); object r=null; foreach(var c in RT.GetConstructors(All)) if(c.GetParameters().Length==4) r=c.Invoke(new object[]{game,a[1],a[2],a[3]});
MethodInfo scan=null; foreach(var m in RT.GetMethods(All)) if(m.Name=="ScanLevel"){ scan=m; var s=""; foreach(var p in m.GetParameters()) s+=p.ParameterType.Name+" "+p.Name+", "; Console.WriteLine("ScanLevel("+s+")"); }
for(int i=5;i<a.Length;i++){ var ps=scan.GetParameters(); var v=new object[ps.Length]; v[0]=a[i]; object q; try{ q=scan.Invoke(r,v); }catch(TargetInvocationException e){ Console.WriteLine("!"+a[i]+" "+e.InnerException.Message); continue; }
 if(q==null){ Console.WriteLine("-"+a[i]+" "+v[1]); continue; } var rd=G(q,"Road"); var o=new System.Text.StringBuilder(); o.Append(a[i]+"|"+G(q,"Table")+"|"+G(q,"Level")+"\n"); int k=0; if(rd!=null) foreach(float[] p in (IEnumerable)G(rd,"Points")){ o.Append(N(p[0])+" "+N(p[1])+" "+N(p[2])+" "+N(p[3])+"\n"); k++; } File.WriteAllText(Path.Combine(a[4],a[i]+".road"),o.ToString()); Console.WriteLine(a[i]+" "+G(q,"Table")+" "+k); }
return 0; } }
