// KeyFlip — постоянное место программы и её значка в трее.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace KeyFlip
{
    static class TrayHome
    {
        // Windows запоминает место значка в трее по пути к exe. Поэтому KeyFlip всегда
        // работает из одной и той же папки: если его запустили из «Загрузок» или с рабочего
        // стола, он копирует себя сюда и перезапускается. Обновления заменяют exe здесь же.
        public static string Dir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "KeyFlip"); }
        }
        public static string Exe { get { return Path.Combine(Dir, "KeyFlip.exe"); } }

        public static bool RunningFromHome
        {
            get { return string.Equals(Path.GetFullPath(Application.ExecutablePath), Path.GetFullPath(Exe), StringComparison.OrdinalIgnoreCase); }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool DeleteFile(string path);

        static Version FileVer(string path)
        {
            try { return new Version(FileVersionInfo.GetVersionInfo(path).FileVersion); }
            catch { return new Version(0, 0); }
        }

        /// <summary>
        /// Если KeyFlip запущен не из своей папки — копирует себя туда (не понижая версию)
        /// и запускает оттуда. true — текущий процесс должен завершиться.
        /// </summary>
        public static bool RelaunchFromHome(string[] args)
        {
            if (RunningFromHome || args.Contains("--portable")) return false;
            try
            {
                Directory.CreateDirectory(Dir);
                bool copy = !File.Exists(Exe) || FileVer(Application.ExecutablePath) >= FileVer(Exe);
                if (copy)
                {
                    try
                    {
                        File.Copy(Application.ExecutablePath, Exe, true);
                        DeleteFile(Exe + ":Zone.Identifier");   // метка «скачано из интернета»
                    }
                    catch (IOException) { if (!File.Exists(Exe)) return false; }   // уже запущен оттуда
                }
                // старый автозапуск мог указывать на прежнее место
                if (App.AutostartEnabled) App.SetAutostart(true, Exe);
                string a = string.Join(" ", args.Select(x => "\"" + x + "\"").ToArray());   // --updated оставляем: ждать закрытия старой копии
                Process.Start(new ProcessStartInfo(Exe, (a + " --moved").Trim()) { UseShellExecute = false });
                return true;
            }
            catch { return false; }   // не вышло — просто работаем отсюда
        }

        /// <summary>
        /// Windows 11 прячет новые значки под стрелку ^ и иногда «забывает» их.
        /// Помечаем значок KeyFlip как закреплённый на панели задач.
        /// </summary>
        public static void Pin()
        {
            try
            {
                using (var root = Registry.CurrentUser.OpenSubKey(@"Control Panel\NotifyIconSettings"))
                {
                    if (root == null) return;
                    foreach (var name in root.GetSubKeyNames())
                        using (var k = root.OpenSubKey(name, true))
                        {
                            var p = k == null ? null : k.GetValue("ExecutablePath") as string;
                            if (p != null && p.EndsWith("\\KeyFlip.exe", StringComparison.OrdinalIgnoreCase)
                                && !Equals(k.GetValue("IsPromoted"), 1))
                                k.SetValue("IsPromoted", 1, RegistryValueKind.DWord);
                        }
                }
            }
            catch { }
        }
    }
}
