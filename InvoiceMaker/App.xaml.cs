using System.Windows;

using System;
using System.IO;
using InvoiceMaker.ViewModels;

namespace InvoiceMaker
{
    public partial class App : Application
    {
        private void Application_Startup(object sender, StartupEventArgs e)
        {
            string draftPath = null;
            foreach (var arg in e.Args)
                if (arg.StartsWith("--draft=", StringComparison.OrdinalIgnoreCase)) draftPath = arg.Substring(8);

            var window = new MainWindow();
            if (!string.IsNullOrWhiteSpace(draftPath) && File.Exists(draftPath) && window.DataContext is InvoiceViewModel vm)
            {
                try { vm.LoadDraft(draftPath); }
                finally { try { File.Delete(draftPath); } catch { } }
            }
            window.Show();
        }
    }
}
