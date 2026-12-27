using MdlVisZF.Core;
using MdlVisZF.GameFiles;

internal static class GameFolderChecks
{
    public static void Run(ModelAssets assets, byte[] image)
    {
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            string root = temp.FullName;
            var classic = Directory.CreateDirectory(Path.Combine(root, "classic")).FullName;
            var reforged = Directory.CreateDirectory(Path.Combine(root, "reforged")).FullName;
            var folders = new GameFolders(classic, reforged);
            var file = Path.Combine(root, "prefs", "folders.json");
            folders.Save(file);
            if (GameFolders.Load(file) != folders) throw new Exception("Lost game directories.");
            new GameFolders(null, reforged).Save(file);
            if (GameFolders.Load(file).Classic != null) throw new Exception("Clear did not persist.");
            var relative = Path.Combine("TeXtUrEs", "crystal.BLP");
            foreach (string dir in new[] { classic, reforged })
            {
                Directory.CreateDirectory(Path.Combine(dir, "TeXtUrEs"));
                File.WriteAllBytes(Path.Combine(dir, relative), image);
            }
            var existing = new Dictionary<int, PreviewTexture>();
            var sd = GameTextures.Resolve(folders, assets, false, existing);
            var hd = GameTextures.Resolve(folders, assets, true, existing);
            if (sd.Images[0].Source != "Classic files" || hd.Images[0].Source != "Reforged files")
                throw new Exception("Wrong installation priority.");
            existing.Add(0, sd.Images[0].Image);
            if (GameTextures.Resolve(folders, assets, true, existing).Requested != 0)
                throw new Exception("Manual or ZIP texture was replaced.");
            existing.Clear();
            File.Delete(Path.Combine(classic, relative));
            if (GameTextures.Resolve(folders, assets, false, existing).Images[0].Source != "Reforged files")
                throw new Exception("Missing cross-installation fallback.");
            if (!OperatingSystem.IsWindows())
            {
                File.CreateSymbolicLink(Path.Combine(classic, relative), Path.Combine(reforged, relative));
                if (GameTextures.Resolve(new(classic), assets, false, existing).Images.Count != 0)
                    throw new Exception("Followed symlink outside the selected root.");
            }
            try
            {
                GameTextures.Resolve(folders, assets, true, existing, new CancellationToken(true));
                throw new Exception("Ignored cancelled texture lookup.");
            }
            catch (OperationCanceledException) { }
            if (Environment.GetEnvironmentVariable("MDLVIS_ARCHIVE_FIXTURE") is string path)
            {
                var match = GameTextures.Resolve(new(path), assets, false, existing);
                if (!match.Images.TryGetValue(0, out var item) || item.Source != "War3.mpq" || item.Image.Width != 64)
                    throw new Exception("Direct MPQ lookup failed. " + string.Join(", ", match.Warnings));
                Console.WriteLine("Verified direct folder to MPQ lookup.");
            }
            Console.WriteLine("Game folder settings, priority and cancellation passed.");
        }
        finally { temp.Delete(true); }
    }
}
