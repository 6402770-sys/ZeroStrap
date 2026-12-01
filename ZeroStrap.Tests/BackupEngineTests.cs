using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

using Xunit;

using ZeroStrap.Backup;

namespace ZeroStrap.Tests
{
    public sealed class BackupEngineTests : IDisposable
    {
        private readonly string _base = Path.Combine(Path.GetTempPath(), "zs-backup-" + Guid.NewGuid().ToString("N"));
        private DateTime _now = new(2026, 11, 1, 12, 0, 0, DateTimeKind.Utc);

        private BackupEngine Engine => new(new BackupRoots(_base), "9.9.9", () => _now = _now.AddSeconds(1));

        public void Dispose()
        {
            try { Directory.Delete(_base, true); } catch { }
        }

        private string P(params string[] parts) => Path.Combine(new[] { _base }.Concat(parts).ToArray());

        private void Write(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
        }

        private string Read(string path) => File.ReadAllText(path);

        private void Seed()
        {
            Write(P("Settings.json"), "settings-1");
            Write(P("State.json"), "state-1");
            Write(P("PlayerState.json"), "player-1");
            Write(P("ActivityLog.json"), "log-1");
            Write(P("Modifications", "ClientSettings", "ClientAppSettings.json"), "flags-1");
            Write(P("FastFlagCollections.json"), "collections-1");
            Write(P("FastFlagWorkspace.json"), "workspace-1");
            Write(P("Themes", "a.json"), "theme-1");
            Write(P("Themes", "Media", "bg.png"), "media-1");
            Write(P("CustomThemes", "x.json"), "custom-1");
            Write(P("Mods", "studio.json"), "mods-1");
            Write(P("Mods", "Packages", "p1", "manifest.json"), "pkg-1");
            Write(P("Macros", "m1.json"), "macro-1");
        }

        private static string[] Entries(string zipPath)
        {
            using var zip = ZipFile.OpenRead(zipPath);
            return zip.Entries.Select(e => e.FullName).ToArray();
        }

        private string Craft(string name, Action<ZipArchive> fill)
        {
            string path = P("crafted", name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using (var stream = File.Create(path))
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
                fill(zip);
            return path;
        }

        private static void AddText(ZipArchive zip, string name, string text)
        {
            using var w = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
            w.Write(text);
        }

        private const string GoodManifest = "{\"schema\":1,\"appVersion\":\"1\",\"createdUtc\":\"2026-01-01T00:00:00Z\",\"automatic\":false,\"parts\":[{\"id\":\"settings\",\"files\":1,\"bytes\":1}]}";

        // ---------------------------------------------------------------- create

        [Fact]
        public void Create_SkipsExcludedFoldersAndExecutables()
        {
            Seed();
            Write(P("Versions", "v1", "RobloxPlayerBeta.dll"), "x");
            Write(P("Downloads", "d.zip"), "x");
            Write(P("Logs", "l.log"), "x");
            Write(P("FastFlagCatalog", "c.json"), "x");
            Write(P("FFlags", "f.json"), "x");
            Write(P("Backups", "old.txt"), "x");
            Write(P("Mods", "Backups", "displaced", "d.txt"), "x");
            Write(P("Mods", "Packages", "p1", "tool.exe"), "x");
            Write(P("Macros", "helper.exe.bak"), "x");
            Write(P("ZeroStrap.exe"), "x");

            string path = Engine.Create();
            var names = Entries(path);

            Assert.Contains("manifest.json", names);
            Assert.Contains("settings/Settings.json", names);
            Assert.Contains("flags/ClientAppSettings.json", names);
            Assert.Contains("themes/Themes/Media/bg.png", names);
            Assert.Contains("mods/Mods/Packages/p1/manifest.json", names);
            Assert.Contains("macros/Macros/m1.json", names);

            Assert.DoesNotContain(names, n => n.Contains("Versions") || n.Contains("Downloads") || n.Contains("Logs")
                || n.Contains("FastFlagCatalog") || n.Contains("FFlags") || n.Contains("old.txt")
                || n.Contains("displaced") || n.Contains(".exe"));
        }

        [Fact]
        public void Create_SkipsMissingItemsAndOmitsEmptyParts()
        {
            Write(P("Settings.json"), "s");

            var manifest = Engine.Validate(Engine.Create());

            var part = Assert.Single(manifest.Parts);
            Assert.Equal("settings", part.Id);
            Assert.Equal(1, part.Files);
        }

        [Fact]
        public void Create_LeavesNoTempFileAndUsesNamingScheme()
        {
            Seed();
            string manual = Engine.Create();
            string auto = Engine.Create(automatic: true);

            Assert.Matches(@"^ZeroStrap-\d{8}-\d{6}\.zsbackup$", Path.GetFileName(manual));
            Assert.Matches(@"^ZeroStrap-\d{8}-\d{6}-auto\.zsbackup$", Path.GetFileName(auto));
            Assert.Empty(Directory.GetFiles(P("Backups"), ".tmp-*"));
        }

        [Fact]
        public void Create_SameSecondGetsUniqueNames()
        {
            Seed();
            var fixedEngine = new BackupEngine(new BackupRoots(_base), "1", () => new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));

            var a = fixedEngine.Create();
            var b = fixedEngine.Create();

            Assert.NotEqual(a, b);
            Assert.True(File.Exists(a) && File.Exists(b));
        }

        [Fact]
        public void Manifest_RoundTrips()
        {
            Seed();
            var engine = Engine;
            var manifest = engine.Validate(engine.Create(automatic: true));

            Assert.Equal(1, manifest.Schema);
            Assert.Equal("9.9.9", manifest.AppVersion);
            Assert.True(manifest.Automatic);
            Assert.Equal(DateTimeKind.Utc, manifest.CreatedUtc.Kind);
            Assert.Equal(new[] { "settings", "flags", "themes", "mods", "macros" }, manifest.Parts.Select(p => p.Id).ToArray());
            Assert.Equal(4, manifest.Parts.Single(p => p.Id == "settings").Files);
            Assert.Equal(3, manifest.Parts.Single(p => p.Id == "flags").Files);
            Assert.Equal(3, manifest.Parts.Single(p => p.Id == "themes").Files); // Themes/a.json, Themes/Media/bg.png, CustomThemes/x.json
            Assert.Equal(2, manifest.Parts.Single(p => p.Id == "mods").Files);
        }

        // ---------------------------------------------------------------- validate

        [Fact]
        public void Validate_RejectsUnknownSchema()
        {
            string path = Craft("schema.zsbackup", z => AddText(z, "manifest.json", GoodManifest.Replace("\"schema\":1", "\"schema\":2")));
            var ex = Assert.Throws<BackupException>(() => Engine.Validate(path));
            Assert.Contains("format 2", ex.Message);
        }

        [Fact]
        public void Validate_RejectsMissingManifestAndNonZip()
        {
            string noManifest = Craft("nomanifest.zsbackup", z => AddText(z, "settings/Settings.json", "x"));
            Assert.Throws<BackupException>(() => Engine.Validate(noManifest));

            string junk = P("junk.zsbackup");
            Write(junk, "this is not a zip");
            Assert.Throws<BackupException>(() => Engine.Validate(junk));
        }

        [Theory]
        [InlineData("../evil.txt")]
        [InlineData("settings/../../evil.txt")]
        [InlineData("/abs.txt")]
        [InlineData("C:/Windows/x.txt")]
        [InlineData("elsewhere/file.txt")]
        [InlineData("settings/NotAKnownFile.json")]
        [InlineData("macros/Other/x.json")]
        [InlineData("themes/Themes/../../x")]
        public void Validate_RejectsEntriesOutsideKnownRoots(string entry)
        {
            string path = Craft("bad.zsbackup", z =>
            {
                AddText(z, "manifest.json", GoodManifest.Replace("[{\"id\":\"settings\",\"files\":1,\"bytes\":1}]",
                    "[{\"id\":\"settings\",\"files\":1,\"bytes\":1},{\"id\":\"macros\",\"files\":1,\"bytes\":1},{\"id\":\"themes\",\"files\":1,\"bytes\":1}]"));
                AddText(z, entry, "x");
            });

            Assert.Throws<BackupException>(() => Engine.Validate(path));
        }

        [Fact]
        public void Validate_RejectsUnknownPartAndUndeclaredPart()
        {
            string unknown = Craft("unknown.zsbackup", z => AddText(z, "manifest.json", GoodManifest.Replace("\"settings\"", "\"system32\"")));
            Assert.Throws<BackupException>(() => Engine.Validate(unknown));

            // macros folder present but the manifest only declares settings
            string undeclared = Craft("undeclared.zsbackup", z =>
            {
                AddText(z, "manifest.json", GoodManifest);
                AddText(z, "macros/Macros/m.json", "x");
            });
            Assert.Throws<BackupException>(() => Engine.Validate(undeclared));
        }

        [Fact]
        public void Restore_RefusesTraversalBackupAndTouchesNothing()
        {
            Seed();
            string path = Craft("evil.zsbackup", z =>
            {
                AddText(z, "manifest.json", GoodManifest);
                AddText(z, "settings/Settings.json", "evil");
                AddText(z, "../escaped.txt", "evil");
            });

            Assert.Throws<BackupException>(() => Engine.Restore(path, new[] { "settings" }));

            Assert.Equal("settings-1", Read(P("Settings.json")));
            Assert.False(File.Exists(P("..", "escaped.txt")));
            Assert.Empty(Engine.List().Where(b => b.Automatic)); // refused before the safety backup
        }

        // ---------------------------------------------------------------- restore

        [Fact]
        public void Restore_ReplacesOnlySelectedParts()
        {
            Seed();
            var engine = Engine;
            string backup = engine.Create();

            Write(P("Settings.json"), "settings-2");
            Write(P("Macros", "m1.json"), "macro-2");
            Write(P("Macros", "m2.json"), "macro-new");
            Write(P("Modifications", "ClientSettings", "ClientAppSettings.json"), "flags-2");

            var result = engine.Restore(backup, new[] { "macros", "flags" });

            Assert.True(result.Succeeded);
            Assert.Equal(new[] { "flags", "macros" }, result.Parts.Select(p => p.PartId).ToArray());
            Assert.Equal("macro-1", Read(P("Macros", "m1.json")));
            Assert.False(File.Exists(P("Macros", "m2.json")), "files added after the backup are gone");
            Assert.Equal("flags-1", Read(P("Modifications", "ClientSettings", "ClientAppSettings.json")));
            Assert.Equal("settings-2", Read(P("Settings.json"))); // not selected
        }

        [Fact]
        public void Restore_RemovesItemsTheBackupDidNotHave()
        {
            Write(P("Settings.json"), "s1");
            var engine = Engine;
            string backup = engine.Create();

            Write(P("State.json"), "added-later");
            engine.Restore(backup, new[] { "settings" });

            Assert.False(File.Exists(P("State.json")));
            Assert.Equal("s1", Read(P("Settings.json")));
        }

        [Fact]
        public void Restore_RecreatesDeletedFolderAndFlagsFolder()
        {
            Seed();
            var engine = Engine;
            string backup = engine.Create();

            Directory.Delete(P("Macros"), true);
            Directory.Delete(P("Modifications"), true);

            var result = engine.Restore(backup, new[] { "macros", "flags" });

            Assert.True(result.Succeeded);
            Assert.Equal("macro-1", Read(P("Macros", "m1.json")));
            Assert.Equal("flags-1", Read(P("Modifications", "ClientSettings", "ClientAppSettings.json")));
        }

        [Fact]
        public void Restore_RejectsPartNotInBackup()
        {
            Write(P("Settings.json"), "s");
            var engine = Engine;
            string backup = engine.Create();

            Assert.Throws<BackupException>(() => engine.Restore(backup, new[] { "macros" }));
            Assert.Throws<BackupException>(() => engine.Restore(backup, Array.Empty<string>()));
        }

        [Fact]
        public void Restore_TakesSafetyBackupOfCurrentState()
        {
            Seed();
            var engine = Engine;
            string backup = engine.Create();

            Write(P("Settings.json"), "settings-current");
            var result = engine.Restore(backup, new[] { "settings" });

            Assert.NotNull(result.SafetyBackupPath);
            Assert.True(File.Exists(result.SafetyBackupPath));
            Assert.Contains("-auto", Path.GetFileName(result.SafetyBackupPath));
            Assert.True(engine.Validate(result.SafetyBackupPath!).Automatic);

            using var zip = ZipFile.OpenRead(result.SafetyBackupPath!);
            using var reader = new StreamReader(zip.GetEntry("settings/Settings.json")!.Open());
            Assert.Equal("settings-current", reader.ReadToEnd());
        }

        [Fact]
        public void Restore_RollsBackThePartThatFailsAndContinuesWithOthers()
        {
            Seed();
            var engine = Engine;
            string backup = engine.Create();

            Write(P("Settings.json"), "settings-2");
            Write(P("State.json"), "state-2");
            Write(P("Macros", "m1.json"), "macro-2");

            // Settings.json is swapped first, then State.json "fails": the first swap must be undone
            engine.FaultBeforeCommit = item =>
            {
                if (item == "settings/State.json")
                    throw new IOException("simulated lock");
            };

            var result = engine.Restore(backup, new[] { "settings", "macros" });

            var settings = result.Parts.Single(p => p.PartId == "settings");
            Assert.False(settings.Success);
            Assert.Contains("simulated lock", settings.Error);
            Assert.True(result.Parts.Single(p => p.PartId == "macros").Success);
            Assert.False(result.Succeeded);
            Assert.True(result.AnySucceeded);

            Assert.Equal("settings-2", Read(P("Settings.json")));
            Assert.Equal("state-2", Read(P("State.json")));
            Assert.Equal("macro-1", Read(P("Macros", "m1.json")));
            Assert.Empty(Directory.GetDirectories(P("Backups"))); // work folder cleaned up
        }

        [Fact]
        public void Restore_RollsBackDirectoryPartOnFailure()
        {
            Seed();
            var engine = Engine;
            string backup = engine.Create();

            Write(P("Themes", "a.json"), "theme-2");
            Write(P("CustomThemes", "x.json"), "custom-2");

            engine.FaultBeforeCommit = item =>
            {
                if (item == "themes/CustomThemes")
                    throw new IOException("simulated");
            };

            var result = engine.Restore(backup, new[] { "themes" });

            Assert.False(result.Parts.Single().Success);
            Assert.Equal("theme-2", Read(P("Themes", "a.json")));
            Assert.Equal("custom-2", Read(P("CustomThemes", "x.json")));
            Assert.Equal("media-1", Read(P("Themes", "Media", "bg.png")));
        }

        // ---------------------------------------------------------------- prune / list / import

        [Fact]
        public void Prune_KeepsNewestTenAutomaticAndAllManual()
        {
            Write(P("Settings.json"), "s");
            var engine = Engine;

            var manual = Enumerable.Range(0, 3).Select(_ => engine.Create()).ToList();
            var auto = Enumerable.Range(0, 13).Select(_ => engine.Create(automatic: true)).ToList();

            int removed = engine.Prune();

            Assert.Equal(3, removed);
            Assert.All(manual, m => Assert.True(File.Exists(m)));
            Assert.All(auto.Take(3), a => Assert.False(File.Exists(a)));
            Assert.All(auto.Skip(3), a => Assert.True(File.Exists(a)));
        }

        [Fact]
        public void Prune_NeverDeletesUnrecognisedFiles()
        {
            Write(P("Settings.json"), "s");
            Write(P("Backups", "ZeroStrap-20200101-000000-auto.zsbackup"), "not a zip");
            Write(P("Backups", "notes.txt"), "mine");
            var engine = Engine;
            for (int i = 0; i < 12; i++)
                engine.Create(automatic: true);

            engine.Prune();

            Assert.True(File.Exists(P("Backups", "ZeroStrap-20200101-000000-auto.zsbackup")));
            Assert.True(File.Exists(P("Backups", "notes.txt")));
        }

        [Fact]
        public void List_IsNewestFirstAndSkipsJunk()
        {
            Write(P("Settings.json"), "s");
            Write(P("Backups", "random.zsbackup"), "junk");
            Directory.CreateDirectory(P("Backups", "ZeroStrap-20200101-000000")); // old folder-style backup
            var engine = Engine;

            string first = engine.Create();
            string second = engine.Create(automatic: true);

            var list = engine.List();

            Assert.Equal(new[] { second, first }, list.Select(b => b.Path).ToArray());
            Assert.True(list[0].Automatic);
            Assert.False(list[1].Automatic);
            Assert.True(list[0].SizeBytes > 0);
        }

        [Fact]
        public void Import_CopiesWithUniqueNameAndRejectsInvalid()
        {
            Seed();
            var engine = Engine;
            string backup = engine.Create();

            string outside = P("outside", "friend.zsbackup");
            Directory.CreateDirectory(Path.GetDirectoryName(outside)!);
            File.Copy(backup, outside);

            string imported = engine.Import(outside);
            string again = engine.Import(outside);

            Assert.Equal(P("Backups", "friend.zsbackup"), imported);
            Assert.NotEqual(imported, again);
            Assert.True(File.Exists(again));
            Assert.Equal(3, engine.List().Count);

            string junk = P("outside", "junk.zsbackup");
            File.WriteAllText(junk, "nope");
            Assert.Throws<BackupException>(() => engine.Import(junk));
            Assert.False(File.Exists(P("Backups", "junk.zsbackup")));
        }
    }
}
