using System;
using System.Windows;
using Serilog;

namespace FourTaste.WPF.Services
{
    public interface IClipboardService
    {
        bool TryGetText(out string text);

        bool TrySetText(string text);
    }

    public sealed class WpfClipboardService : IClipboardService
    {
        public bool TryGetText(out string text)
        {
            text = string.Empty;

            try
            {
                if (!Clipboard.ContainsText())
                {
                    return false;
                }

                text = Clipboard.GetText();
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public bool TrySetText(string text)
        {
            try
            {
                Clipboard.SetText(text);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}