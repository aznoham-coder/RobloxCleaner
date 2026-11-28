using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace RobloxCleanerPopup
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }

    internal class MainForm : Form
    {
        private enum Scope { Both, StandardOnly, TotalOnly }

        private sealed class Target
        {
            public string Name;
            public string Path;
            public bool IsDirectory;
            public Scope Scope;
        }

        private static readonly List<Target> Targets = new List<Target>();
        private static readonly List<string> AllowedRoots = new List<string>();

        private static string BaseDir;
        private static string UserProfile;
        private static string TempRoot;

        private readonly TextBox _confirm = new TextBox();
        private readonly Button _clean = new Button();
        private readonly Label _status = new Label();

        public MainForm()
        {
            BaseDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
            UserProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            TempRoot = Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar);

            AllowedRoots.Add(Normalize(UserProfile));
            AllowedRoots.Add(Normalize(BaseDir));
            AllowedRoots.Add(Normalize(TempRoot));
            AllowedRoots.Add(Normalize(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)));
            AllowedRoots.Add(Normalize(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms)));
            AllowedRoots.RemoveAll(string.IsNullOrWhiteSpace);

            BuildTargets();

            Text = "Roblox Cleaner";
            Size = new Size(520, 230);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;

            Label intro = new Label
            {
                Text = "Tape OUI ou TOUT SUPPRIMER, puis clique sur Nettoyer :",
                AutoSize = true,
                Location = new Point(20, 22)
            };

            _confirm.Location = new Point(20, 50);
            _confirm.Size = new Size(360, 26);
            _confirm.Font = new Font("Segoe UI", 11F);

            _clean.Text = "Nettoyer";
            _clean.Location = new Point(395, 50);
            _clean.Size = new Size(95, 26);
            _clean.Click += Clean_Click;

            _status.Location = new Point(20, 98);
            _status.Size = new Size(470, 70);
            _status.Text = "OUI = cache, logs, TEMP, captures et sessions. TOUT SUPPRIMER = client, raccourcis et scripts aussi.";
            _status.ForeColor = Color.FromArgb(120, 120, 120);

            Controls.Add(intro);
            Controls.Add(_confirm);
            Controls.Add(_clean);
            Controls.Add(_status);
            AcceptButton = _clean;
        }

        private void Clean_Click(object sender, EventArgs e)
        {
            string value = _confirm.Text.Trim();
            if (value.Length == 0)
            {
                SetStatus("Tape d'abord OUI ou TOUT SUPPRIMER.", Color.OrangeRed);
                return;
            }

            bool total = value.Equals("TOUT SUPPRIMER", StringComparison.OrdinalIgnoreCase);
            bool standard = value.Equals("OUI", StringComparison.OrdinalIgnoreCase);
            if (!total && !standard)
            {
                SetStatus("Reponse inattendue. Tape exactement OUI ou TOUT SUPPRIMER.", Color.OrangeRed);
                return;
            }

            _clean.Enabled = false;
            try
            {
                string preview = BuildPreview(total);
                string backup = total ? BackupScriptsFolder() : string.Empty;
                bool backupOk = !backup.StartsWith("ERREUR", StringComparison.Ordinal);
                string result = Clean(total, backupOk);

                string text = preview + Environment.NewLine + result;
                if (backup.Length > 0) text += Environment.NewLine + "Scripts : " + backup;
                SetStatus(text, Color.SeaGreen);
            }
            catch (Exception ex)
            {
                SetStatus("Erreur : " + ex.Message, Color.OrangeRed);
            }
            finally
            {
                _clean.Enabled = true;
            }
        }

        private void SetStatus(string text, Color colour)
        {
            _status.Text = text;
            _status.ForeColor = colour;
        }

        private static void BuildTargets()
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);

            Add("Cache Roblox", Path.Combine(local, "Roblox", "cache"), true, Scope.StandardOnly);
            Add("Journaux", Path.Combine(local, "Roblox", "logs"), true, Scope.StandardOnly);
            Add("Rapports de crash", Path.Combine(local, "Roblox", "CrashReports"), true, Scope.StandardOnly);
            Add("Captures (local)", Path.Combine(local, "Roblox", "screenshots"), true, Scope.StandardOnly);
            Add("Donnees locales / sessions", Path.Combine(local, "Roblox", "Local Storage"), true, Scope.StandardOnly);
            Add("Parametres (Roaming)", Path.Combine(roaming, "Roblox"), true, Scope.Both);
            Add("Captures (Images)", Path.Combine(pictures, "Roblox"), true, Scope.Both);
            Add("TEMP Roblox", Path.Combine(TempRoot, "Roblox"), true, Scope.Both);

            if (Directory.Exists(TempRoot))
            {
                foreach (string entry in Directory.GetFileSystemEntries(TempRoot))
                {
                    string name = Path.GetFileName(entry);
                    if (name.StartsWith("roblox", StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(entry, Path.Combine(TempRoot, "Roblox"), StringComparison.OrdinalIgnoreCase))
                        Add("TEMP : " + name, entry, Directory.Exists(entry), Scope.Both);
                }
            }

            Add("Client installe (Versions)", Path.Combine(local, "Roblox", "Versions"), true, Scope.TotalOnly);
            Add("Racine Roblox (LocalAppData)", Path.Combine(local, "Roblox"), true, Scope.TotalOnly);

            foreach (string dir in ShortcutDirectories())
            {
                if (!Directory.Exists(dir)) continue;
                foreach (string lnk in Directory.GetFiles(dir, "*.lnk", SearchOption.AllDirectories))
                    if (Path.GetFileName(lnk).IndexOf("roblox", StringComparison.OrdinalIgnoreCase) >= 0)
                        Add("Raccourci : " + Path.GetFileName(lnk), lnk, false, Scope.TotalOnly);
            }

            Add("SCRIPT ROBLOX (projet)", Path.Combine(BaseDir, "SCRIPT ROBLOX"), true, Scope.TotalOnly);
        }

        private static IEnumerable<string> ShortcutDirectories()
        {
            yield return Path.Combine(UserProfile, "Desktop");
            yield return Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Microsoft", "Windows", "Start Menu", "Programs");
            yield return Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms);
        }

        private static void Add(string name, string path, bool isDir, Scope scope)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            if (Targets.Any(t => string.Equals(t.Path, path, StringComparison.OrdinalIgnoreCase))) return;
            Targets.Add(new Target { Name = name, Path = path, IsDirectory = isDir, Scope = scope });
        }

        private static bool IsSelected(Target t, bool total)
        {
            if (t.Scope == Scope.Both) return true;
            if (total) return t.Scope == Scope.TotalOnly;
            return t.Scope == Scope.StandardOnly;
        }

        private static string BuildPreview(bool total)
        {
            var lines = new List<string>();
            int count = 0;
            long bytes = 0;

            foreach (Target t in Targets.Where(x => IsSelected(x, total)))
            {
                if (!Exists(t)) continue;
                long size = SafeSize(t);
                bytes += size;
                count++;
                lines.Add("  - " + t.Name + " : " + FormatSize(size));
            }

            lines.Insert(0, count == 0
                ? "Apercu : aucun element trouve."
                : "Apercu : " + count + " element(s), " + FormatSize(bytes));
            return string.Join(Environment.NewLine, lines);
        }

        private static string Clean(bool total, bool backupOk)
        {
            int ok = 0;
            int fail = 0;
            var problems = new List<string>();

            foreach (Target t in Targets.Where(x => IsSelected(x, total)))
            {
                if (!Exists(t)) continue;

                if (t.Name.StartsWith("SCRIPT ROBLOX", StringComparison.OrdinalIgnoreCase) && !backupOk)
                {
                    problems.Add("Ignore (sauvegarde impossible) : " + t.Path);
                    fail++;
                    continue;
                }

                if (!IsSafe(t.Path))
                {
                    problems.Add("Refuse (hors perimeter) : " + t.Path);
                    fail++;
                    continue;
                }

                try
                {
                    FileAttributes attr = File.GetAttributes(t.Path);
                    if ((attr & FileAttributes.ReparsePoint) != 0)
                    {
                        problems.Add("Refuse (lien/jonction) : " + t.Path);
                        fail++;
                        continue;
                    }

                    if (t.IsDirectory) Directory.Delete(t.Path, true);
                    else File.Delete(t.Path);
                    ok++;
                }
                catch (Exception ex)
                {
                    problems.Add("Echec : " + t.Path + " -> " + ex.Message);
                    fail++;
                }
            }

            string result = "Resultat : " + ok + " supprime(s), " + fail + " echec(s).";
            if (problems.Count > 0)
                result += Environment.NewLine + string.Join(Environment.NewLine, problems.Take(5));
            return result;
        }

        private static string BackupScriptsFolder()
        {
            Target scripts = Targets.FirstOrDefault(t => t.Name.StartsWith("SCRIPT ROBLOX", StringComparison.OrdinalIgnoreCase));
            if (scripts == null || !Directory.Exists(scripts.Path)) return string.Empty;

            string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if (string.IsNullOrWhiteSpace(docs)) docs = UserProfile;
            string backup = Path.Combine(docs, "RobloxCleaner-Backup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));

            try
            {
                CopyDirectory(scripts.Path, backup);
                return backup;
            }
            catch (Exception ex)
            {
                return "ERREUR : sauvegarde impossible (" + ex.Message + "). Scripts conserves.";
            }
        }

        private static void CopyDirectory(string source, string destination)
        {
            Directory.CreateDirectory(destination);
            foreach (string file in Directory.GetFiles(source))
                File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), true);
            foreach (string dir in Directory.GetDirectories(source))
                CopyDirectory(dir, Path.Combine(destination, Path.GetFileName(dir)));
        }

        private static bool Exists(Target t)
        {
            return t.IsDirectory ? Directory.Exists(t.Path) : File.Exists(t.Path);
        }

        private static long SafeSize(Target t)
        {
            try
            {
                if (!t.IsDirectory) return new FileInfo(t.Path).Length;
                long sum = 0;
                foreach (string f in Directory.GetFiles(t.Path, "*", SearchOption.AllDirectories))
                {
                    try { sum += new FileInfo(f).Length; } catch { }
                }
                return sum;
            }
            catch { return 0; }
        }

        private static string FormatSize(long bytes)
        {
            if (bytes < 1024) return bytes + " o";
            if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("0.0") + " Ko";
            if (bytes < 1024L * 1024 * 1024) return (bytes / (1024.0 * 1024)).ToString("0.0") + " Mo";
            return (bytes / (1024.0 * 1024 * 1024)).ToString("0.00") + " Go";
        }

        private static string Normalize(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return string.Empty;
            try { return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar); }
            catch { return string.Empty; }
        }

        private static bool IsSafe(string path)
        {
            string full;
            try { full = Path.GetFullPath(path); }
            catch { return false; }

            string trimmed = full.TrimEnd(Path.DirectorySeparatorChar);
            if (trimmed.Length <= 3) return false;
            if (string.Equals(trimmed, Normalize(UserProfile), StringComparison.OrdinalIgnoreCase)) return false;
            if (string.Equals(trimmed, Normalize(BaseDir), StringComparison.OrdinalIgnoreCase)) return false;

            foreach (string root in AllowedRoots)
            {
                if (string.IsNullOrEmpty(root)) continue;
                if (full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }
    }
}
