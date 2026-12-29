// A private rich-text window for tests: the same control family as Notepad, holding only made-up text.
using System;using System.Runtime.InteropServices;using System.Windows.Forms;
class Rich:RichTextBox{[DllImport("kernel32",CharSet=CharSet.Unicode)]static extern IntPtr LoadLibrary(string s);
 protected override CreateParams CreateParams{get{LoadLibrary("msftedit.dll");var p=base.CreateParams;p.ClassName="RICHEDIT50W";return p;}}}
static class P{[STAThread]static void Main(string[] a){var f=new Form{Text="Glide test editor",Width=700,Height=420,StartPosition=FormStartPosition.Manual,Left=120,Top=80};
 var r=new Rich{Dock=DockStyle.Fill,Text=a.Length>0?a[0]:""};f.Controls.Add(r);
 r.KeyDown+=(s,e)=>{if(e.Control&&e.KeyCode==Keys.N){r.Clear();e.SuppressKeyPress=true;}};
 var t=new Timer{Interval=60000};t.Tick+=(s,e)=>f.Close();t.Start();f.Shown+=(s,e)=>{f.Activate();r.Focus();Console.WriteLine("ready");};Application.Run(f);}}
