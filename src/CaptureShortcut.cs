using System;
using System.Windows.Forms;

namespace Bean
{
    static class CaptureShortcut
    {
        internal const Keys Default = Keys.Control | Keys.Alt | Keys.B;
        internal static readonly Keys[] ModifierChoices = {
            Keys.Control | Keys.Alt, Keys.Control | Keys.Shift, Keys.Alt | Keys.Shift,
            Keys.Control | Keys.Alt | Keys.Shift, Keys.Control, Keys.Alt
        };

        internal static bool IsKey(Keys key)
        {
            return (key >= Keys.A && key <= Keys.Z) || (key >= Keys.D0 && key <= Keys.D9) ||
                (key >= Keys.F1 && key <= Keys.F11);
        }

        internal static bool Valid(Keys chord)
        {
            return Array.IndexOf(ModifierChoices, chord & Keys.Modifiers) >= 0 && IsKey(chord & Keys.KeyCode);
        }

        internal static string Label(Keys chord)
        {
            string text = "";
            if ((chord & Keys.Control) != 0) text += "Ctrl+";
            if ((chord & Keys.Alt) != 0) text += "Alt+";
            if ((chord & Keys.Shift) != 0) text += "Shift+";
            Keys key = chord & Keys.KeyCode;
            if (key == Keys.None) return text.TrimEnd('+');
            return text + (key >= Keys.D0 && key <= Keys.D9 ? ((int)key - (int)Keys.D0).ToString() : key.ToString());
        }

        internal static uint NativeModifiers(Keys chord)
        {
            uint value = 0x4000; // MOD_NOREPEAT
            if ((chord & Keys.Alt) != 0) value |= 1;
            if ((chord & Keys.Control) != 0) value |= 2;
            if ((chord & Keys.Shift) != 0) value |= 4;
            return value;
        }
    }
}
