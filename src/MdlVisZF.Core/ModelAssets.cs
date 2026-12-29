using System.Text;

namespace MdlVisZF.Core;

public sealed record TextureEntry(uint ReplaceableId, string Path, uint Flags)
{
    public string Name => ReplaceableId switch
    {
        1 => "Team color",
        2 => "Team glow",
        0 => string.IsNullOrWhiteSpace(Path) ? "(empty path)" : Path,
        _ => $"Replaceable {ReplaceableId}"
    };
}

public readonly record struct TextureUse(int Material, int Layer, int Texture, int Slot);

/// <summary>Static references only. Does not resolve paths or open external files.</summary>
public sealed partial class ModelAssets
{
    private readonly List<TextureEntry> _textures = [];
    private readonly List<TextureUse> _uses = [];
    public IReadOnlyList<TextureEntry> Textures => _textures.AsReadOnly();
    public IReadOnlyList<TextureUse> Uses => _uses.AsReadOnly();
    private readonly Dictionary<uint, int> _preview = [];
    private readonly Dictionary<(int Material, int Layer), uint> _filters = [];
    private readonly HashSet<uint> _opaque = [];
    public bool IsOpaque(uint material) => _opaque.Contains(material);
    public int PreviewTextureId(uint material) => _preview.GetValueOrDefault(material, -1);
    private readonly Dictionary<(uint Material,int Slot),int> _maps = [];
    private readonly HashSet<int> _legacyHd = [];
    public int MapId(uint material,int slot) =>
        slot == 0 ? PreviewTextureId(material) : _maps.GetValueOrDefault((material,slot),-1);
    public int PreviewSlot(TextureUse use) => _legacyHd.Contains(use.Material) ? use.Layer : use.Slot;
    private readonly List<ParticleSource> _emitters = [];
    private readonly List<ParticleStyle> _styles = [];
    private int[] _particleTextures = [];
    public IReadOnlyList<ParticleSource> Emitters => _emitters.AsReadOnly();
    public ParticleStyle Style(int i) => (uint)i<_styles.Count ? _styles[i] : ParticleStyle.Sparks;
    public void SetParticleTextures(IReadOnlyList<ParticleSource> emitters) =>
        _particleTextures = emitters.Select(p=>p.Texture).Where(t=>(uint)t<_textures.Count).Distinct().ToArray();

    public IEnumerable<int> PreviewIds => _preview.Values.Concat(_maps.Values).Concat(_layerIds).Concat(_particleTextures).Distinct();
    public bool IsPreviewTexture(int texture) => _preview.ContainsValue(texture) || _maps.ContainsValue(texture) || _layerIds.Contains(texture) || _particleTextures.Contains(texture);

    public int MaterialCount { get; private set; }
    public string? Warning { get; private set; }

    public static ModelAssets Read(Stream file, MdxIndex index)
    {
        var result = new ModelAssets();
        using var reader = new BinaryReader(file, Encoding.UTF8, true);
        try
        {
            foreach (var chunk in index.Chunks.Where(c => c.Tag == "TEXS"))
            {
                if (chunk.Size % 268 != 0 || chunk.Size / 268 > 16384 - result._textures.Count)
                    throw new InvalidDataException("Invalid or oversized TEXS.");
                file.Position = chunk.DataOffset;
                for (int i = 0; i < chunk.Size / 268; i++)
                {
                    uint id = reader.ReadUInt32();
                    byte[] bytes = reader.ReadBytes(260);
                    int end = Array.IndexOf(bytes, (byte)0);
                    string path = Encoding.UTF8.GetString(bytes, 0, end < 0 ? bytes.Length : end);
                    result._textures.Add(new(id, path, reader.ReadUInt32()));
                }
            }
            result.Warning = ModelDocument.ReadEmitters(file,index,result._emitters,null,result._styles);
            result.SetParticleTextures(result._emitters);
            if (!index.SupportsMeshLayout)
                throw new InvalidDataException("Unknown material layout.");
            foreach (var chunk in index.Chunks.Where(c => c.Tag == "MTLS"))
            {
                file.Position = chunk.DataOffset;
                result.ReadMaterials(reader, chunk.DataOffset + chunk.Size, index.Version);
            }
            // Classic often places the diffuse bitmap over a team-color base.
            // Keep every link for inspection, but pick one bitmap for preview.
            try { result.ReadUvTracks(reader,index); }
            catch (InvalidDataException ex) { result.Warning=ex.Message; }
            var chosen = result._chosenLayers;
            foreach (var use in result._uses)
            {
                if (use.Slot != 0 || (uint)use.Texture >= result._textures.Count) continue;
                if (use.Layer != 0 && result._legacyHd.Contains(use.Material)) continue;
                uint material = (uint)use.Material;
                if (result._preview.TryGetValue(material, out int first) &&
                    (result._textures[first].ReplaceableId is not (1 or 2) ||
                     result._textures[use.Texture].ReplaceableId != 0)) continue;
                result._preview[material] = use.Texture;
                chosen[use.Material] = use.Layer;
                if (result._filters[(use.Material, use.Layer)] == 0) result._opaque.Add(material);
                else result._opaque.Remove(material);
            }
            foreach (var use in result._uses)
            {
                if ((uint)use.Texture >= result._textures.Count || !chosen.TryGetValue(use.Material,out int layer)) continue;
                // Older HD shaders encode one map per layer. Modern records use explicit slots.
                if (use.Layer != layer && !result._legacyHd.Contains(use.Material)) continue;
                int slot = result.PreviewSlot(use);
                if (slot is >= 1 and <= 3) result._maps.TryAdd(((uint)use.Material,slot),use.Texture);
            }
            foreach (var stack in result._stacks.Values)
                foreach (var pass in stack)
                    if ((uint)pass.Texture<result._textures.Count) result._layerIds.Add(pass.Texture);
            int broken = result._uses.Count(u => (uint)u.Texture >= result._textures.Count);
            if (broken > 0) result.Warning = $"{broken} invalid texture references";
        }
        catch (InvalidDataException ex)
        {
            result._uses.Clear();
            result.MaterialCount = 0;
            result.Warning = ex.Message;
        }
        return result;
    }

    private void ReadMaterials(BinaryReader input, long end, uint version)
    {
        Stream file = input.BaseStream;
        long RecordEnd(long limit, int minimum)
        {
            long start = file.Position;
            if (limit - start < minimum) throw new InvalidDataException("Short MTLS record.");
            uint size = input.ReadUInt32();
            if (size < minimum || size > limit - start)
                throw new InvalidDataException($"Invalid MTLS size at 0x{start:X}.");
            return start + size;
        }

        void Add(int layer, int texture, int slot)
        {
            if (texture == -1) return;
            if (_uses.Count >= 65536) throw new InvalidDataException("Too many texture references.");
            _uses.Add(new(MaterialCount, layer, texture, slot));
        }

        while (file.Position < end)
        {
            if (MaterialCount >= 16384) throw new InvalidDataException("Too many materials.");
            int shader = version is 900 or 1000 ? 80 : 0;
            long materialEnd = RecordEnd(end, 20 + shader);
            file.Position += 8;
            if (shader > 0 && Encoding.ASCII.GetString(input.ReadBytes(shader)).StartsWith("Shader_HD_Default",StringComparison.OrdinalIgnoreCase))
                _legacyHd.Add(MaterialCount);
            if (!input.ReadBytes(4).AsSpan().SequenceEqual("LAYS"u8))
                throw new InvalidDataException("Missing LAYS.");
            uint layers = input.ReadUInt32();
            if (layers > 256) throw new InvalidDataException("Too many layers.");
            bool composite = layers > 1 && !_legacyHd.Contains(MaterialCount);
            List<Pass>? passes=composite ? new() : null;
            for (int layer = 0; layer < layers; layer++)
            {
                long layerEnd = RecordEnd(materialEnd, version >= 1100 ? 60 : 28);
                long start=file.Position-4;
                uint filter=_filters[(MaterialCount, layer)] = input.ReadUInt32();
                file.Position += 4;
                int primary = input.ReadInt32();
                int animation=input.ReadInt32(),uv=input.ReadInt32();
                float opacity=input.ReadSingle();
                composite &= filter<=6 && animation==-1 && uv==0 && opacity is >=0 and <=1;
                int before=_uses.Count;
                if (version < 1100) Add(layer, primary, 0);
                else
                {
                    file.Position += 24;
                    composite &= input.ReadUInt32()==0;
                    uint slots = input.ReadUInt32();
                    if (slots > 64) throw new InvalidDataException("Too many texture slots.");
                    if (slots == 0) Add(layer, primary, 0);
                    for (int i = 0; i < slots; i++)
                    {
                        if (layerEnd - file.Position < 8) throw new InvalidDataException("Short texture slot.");
                        int texture = input.ReadInt32();
                        int slot = input.ReadInt32();
                        if (layerEnd - file.Position >= 4)
                        {
                            if (input.ReadBytes(4).AsSpan().SequenceEqual("KMTF"u8))
                            {
                                if (layerEnd - file.Position < 12) throw new InvalidDataException("Short KMTF.");
                                uint keys = input.ReadUInt32();
                                uint interpolation = input.ReadUInt32();
                                long bytes = 4L + keys * (interpolation > 1 ? 16L : 8L);
                                if (bytes > layerEnd - file.Position) throw new InvalidDataException("Invalid KMTF.");
                                // Use the first animated texture when no static bitmap is supplied.
                                long trackEnd = file.Position + bytes;
                                if (texture == -1 && keys != 0)
                                {
                                    file.Position += 8;
                                    texture = input.ReadInt32();
                                }
                                file.Position = trackEnd;
                                Add(layer, texture, slot);
                                continue;
                            }
                            file.Position -= 4;
                        }
                        Add(layer, texture, slot);
                    }
                }
                long length=version switch { 800=>28,900=>32,1000=>52,_=>68 };
                if (animation>=0 && uv==0) _uvIds[(MaterialCount,layer)]=animation;
                if (version<1100) file.Position=start+length;
                if (layerEnd-file.Position>=4 && input.ReadBytes(4).AsSpan().SequenceEqual("KMTA"u8))
                {
                    try { _opacityTracks[(MaterialCount,layer)]=ReadAnimation(input,layerEnd,"KMTA"); }
                    catch (InvalidDataException ex) { Warning=ex.Message; }
                }
                if (layerEnd-start!=length || _uses.Count!=before+1 || _uses[before].Slot!=0) composite=false;
                if (composite) passes!.Add(new(_uses[before].Texture,(LayerFilter)filter,opacity));
                file.Position = layerEnd;
            }
            if (composite) _stacks.Add((uint)MaterialCount,passes!.ToArray());
            file.Position = materialEnd;
            MaterialCount++;
        }
    }
}
