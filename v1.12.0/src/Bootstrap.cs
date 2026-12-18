using System;
using System.IO;
using System.Reflection;

namespace Toolbox
{
    // Dependencies are embedded so the user receives only one executable.
    public static class Bootstrap
    {
        [STAThread]
        public static int Main(string[] args)
        {
            AppDomain.CurrentDomain.AssemblyResolve += Resolve;
            try { return Entry.Run(args); }
            catch (Exception ex)
            {
                string file = Path.Combine(Path.GetTempPath(), "Toolbox-startup-error.txt");
                File.WriteAllText(file, ex.ToString());
                if (Array.IndexOf(args, "--verify") < 0) System.Windows.MessageBox.Show("启动失败，详情：\n" + file + "\n" + ex.Message);
                return 1;
            }
        }
        private static Assembly Resolve(object sender, ResolveEventArgs args)
        {
            string name = new AssemblyName(args.Name).Name;
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Dependencies." + name + ".dll"))
            {
                if (stream == null) return null;
                using (MemoryStream memory = new MemoryStream()) { stream.CopyTo(memory); return Assembly.Load(memory.ToArray()); }
            }
        }
    }
}
