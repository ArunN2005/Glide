// A made-up window for tests. stuck: stops answering after a moment, as a hung program does. brief: closes itself.
using System;using System.Threading;using System.Windows.Forms;
static class P{[STAThread]static void Main(string[] a){var kind=a[0];var f=new Form{Text="Glide test "+kind,Width=500,Height=300,StartPosition=FormStartPosition.Manual,Left=300,Top=200};f.Controls.Add(new Button{Text="Nothing here",Width=200});
 var t=new System.Windows.Forms.Timer{Interval=int.Parse(a[1])};t.Tick+=(s,e)=>{t.Stop();if(kind=="stuck")Thread.Sleep(60000);f.Close();};t.Start();f.Shown+=(s,e)=>{f.Activate();Console.WriteLine("ready");};Application.Run(f);}}
