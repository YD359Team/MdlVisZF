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
                var catalog = GameCatalog.Scan(new(path));
                var units = catalog.Search("t001", true);
                if (catalog.Models.Length != 2 || catalog.Search("glow", true).Length != 0 ||
                    catalog.Search("effects/glow", false).Length != 1 || units.Length != 1 ||
                    units[0].Edition != ModelEdition.Classic || units[0].Name != "Crystal" ||
                    !units[0].Read().SequenceEqual(File.ReadAllBytes("GeometryDemo.mdx")))
                    throw new Exception("MPQ catalog mismatch: " + string.Join(", ", catalog.Models.Select(x => x.Path + x.Codes)));
                int previews = 0;
                GameCatalog.VisitMeshes(catalog.Models, (_, visible) =>
                {
                    if (visible.Length != 2) throw new Exception("Wrong thumbnail LOD.");
                    previews++;
                });
                if (previews != 2) throw new Exception("Missing MPQ thumbnails.");
                var foldersTree = ModelFolder.Build(catalog.Models);
                if (foldersTree.Count != 2 || foldersTree.Children.First().Name != "Effects" ||
                    ModelFolder.Build(units).Children.Single().Children.Single().Files.Single() != units[0])
                    throw new Exception("Classic folder grouping failed.");
                var shelf = new ModelShelf { Categories = true };
                shelf.Opened(units[0]);
                shelf.Opened(units[0]);
                shelf.Favorites.Add(units[0].Key);
                shelf.Save(file);
                shelf = ModelShelf.Load(file);
                if (!shelf.Categories || catalog.Search("Glass Knight", true).Single() != units[0] || shelf.Recent.Count != 1 ||
                    shelf.Filter(catalog.Models, ShelfFilter.Favorites).Single() != units[0] ||
                    shelf.Filter(catalog.Models, ShelfFilter.Recent).Single() != units[0])
                    throw new Exception("Unit titles or saved shelf mismatch.");
                Console.WriteLine("Verified direct MPQ textures, enumeration, unit rawcode and exact MDX bytes.");
            }
            if (Environment.GetEnvironmentVariable("MDLVIS_CASC_FIXTURE") is string storage)
            {
                var catalog = GameCatalog.Scan(new(null, storage));
                var hdModel = catalog.Search("HD Abomination t002", true).Single();
                var sdModel = catalog.Search("SD Abomination t002", true).Single();
                if (catalog.Variants(sdModel).Length != 2 || catalog.Models.Length != 2 || hdModel.Edition != ModelEdition.HD || sdModel.Edition != ModelEdition.SD)
                    throw new Exception("Simulated CASC model lookup failed.");
                var merged = ModelFolder.Build(catalog.Models).Children.Single().Children.Single().Children.Single();
                if (merged.Path != "/Units/Undead/Abomination" || merged.Count != 2 ||
                    !merged.Files.Contains(sdModel) || !merged.Files.Contains(hdModel))
                    throw new Exception("CASC did not merge identical directories across editions.");
                Console.WriteLine("Verified category hierarchy and distinct SD/HD leaves.");
                foreach (var model in new[] { hdModel, sdModel })
                {
                    bool high = model.Edition == ModelEdition.HD;
                    using var fileStream = new MemoryStream(model.Read(), false);
                    var index = MdxIndex.Read(fileStream);
                    var materials = ModelAssets.Read(fileStream, index);
                    var mesh = MdxGeometry.Read(fileStream, index)[0];
                    var result = GameTextures.Resolve(new(null, storage), materials, high, existing, preferReforged: true);
                    if (result.Requested != 2 || result.Images.Count != 2 ||
                        result.Images.Values.Any(m => m.Source != (high ? "CASC HD" : "CASC")) ||
                        index.Version != 1200 || mesh.Indices.Length == 0 || mesh.UV.IsEmpty ||
                        !result.Images.TryGetValue(materials.PreviewTextureId(mesh.MaterialId), out var map) ||
                        map.Source != (high ? "CASC HD" : "CASC") || map.Image.Width != (high ? 4 : 64))
                        throw new Exception("CASC preview failed: " + string.Join(", ", result.Warnings));
                }
                var boss = sdModel.Read();
                System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(boss.AsSpan(12),1800);
                using var fixture = new MemoryStream(boss);
                var bossIndex = MdxIndex.Read(fixture);
                int slot = 0;
                foreach (var chunk in bossIndex.Chunks.Where(c => c.Tag == "TEXS"))
                {
                    var texturePath = boss.AsSpan((int)chunk.DataOffset + 4,260);
                    texturePath.Clear();
                    System.Text.Encoding.ASCII.GetBytes(slot++ == 0
                        ? "Units/Other/FleshGolemBoss/FleshGolem_Main_Diffuse.tif"
                        : "Textures/Shared_Diffuse.tif",texturePath);
                }
                var resolved = GameTextures.Resolve(new(null, storage), ModelAssets.Read(fixture,bossIndex), false, existing, preferReforged:true);
                if (resolved.Images.Count != 1 || resolved.Images[0].Source != "CASC HD index" ||
                    !resolved.Warnings.Any(w => w.Contains("Multiple CASC matches")))
                    throw new Exception("FleshGolem lookup or ambiguity handling failed.");
                Console.WriteLine("Verified synthetic MDX 1800 FleshGolem path fallback and ambiguous name rejection.");
                Console.WriteLine("Verified synthetic MDX 1200 with both GolemStatue TIF references, 2/2 SD BLP and 2/2 HD DX10 DDS.");
                Console.WriteLine("Verified simulated CASC enumeration, UnitSkin links and exact SD/HD selection.");
            }
            Console.WriteLine("Game folder settings, priority and cancellation passed.");
        }
        finally { temp.Delete(true); }
    }
}
