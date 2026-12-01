using System.IO.Compression;
using System.Text;
using System.Text.Json;

using ZeroStrap.Utility;

namespace ZeroStrap.Backup
{
    /// <summary>
    /// Creates, validates, lists, restores and prunes <c>.zsbackup</c> files (a zip with a <c>manifest.json</c> and one folder per part).
    /// Pure file logic over <see cref="BackupRoots"/>; no UI, no App state.
    /// </summary>
    public sealed class BackupEngine
    {
        public const string Extension = ".zsbackup";
        public const int DefaultKeepAutomatic = 10;
        private const long MaxManifestBytes = 1024 * 1024;

        private readonly BackupRoots _roots;
        private readonly string _appVersion;
        private readonly Func<DateTime> _utcNow;
        private readonly Action<string> _log;

        /// <summary>Test seam: called with the item's archive path just before it is swapped; throwing simulates a failed replace.</summary>
        internal Action<string>? FaultBeforeCommit { get; set; }

        public BackupRoots Roots => _roots;

        public BackupEngine(BackupRoots roots, string appVersion, Func<DateTime>? utcNow = null, Action<string>? log = null)
        {
            _roots = roots;
            _appVersion = appVersion;
            _utcNow = utcNow ?? (() => DateTime.UtcNow);
            _log = log ?? (_ => { });
        }

        // ---------------------------------------------------------------- create

        private sealed record SourceFile(string EntryName, string FullPath, string PartId);

        /// <summary>Writes a backup of everything that exists into the Backups folder and returns its path.</summary>
        public string Create(bool automatic = false)
        {
            Directory.CreateDirectory(_roots.BackupsDirectory);

            var files = CollectFiles();
            var created = _utcNow();

            var manifest = new BackupManifest
            {
                Schema = BackupManifest.CurrentSchema,
                AppVersion = _appVersion,
                CreatedUtc = created,
                Automatic = automatic,
            };

            foreach (var id in BackupPartIds.All)
            {
                var ofPart = files.Where(f => f.PartId == id).ToList();

                if (ofPart.Count == 0)
                    continue;

                long bytes = 0;
                foreach (var f in ofPart)
                {
                    try { bytes += new FileInfo(f.FullPath).Length; } catch { /* sized below as 0 */ }
                }

                manifest.Parts.Add(new BackupManifestPart { Id = id, Files = ofPart.Count, Bytes = bytes });
            }

            string temp = Path.Combine(_roots.BackupsDirectory, ".tmp-" + Guid.NewGuid().ToString("N"));

            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
                {
                    var manifestEntry = zip.CreateEntry(BackupManifest.FileName, CompressionLevel.Optimal);
                    using (var w = manifestEntry.Open())
                    {
                        var json = JsonSerializer.SerializeToUtf8Bytes(manifest, BackupManifest.JsonOptions);
                        w.Write(json, 0, json.Length);
                    }

                    foreach (var file in files)
                    {
                        var entry = zip.CreateEntry(file.EntryName, CompressionLevel.Optimal);

                        try
                        {
                            var modified = File.GetLastWriteTime(file.FullPath);
                            entry.LastWriteTime = modified.Year < 1980 ? new DateTime(1980, 1, 1) : modified;
                        }
                        catch { /* keep default */ }

                        using var input = new FileStream(file.FullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                        using var output = entry.Open();
                        input.CopyTo(output);
                    }
                }

                string finalPath = UniquePath(_roots.BackupsDirectory, StampedName(created, automatic));
                File.Move(temp, finalPath);
                _log($"Backup created: {finalPath} ({files.Count} files)");
                return finalPath;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                TryDeleteFile(temp);
                throw new BackupException("Could not create the backup: " + ex.Message, ex);
            }
            catch
            {
                TryDeleteFile(temp);
                throw;
            }
        }

        private static string StampedName(DateTime createdUtc, bool automatic) =>
            "ZeroStrap-" + createdUtc.ToLocalTime().ToString("yyyyMMdd-HHmmss") + (automatic ? "-auto" : "");

        private static string UniquePath(string directory, string stem)
        {
            string path = Path.Combine(directory, stem + Extension);

            for (int n = 2; File.Exists(path); n++)
            {
                // keep "-auto" last so the name still reads as an automatic backup
                string unique = stem.EndsWith("-auto", StringComparison.Ordinal)
                    ? stem[..^5] + "-" + n + "-auto"
                    : stem + "-" + n;
                path = Path.Combine(directory, unique + Extension);
            }

            return path;
        }

        private List<SourceFile> CollectFiles()
        {
            var result = new List<SourceFile>();

            foreach (var item in _roots.Items)
            {
                if (!item.IsDirectory)
                {
                    if (File.Exists(item.LivePath) && !IsExcludedFile(item.LivePath) && !IsLink(item.LivePath))
                        result.Add(new SourceFile(item.ArchivePath, item.LivePath, item.PartId));

                    continue;
                }

                if (!Directory.Exists(item.LivePath))
                    continue;

                var stack = new Stack<(string Dir, string Rel)>();
                stack.Push((item.LivePath, ""));

                while (stack.Count > 0)
                {
                    var (dir, rel) = stack.Pop();

                    foreach (var file in Directory.EnumerateFiles(dir))
                    {
                        string name = Path.GetFileName(file);

                        if (IsExcludedFile(name) || IsLink(file))
                            continue;

                        result.Add(new SourceFile(item.ArchivePath + "/" + rel + name, file, item.PartId));
                    }

                    foreach (var sub in Directory.EnumerateDirectories(dir))
                    {
                        string name = Path.GetFileName(sub);

                        if (rel.Length == 0 && item.ExcludeTopLevel is not null && item.ExcludeTopLevel.Contains(name, StringComparer.OrdinalIgnoreCase))
                            continue;

                        if (IsLink(sub))
                            continue;

                        stack.Push((sub, rel + name + "/"));
                    }
                }
            }

            result.Sort((a, b) => StringComparer.Ordinal.Compare(a.EntryName, b.EntryName));
            return result;
        }

        private static bool IsExcludedFile(string pathOrName) =>
            Path.GetFileName(pathOrName).Contains(".exe", StringComparison.OrdinalIgnoreCase);

        private static bool IsLink(string path)
        {
            try { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; }
            catch { return false; }
        }

        // ---------------------------------------------------------------- validate / list

        /// <summary>
        /// Reads and checks a backup: valid zip, manifest present, known schema, only known parts and only entries below
        /// the known item paths. Throws <see cref="BackupException"/> with a user-readable reason otherwise.
        /// </summary>
        public BackupManifest Validate(string zipPath)
        {
            try
            {
                using var stream = new FileStream(zipPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
                return ValidateArchive(zip);
            }
            catch (InvalidDataException)
            {
                throw new BackupException("This is not a valid ZeroStrap backup file.");
            }
            catch (IOException ex)
            {
                throw new BackupException("The backup file could not be read: " + ex.Message, ex);
            }
            catch (UnauthorizedAccessException ex)
            {
                throw new BackupException("The backup file could not be read: " + ex.Message, ex);
            }
        }

        private BackupManifest ValidateArchive(ZipArchive zip)
        {
            var manifestEntry = zip.Entries.FirstOrDefault(e => e.FullName == BackupManifest.FileName);

            if (manifestEntry is null)
                throw new BackupException("This is not a ZeroStrap backup (manifest.json is missing).");

            if (manifestEntry.Length > MaxManifestBytes)
                throw new BackupException("The backup manifest is too large.");

            BackupManifest? manifest;

            try
            {
                using var reader = manifestEntry.Open();
                manifest = JsonSerializer.Deserialize<BackupManifest>(reader);
            }
            catch (JsonException)
            {
                throw new BackupException("The backup manifest is damaged.");
            }

            if (manifest is null)
                throw new BackupException("The backup manifest is damaged.");

            if (manifest.Schema != BackupManifest.CurrentSchema)
                throw new BackupException($"This backup uses format {manifest.Schema}, which this version of ZeroStrap cannot restore.");

            var declared = new HashSet<string>(StringComparer.Ordinal);

            foreach (var part in manifest.Parts)
            {
                if (!BackupPartIds.All.Contains(part.Id) || !declared.Add(part.Id))
                    throw new BackupException($"The backup lists an unknown part \"{part.Id}\".");
            }

            var items = _roots.Items;

            foreach (var entry in zip.Entries)
            {
                if (entry.FullName == BackupManifest.FileName)
                    continue;

                if (SafeArchiveExtractor.InfoOf(entry).IsDirectory)
                    continue;

                if (!SafeArchiveExtractor.TryNormalise(entry.FullName, out string normalised, out string? error))
                    throw new BackupException($"The backup contains an unsafe entry \"{entry.FullName}\" ({error})");

                if (!IsKnownEntry(normalised, items, declared))
                    throw new BackupException($"The backup contains an unexpected entry \"{entry.FullName}\".");
            }

            return manifest;
        }

        private static bool IsKnownEntry(string normalised, IReadOnlyList<BackupItem> items, HashSet<string> declaredParts)
        {
            int slash = normalised.IndexOf('/');

            if (slash <= 0)
                return false;

            string part = normalised[..slash];

            if (!declaredParts.Contains(part))
                return false;

            foreach (var item in items)
            {
                if (item.PartId != part)
                    continue;

                if (item.IsDirectory
                    ? normalised.StartsWith(item.ArchivePath + "/", StringComparison.Ordinal)
                    : normalised == item.ArchivePath)
                    return true;
            }

            return false;
        }

        /// <summary>The backups in the Backups folder, newest first. Files that are not valid backups are skipped.</summary>
        public IReadOnlyList<BackupInfo> List()
        {
            var list = new List<BackupInfo>();

            if (!Directory.Exists(_roots.BackupsDirectory))
                return list;

            foreach (var file in Directory.EnumerateFiles(_roots.BackupsDirectory, "*" + Extension))
            {
                try
                {
                    if (Path.GetFileName(file).StartsWith('.'))
                        continue;

                    var manifest = Validate(file);
                    list.Add(new BackupInfo(file, Path.GetFileName(file), manifest.CreatedUtc, new FileInfo(file).Length, manifest.Automatic, manifest.Parts));
                }
                catch (BackupException)
                {
                    // not ours or damaged: never listed, never deleted
                }
            }

            return list
                .OrderByDescending(b => b.CreatedUtc)
                .ThenByDescending(b => b.FileName, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        // ---------------------------------------------------------------- import

        /// <summary>Validates an outside file and copies it into the Backups folder under a unique name. Returns the new path.</summary>
        public string Import(string sourcePath)
        {
            Validate(sourcePath);

            Directory.CreateDirectory(_roots.BackupsDirectory);

            string stem = Path.GetFileNameWithoutExtension(sourcePath);

            if (stem.Length == 0 || PathValidator.IsFileNameValid(stem + Extension) != PathValidator.ValidationResult.Ok)
                stem = "ZeroStrap-imported";

            string destination = UniquePath(_roots.BackupsDirectory, stem);

            try
            {
                File.Copy(sourcePath, destination, overwrite: false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new BackupException("The backup file could not be copied: " + ex.Message, ex);
            }

            return destination;
        }

        // ---------------------------------------------------------------- prune

        /// <summary>Deletes the oldest automatic backups beyond <paramref name="keepAutomatic"/>. Manual backups are never touched. Returns how many were removed.</summary>
        public int Prune(int keepAutomatic = DefaultKeepAutomatic)
        {
            int removed = 0;

            foreach (var old in List().Where(b => b.Automatic).Skip(Math.Max(0, keepAutomatic)))
            {
                try
                {
                    File.Delete(old.Path);
                    removed++;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    _log($"Could not prune {old.FileName}: {ex.Message}");
                }
            }

            return removed;
        }

        // ---------------------------------------------------------------- restore

        /// <summary>
        /// Replaces the live data of the selected parts with the backup's. Takes an automatic safety backup first. Each part is
        /// replaced all-or-nothing (old data is moved aside and only deleted once the whole part is in place). Items that the
        /// backup does not contain are removed, so the part ends up exactly as it was backed up.
        /// Throws <see cref="BackupException"/> when the backup is invalid or cannot be unpacked; then nothing live was changed.
        /// </summary>
        public RestoreResult Restore(string zipPath, IEnumerable<string> partIds)
        {
            var manifest = Validate(zipPath);
            var selected = partIds.Distinct(StringComparer.Ordinal).ToList();

            if (selected.Count == 0)
                throw new BackupException("Nothing was selected to restore.");

            foreach (var id in selected)
            {
                if (!manifest.Parts.Any(p => p.Id == id))
                    throw new BackupException($"The backup does not contain \"{id}\".");
            }

            string safety = Create(automatic: true);

            string work = Path.Combine(_roots.BackupsDirectory, ".restore-" + Guid.NewGuid().ToString("N"));
            string staged = Path.Combine(work, "staged");
            string aside = Path.Combine(work, "aside");

            // When a rollback can't put the previous data back, that data still sits in "aside": keep it on disk.
            bool keepWork = false;

            try
            {
                var limits = new ArchiveLimits
                {
                    MaxEntries = 200_000,
                    MaxTotalBytes = 8L * 1024 * 1024 * 1024,
                    MaxEntryBytes = 2L * 1024 * 1024 * 1024,
                    MaxCompressionRatio = 2000,
                    RejectLinks = true,
                    PathMapper = (relative, isDirectory) =>
                    {
                        if (isDirectory || relative == BackupManifest.FileName)
                            return ArchivePathDecision.Skip();

                        int slash = relative.IndexOf('/');
                        string part = slash > 0 ? relative[..slash] : relative;

                        return selected.Contains(part, StringComparer.Ordinal)
                            ? ArchivePathDecision.Accept(relative)
                            : ArchivePathDecision.Skip();
                    }
                };

                var extraction = SafeArchiveExtractor.Extract(zipPath, staged, limits);

                if (!extraction.Succeeded)
                    throw new BackupException(extraction.FatalReason ?? extraction.Plan.FatalReason ?? "The backup could not be unpacked.");

                var problem = extraction.AllRejected.FirstOrDefault();
                if (problem is not null)
                    throw new BackupException($"The backup could not be unpacked safely (\"{problem.FullName}\": {problem.Reason}).");

                var result = new RestoreResult { SafetyBackupPath = safety };

                foreach (var id in BackupPartIds.All.Where(selected.Contains))
                {
                    result.Parts.Add(ReplacePart(id, staged, aside, out bool rollbackIncomplete));
                    keepWork |= rollbackIncomplete;
                }

                Prune();
                return result;
            }
            catch (IOException ex)
            {
                throw new BackupException("The backup could not be unpacked: " + ex.Message, ex);
            }
            catch (UnauthorizedAccessException ex)
            {
                throw new BackupException("The backup could not be unpacked: " + ex.Message, ex);
            }
            finally
            {
                if (keepWork)
                    _log($"Restore left the previous data it could not put back in {aside}");
                else
                    TryDeleteDirectory(work);
            }
        }

        private sealed class Step
        {
            public BackupItem Item = null!;
            public string? AsidePath;
            public bool Placed;
        }

        private BackupPartResult ReplacePart(string partId, string staged, string asideRoot, out bool rollbackIncomplete)
        {
            rollbackIncomplete = false;
            var steps = new List<Step>();
            int index = 0;

            try
            {
                foreach (var item in _roots.Items.Where(i => i.PartId == partId))
                {
                    FaultBeforeCommit?.Invoke(item.ArchivePath);

                    string source = Path.Combine(staged, item.PartId, item.ArchiveName);
                    bool hasNew = item.IsDirectory ? Directory.Exists(source) : File.Exists(source);
                    bool hasOld = item.IsDirectory ? Directory.Exists(item.LivePath) : File.Exists(item.LivePath);

                    if (!hasNew && !hasOld)
                        continue;

                    var step = new Step { Item = item };

                    if (hasOld)
                    {
                        string aside = Path.Combine(asideRoot, partId, (index++).ToString());
                        Directory.CreateDirectory(Path.GetDirectoryName(aside)!);
                        Move(item, item.LivePath, aside);
                        step.AsidePath = aside;
                    }

                    steps.Add(step);

                    if (hasNew)
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(item.LivePath)!);
                        Move(item, source, item.LivePath);
                        step.Placed = true;
                    }
                }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                string? rollbackProblem = Rollback(steps);
                rollbackIncomplete = rollbackProblem is not null;
                _log($"Restore of {partId} failed: {ex.Message}");

                string message = ex.Message + (rollbackProblem is null ? "" : " (and the previous data could not be fully put back: " + rollbackProblem + ")");
                return new BackupPartResult(partId, false, message);
            }

            // committed: the old data can go
            foreach (var step in steps.Where(s => s.AsidePath is not null))
            {
                if (step.Item.IsDirectory)
                    TryDeleteDirectory(step.AsidePath!);
                else
                    TryDeleteFile(step.AsidePath!);
            }

            return new BackupPartResult(partId, true, null);
        }

        private static void Move(BackupItem item, string from, string to)
        {
            if (item.IsDirectory)
                Directory.Move(from, to);
            else
                File.Move(from, to);
        }

        private static string? Rollback(List<Step> steps)
        {
            string? problem = null;

            for (int i = steps.Count - 1; i >= 0; i--)
            {
                var step = steps[i];

                try
                {
                    if (step.Placed)
                    {
                        if (step.Item.IsDirectory)
                            Directory.Delete(step.Item.LivePath, recursive: true);
                        else
                            File.Delete(step.Item.LivePath);
                    }

                    if (step.AsidePath is not null)
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(step.Item.LivePath)!);
                        Move(step.Item, step.AsidePath, step.Item.LivePath);
                    }
                }
                catch (Exception ex)
                {
                    problem = ex.Message;
                }
            }

            return problem;
        }

        private static void TryDeleteFile(string path)
        {
            try { File.Delete(path); } catch { /* best effort */ }
        }

        private static void TryDeleteDirectory(string path)
        {
            try
            {
                if (Directory.Exists(path))
                    Directory.Delete(path, recursive: true);
            }
            catch { /* best effort */ }
        }
    }
}
