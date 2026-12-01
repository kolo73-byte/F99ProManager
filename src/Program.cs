using System;
using System.Windows.Forms;

namespace F99ProManager
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += (s, e) =>
                MessageBox.Show("Errore imprevisto:\n\n" + e.Exception, "F99 Pro Manager", MessageBoxButtons.OK, MessageBoxIcon.Error);
            bool first;
            using (var mutex = new System.Threading.Mutex(true, "F99ProManager_SingleInstance", out first))
            {
                if (!first)
                {
                    MessageBox.Show("F99 Pro Manager è già aperto: due copie insieme si contenderebbero la tastiera.", "F99 Pro Manager",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                Application.Run(new MainForm());
            }
        }
    }
}
