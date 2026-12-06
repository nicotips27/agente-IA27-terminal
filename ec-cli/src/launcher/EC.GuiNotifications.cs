// EC.GuiNotifications.cs - Sonidos locales heredados de IA27 Terminal.
// Reproduce WAV con winmm de forma asincrona: nunca bloquea el streaming ni el pipe.

using System;
using System.IO;
using System.Runtime.InteropServices;

namespace Estalingrado.EcCli
{
    internal static class EcNotificationSound
    {
        internal const string DoneSound = "Notificaciones 1.wav";
        internal const string ErrorSound = "Notificaciones error.wav";

        private const uint MB_ICONHAND = 0x00000010;
        private const uint MB_ICONASTERISK = 0x00000040;
        private const uint SND_ASYNC = 0x0001;
        private const uint SND_NODEFAULT = 0x0002;
        private const uint SND_FILENAME = 0x00020000;

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool MessageBeep(uint type);

        [DllImport("winmm.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool PlaySoundW(string sound, IntPtr module, uint flags);

        internal static bool Enabled { get; private set; }

        static EcNotificationSound()
        {
            Enabled = true;
        }

        internal static void SetEnabled(bool value)
        {
            Enabled = value;
            if (!value)
            {
                // Detiene cualquier aviso que todavia se este reproduciendo.
                try { PlaySoundW(null, IntPtr.Zero, SND_ASYNC | SND_NODEFAULT); }
                catch { }
            }
        }

        internal static void PlayCompleted()
        {
            Emit(DoneSound, MB_ICONASTERISK);
        }

        internal static void PlayAttention()
        {
            Emit(ErrorSound, MB_ICONHAND);
        }

        internal static void PlayError()
        {
            Emit(ErrorSound, MB_ICONHAND);
        }

        private static void Emit(string fileName, uint fallbackBeep)
        {
            if (!Enabled) { return; }

            bool played = false;
            string path = ResolveSoundPath(fileName);
            if (!String.IsNullOrEmpty(path))
            {
                try
                {
                    played = PlaySoundW(path, IntPtr.Zero,
                        SND_FILENAME | SND_ASYNC | SND_NODEFAULT);
                }
                catch (DllNotFoundException) { }
                catch (EntryPointNotFoundException) { }
                catch (ExternalException) { }
            }

            if (played) { return; }
            try { MessageBeep(fallbackBeep); }
            catch { }
        }

        /// <summary>
        /// Busca la carpeta notificacion junto al ejecutable y hasta tres niveles arriba.
        /// Asi funciona tanto desde la raiz del proyecto como desde una carpeta de publicacion.
        /// </summary>
        internal static string ResolveSoundPath(string fileName)
        {
            if (String.IsNullOrEmpty(fileName)) { return null; }
            try
            {
                DirectoryInfo directory = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
                for (int level = 0; level < 4 && directory != null; level++)
                {
                    string candidate = Path.Combine(directory.FullName, "notificacion", fileName);
                    if (File.Exists(candidate)) { return candidate; }
                    directory = directory.Parent;
                }
            }
            catch { }
            return null;
        }
    }
}
