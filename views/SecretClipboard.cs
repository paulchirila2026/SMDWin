using System;
using System.IO;

namespace SMDWin.Views
{
    /// <summary>Copies a password or a recovery key so that Windows does not keep it: not in the clipboard history (Win+V), not sent to the
    /// user's other devices.</summary>
    internal static class SecretClipboard
    {
        public static bool Copy(string text)
        {
            try
            {
                System.Windows.Clipboard.SetDataObject(Data(text), copy: true);
                return true;
            }
            catch (Exception ex) { SMDWin.Services.AppLogger.Warning(ex, "SecretClipboard.Copy"); return false; }
        }

        internal static System.Windows.DataObject Data(string text)
        {
            var d = new System.Windows.DataObject();
            d.SetText(text);
            // the marks Windows documents for this ("Cloud Clipboard and Clipboard History Formats"): a DWORD 0 = no
            foreach (var mark in new[] { "ExcludeClipboardContentFromMonitorProcessing", "CanIncludeInClipboardHistory", "CanUploadToCloudClipboard" })
                d.SetData(mark, new MemoryStream(BitConverter.GetBytes(0)));
            return d;
        }
    }
}
