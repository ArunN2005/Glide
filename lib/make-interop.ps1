# Generates the UI Automation interop assembly from this PC's own UIAutomationCore.dll (Windows PowerShell 5.1).
$src = @'
using System; using System.Reflection; using System.Runtime.InteropServices;
public class Sink : ITypeLibImporterNotifySink {
  public void ReportEvent(ImporterEventKind k,int c,string m){}
  public Assembly ResolveRef(object o){return null;}
}
public static class Tlb {
  [DllImport("oleaut32",CharSet=CharSet.Unicode,PreserveSig=false)] static extern void LoadTypeLibEx(string f,int k,[MarshalAs(UnmanagedType.Interface)] out object t);
  public static void Make(string dll,string dir){
    object t; LoadTypeLibEx(dll,2,out t);
    Environment.CurrentDirectory=dir;
    var b=new TypeLibConverter().ConvertTypeLibToAssembly(t,"Interop.UIAutomationClient.dll",TypeLibImporterFlags.None,new Sink(),null,null,"UIAutomationClient",null);
    b.Save("Interop.UIAutomationClient.dll");
  }
}
'@
Add-Type -TypeDefinition $src
[Tlb]::Make("$env:WINDIR\System32\UIAutomationCore.dll",$PSScriptRoot)
