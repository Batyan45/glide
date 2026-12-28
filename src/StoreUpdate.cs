using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Windows.Data.Json;

namespace RustyGestures
{
    // rustyfiles verifies and installs the package. Follow only its local version pointer.
    internal sealed class StoreUpdate : IDisposable
    {
        const string Manifest = "installed.json", Exe = "rfglide.exe";
        static readonly Version current = new Version(typeof(Program).Assembly.GetName().Version.ToString(3));
        readonly string root;
        readonly FileSystemWatcher watcher;
        volatile bool changed;

        static string StoreRoot()
        {
            string parent = Program.Isolated ? Path.Combine(Program.Profile, "addons") :
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "rustyfiles-addons");
            string root = Path.GetFullPath(Path.Combine(parent, "rfglide"));
            string expected = Path.Combine(root, current.ToString(3), Exe);
            return string.Equals(expected, Application.ExecutablePath, StringComparison.OrdinalIgnoreCase) ? root : null;
        }

        internal static Version Installed(string root)
        {
            var file = new FileInfo(Path.Combine(root, Manifest));
            if (!file.Exists || file.Length > 4096) return null;
            JsonObject entry;
            if (!JsonObject.TryParse(File.ReadAllText(file.FullName), out entry) ||
                entry.GetNamedString("exe", "") != Exe) return null;
            string raw = entry.GetNamedString("version", "");
            Version v;
            return Version.TryParse(raw, out v) && v.Build >= 0 && v.Revision < 0 && v.ToString() == raw ? v : null;
        }

        // 1.6.1 already listens for a graceful exit. Never signal a manual copy or a different profile.
        internal static void TakeOver(string instance)
        {
            try
            {
                string root = StoreRoot();
                if (root == null || Installed(root) != current) return;
                EventWaitHandle exit;
                if (!EventWaitHandle.TryOpenExisting(instance + "exit", out exit)) return;
                using (exit)
                using (var self = Process.GetCurrentProcess())
                {
                    foreach (var other in Process.GetProcessesByName("rfglide"))
                    using (other)
                    {
                        try
                        {
                            if (other.Id == self.Id || other.SessionId != self.SessionId) continue;
                            var path = new FileInfo(other.MainModule.FileName);
                            Version old;
                            if (!Version.TryParse(path.Directory.Name, out old) || old.Build < 0 ||
                                old.Revision >= 0 || old >= current ||
                                !string.Equals(path.FullName, Path.Combine(root, old.ToString(), Exe), StringComparison.OrdinalIgnoreCase)) continue;
                            exit.Set();
                            other.WaitForExit(4000);
                            return;
                        }
                        catch (System.ComponentModel.Win32Exception) { }
                        catch (InvalidOperationException) { }
                    }
                }
            }
            catch (Exception) { } // Fall back to the normal single-instance request.
        }

        internal StoreUpdate()
        {
            try
            {
                root = StoreRoot();
                if (root == null) return;
                watcher = new FileSystemWatcher(root, Manifest);
                watcher.Changed += Mark;
                watcher.Created += Mark;
                watcher.Renamed += Mark;
                watcher.EnableRaisingEvents = true;
                changed = true;
            }
            catch (Exception) { } // Opening an update manually still works without a watcher.
        }

        void Mark(object sender, FileSystemEventArgs e) { changed = true; }

        internal void Check(bool visible)
        {
            if (!changed) return;
            changed = false;
            try
            {
                var next = Installed(root);
                if (next == null || next <= current) return;
                string dir = Path.Combine(root, next.ToString());
                string exe = Path.Combine(dir, Exe);
                if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0 ||
                    (File.GetAttributes(exe) & FileAttributes.ReparsePoint) != 0) return;
                var app = AssemblyName.GetAssemblyName(exe);
                if (app.Name != "rfglide" || app.Version.ToString(3) != next.ToString()) return;
                using (Process.Start(new ProcessStartInfo(exe, visible ? "" : "--background") {
                    UseShellExecute = false, WorkingDirectory = dir })) { }
            }
            catch (Exception) { } // A failed start must leave the running instance available.
        }

        public void Dispose() { if (watcher != null) watcher.Dispose(); }
    }
}
