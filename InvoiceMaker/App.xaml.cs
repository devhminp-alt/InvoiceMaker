using System.Windows;

using System;
using System.IO;
using InvoiceMaker.Services;
using InvoiceMaker.ViewModels;

namespace InvoiceMaker
{
    public partial class App : Application
    {
        private void Application_Startup(object sender, StartupEventArgs e)
        {
            string draftPath = null;
            string exportResultPath = null;
            foreach (var arg in e.Args)
            {
                if (arg.StartsWith("--draft=", StringComparison.OrdinalIgnoreCase)) draftPath = arg.Substring(8);
                if (arg.StartsWith("--export-result=", StringComparison.OrdinalIgnoreCase)) exportResultPath = arg.Substring(16);
            }

            var window = new MainWindow();
            if (window.DataContext is InvoiceViewModel exportVm) exportVm.SetExportResultPath(exportResultPath);
            if (!string.IsNullOrWhiteSpace(draftPath) && File.Exists(draftPath) && window.DataContext is InvoiceViewModel vm)
            {
                try { vm.LoadDraft(draftPath); }
                finally { DraftFileGuard.TryDeleteOwnedDraft(draftPath); }
            }
            window.Show();
        }
    }
}
