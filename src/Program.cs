using System;
using System.Reflection;
using System.Windows.Forms;

[assembly: AssemblyTitle("ASCII Video Studio")]
[assembly: AssemblyProduct("ASCII Video Studio")]
[assembly: AssemblyVersion("1.0.0.0")]

namespace AsciiVideoStudio
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            MF.Check(MF.MFStartup(MF.Version, 0));
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            var form = new MainForm();
            if (args.Length > 0) form.Shown += (s, e) => form.OpenFile(args[0]);   // "Open with…" / drag onto the exe
            Application.Run(form);
            MF.MFShutdown();
        }
    }
}
