using System;
using System.IO;
using System.Text.RegularExpressions;

namespace InvoiceMaker.Services
{
    public static class DraftFileGuard
    {
        private static readonly Regex ExpectedDraftFileName = new Regex(
            @"^staysync-invoice-(?:\d{13,19}|[0-9a-f]{32}|[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})\.json$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public static string OwnedDraftDirectory => Path.GetFullPath(
            Path.Combine(Path.GetTempPath(), "StaySync", "invoice-drafts"));

        public static bool IsOwnedDraftFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;

            try
            {
                var fullPath = Path.GetFullPath(path);
                var parent = Path.GetDirectoryName(fullPath);
                var fileName = Path.GetFileName(fullPath);
                return string.Equals(parent, OwnedDraftDirectory, StringComparison.OrdinalIgnoreCase)
                    && ExpectedDraftFileName.IsMatch(fileName);
            }
            catch (Exception exception) when (
                exception is ArgumentException ||
                exception is NotSupportedException ||
                exception is PathTooLongException)
            {
                return false;
            }
        }

        public static bool TryDeleteOwnedDraft(string path)
        {
            if (!IsOwnedDraftFile(path) || !File.Exists(path)) return false;

            try
            {
                File.Delete(path);
                return !File.Exists(path);
            }
            catch (IOException)
            {
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
        }
    }
}
