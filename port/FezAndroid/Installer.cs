using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using Android.Content;
using Android.OS;
using Android.Provider;
using Android.Util;
using Microsoft.Win32.SafeHandles;
using Uri = Android.Net.Uri;

namespace FezAndroid
{
    public sealed class InstallException : Exception { public InstallException(string m) : base(m) { } }

    /// Copies the player's own FEZ into the app's private storage and patches those copies on the phone.
    sealed class Installer
    {
        readonly Context c; readonly Action<string, float> progress;
        public Installer(Context context, Action<string, float> report) { c = context; progress = report; }

        static string Dir(Context c, string n) => Path.Combine(c.FilesDir.AbsolutePath, n);
        public static string SaveDir(Context c) => Path.Combine(Dir(c, "user"), "FEZ");
        /// The original DLLs go in a subfolder: right next to Content, .NET would load them instead of the patched ones.
        static string Place(string rel) => Patcher.GameFiles.Contains(rel) ? "original/" + rel : rel;
        static bool Complete(string game) => Patcher.GameFiles.All(f => File.Exists(Path.Combine(game, Place(f)))) && Directory.Exists(Path.Combine(game, "Content"));
        public static bool HasGame(Context c) => Complete(Dir(c, "game"));

        /// Changes whenever the shim or the patcher does, so an app update repatches by itself.
        static string Stamp(Context c)
        {
            using var s = c.Assets.Open("FezShims.dll");
            return Convert.ToHexString(SHA256.HashData(s))[..16] + typeof(Patcher).Module.ModuleVersionId;
        }
        public static bool IsPatched(Context c) => File.Exists(Dir(c, "patched/stamp")) && File.ReadAllText(Dir(c, "patched/stamp")) == Stamp(c);

        public void Patch()
        {
            progress("Preparing FEZ for this phone...", -1);
            string shim = Path.Combine(c.CacheDir.AbsolutePath, "FezShims.dll"), tmp = Dir(c, "patched.tmp"), done = Dir(c, "patched");
            using (var i = c.Assets.Open("FezShims.dll")) using (var o = File.Create(shim)) i.CopyTo(o);
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            Patcher.Patch(Dir(c, "game/original"), shim, tmp, _ => { });
            File.WriteAllText(Path.Combine(tmp, "stamp"), Stamp(c));
            if (Directory.Exists(done)) Directory.Delete(done, true);
            Directory.Move(tmp, done);
        }

        static bool Wanted(string rel) => Patcher.GameFiles.Contains(rel) || rel == "gamecontrollerdb.txt" || rel.StartsWith("Content/");

        public void ImportZip(Uri uri)
        {
            progress("Reading the zip...", -1);
            using var pfd = c.ContentResolver.OpenFileDescriptor(uri, "r") ?? throw new InstallException("Could not open that file.");
            using var fs = new FileStream(new SafeFileHandle((IntPtr)pfd.DetachFd(), true), FileAccess.Read);
            ZipArchive zip;
            try { zip = new ZipArchive(fs, ZipArchiveMode.Read); } catch (InvalidDataException) { throw new InstallException("That file is not a zip."); }
            using (zip)
            {
                string Name(ZipArchiveEntry e) => e.FullName.Replace('\\', '/');
                var exe = zip.Entries.Where(e => Name(e).Split('/').Last() == "FEZ.exe").OrderBy(e => e.FullName.Length).FirstOrDefault() ?? throw new InstallException("There is no FEZ.exe in that zip.");
                string root = Name(exe)[..^"FEZ.exe".Length];
                Copy(zip.Entries.Where(e => Name(e).StartsWith(root) && !Name(e).EndsWith("/")).Select(e => (Name(e)[root.Length..], e.Length, (Func<Stream>)e.Open)));
            }
        }

        public void ImportFolder(Uri tree)
        {
            progress("Looking for FEZ in that folder...", -1);
            string root = Find(tree, DocumentsContract.GetTreeDocumentId(tree), 3) ?? throw new InstallException("There is no FEZ.exe with a Content folder in there.");
            var files = new List<(string, long, Func<Stream>)>();
            void Walk(string id, string rel)
            {
                foreach (var d in List(tree, id))
                    if (d.dir) { if (rel != "" || d.name == "Content") Walk(d.id, rel + d.name + "/"); }
                    else files.Add((rel + d.name, d.size, () => c.ContentResolver.OpenInputStream(DocumentsContract.BuildDocumentUriUsingTree(tree, d.id))));
            }
            Walk(root, ""); Copy(files);
        }

        void Copy(IEnumerable<(string rel, long size, Func<Stream> open)> source)
        {
            var files = source.Where(f => Wanted(f.rel)).ToList(); long total = files.Sum(f => Math.Max(0, f.size)), done = 0;
            string tmp = Dir(c, "game.importing"), game = Dir(c, "game");
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            long free = new StatFs(c.FilesDir.AbsolutePath).AvailableBytes, need = total + (64L << 20);
            if (free < need) throw new InstallException($"Not enough space: {need >> 20} MB needed, {free >> 20} MB free.");
            try
            {
                var buf = new byte[1 << 20]; string home = Path.GetFullPath(tmp) + "/";
                foreach (var f in files)
                {
                    string to = Path.GetFullPath(Path.Combine(tmp, Place(f.rel)));
                    if (!to.StartsWith(home)) throw new InstallException("That zip has unsafe file names.");
                    Directory.CreateDirectory(Path.GetDirectoryName(to));
                    using var i = f.open(); using var o = File.Create(to);
                    for (int n; (n = i.Read(buf, 0, buf.Length)) > 0;) { o.Write(buf, 0, n); done += n; progress("Copying FEZ...", total > 0 ? Math.Min(1, done / (float)total) : -1); }
                }
                if (!Complete(tmp)) throw new InstallException("Some FEZ files are missing. Use the whole folder of the Steam version (1.12).");
                if (Directory.Exists(game)) Directory.Delete(game, true);
                Directory.Move(tmp, game);
            }
            catch { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); throw; }
        }

        public int ExportSaves(Uri tree)
        {
            var saves = Directory.Exists(SaveDir(c)) ? Directory.GetFiles(SaveDir(c), "SaveSlot?") : Array.Empty<string>();
            if (saves.Length == 0) throw new InstallException("There are no saves yet.");
            string root = DocumentsContract.GetTreeDocumentId(tree); var there = List(tree, root); Uri parent = DocumentsContract.BuildDocumentUriUsingTree(tree, root);
            foreach (string s in saves)
            {
                string name = Path.GetFileName(s); var old = there.FirstOrDefault(d => d.name == name);
                Uri to = old.id != null ? DocumentsContract.BuildDocumentUriUsingTree(tree, old.id) : DocumentsContract.CreateDocument(c.ContentResolver, parent, "application/octet-stream", name);
                using var o = c.ContentResolver.OpenOutputStream(to, "wt"); using var i = File.OpenRead(s); i.CopyTo(o);
            }
            return saves.Length;
        }

        /// Takes SaveSlot0..2 from a folder. The current saves are kept in files/user/save-backup-<time>.
        public int ImportSaves(Uri tree)
        {
            var found = List(tree, DocumentsContract.GetTreeDocumentId(tree)).Where(d => !d.dir && d.name is "SaveSlot0" or "SaveSlot1" or "SaveSlot2").ToList();
            if (found.Count == 0) throw new InstallException("There is no SaveSlot0, 1 or 2 in that folder.");
            string dir = SaveDir(c), backup = Dir(c, "user/save-backup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(dir); Directory.CreateDirectory(backup);
            foreach (string f in Directory.GetFiles(dir, "SaveSlot*")) File.Copy(f, Path.Combine(backup, Path.GetFileName(f)));
            foreach (var d in found)
            {
                using var i = c.ContentResolver.OpenInputStream(DocumentsContract.BuildDocumentUriUsingTree(tree, d.id)); using var o = File.Create(Path.Combine(dir, d.name)); i.CopyTo(o);
            }
            return found.Count;
        }

        string Find(Uri tree, string id, int depth)
        {
            var l = List(tree, id);
            if (l.Any(d => d.name == "FEZ.exe") && l.Any(d => d.dir && d.name == "Content")) return id;
            return depth == 0 ? null : l.Where(d => d.dir).Select(d => Find(tree, d.id, depth - 1)).FirstOrDefault(x => x != null);
        }

        List<(string id, string name, bool dir, long size)> List(Uri tree, string id)
        {
            var r = new List<(string, string, bool, long)>();
            using var q = c.ContentResolver.Query(DocumentsContract.BuildChildDocumentsUriUsingTree(tree, id),
                new[] { DocumentsContract.Document.ColumnDocumentId, DocumentsContract.Document.ColumnDisplayName, DocumentsContract.Document.ColumnMimeType, DocumentsContract.Document.ColumnSize }, null, null, null);
            while (q != null && q.MoveToNext()) r.Add((q.GetString(0), q.GetString(1) ?? "", q.GetString(2) == DocumentsContract.Document.MimeTypeDir, q.IsNull(3) ? -1 : q.GetLong(3)));
            return r;
        }
    }
}
