using System.Buffers.Binary;

namespace MdlVisZF.Core;

public sealed partial class ModelDocument
{
    // Splice changed records into the original stream. Other chunks (including
    // repeated GEOS tags) and opaque material/animation data keep their order.
    private byte[] Rebuild(int replace = -1, Geoset? candidate = null)
    {
        using var output = new MemoryStream(_source.Length);
        using var writer = new BinaryWriter(output);
        int cursor = 0, id = 0;
        int Int(int p) => BinaryPrimitives.ReadInt32LittleEndian(_source.AsSpan(p));
        void CopyTo(int end)
        {
            if (end < cursor || end > _source.Length || output.Length + end - cursor > MaxEditBytes)
                throw new InvalidDataException("Invalid range or 64 MiB editing limit.");
            writer.Write(_source, cursor, end - cursor);
            cursor = end;
        }
        void Patch(int p, int value) => BinaryPrimitives.WriteInt32LittleEndian(output.GetBuffer().AsSpan(p), value);

        var chunks = _index.Chunks.Where(c => c.Tag == "GEOS").ToArray();
        var references = ReferenceMap();
        var lastMaterial=_index.Chunks.LastOrDefault(c=>c.Tag=="MTLS");
        var lastTexture=_index.Chunks.LastOrDefault(c=>c.Tag=="TEXS");
        void Extend(MdxChunk chunk,string tag)
        {
            if (chunk.Tag==null)
            {
                writer.Write(System.Text.Encoding.ASCII.GetBytes(tag));
                writer.Write(0);
            }
            else CopyTo((int)(chunk.DataOffset+chunk.Size));
            int sizeAt=(int)output.Position-(int)chunk.Size-4;
            foreach (var surface in _surfaces)
            {
                if (tag=="MTLS") writer.Write(surface.Material);
                else foreach (var texture in surface.Textures) writer.Write(texture);
                if (output.Length>MaxEditBytes) throw new InvalidDataException("64 MiB editing limit reached.");
            }
            Patch(sizeAt,(int)output.Position-sizeAt-4);
        }
        foreach (var chunk in _index.Chunks)
        {
            if (_surfaces.Count>0 && (chunk==lastMaterial || chunk==lastTexture))
            {
                Extend(chunk,chunk.Tag);
                continue;
            }
            if (chunk.Tag != "GEOS" && (references == null || chunk.Tag is not ("GEOA" or "BONE"))) continue;
            int end = (int)(chunk.DataOffset + chunk.Size);
            CopyTo((int)chunk.DataOffset);
            int start = (int)output.Position;
            while (cursor < end)
            {
                if (chunk.Tag is "GEOA" or "BONE")
                {
                    bool isBone = chunk.Tag == "BONE";
                    int next = cursor + Int(cursor) + (isBone ? 8 : 0);
                    int link = isBone ? next - 8 : cursor + 24;
                    int mapped = references!.Mesh(Int(link));
                    if (!isBone && mapped == -1 && Int(link) != -1) { cursor = next; continue; }
                    CopyTo(link);
                    writer.Write(mapped);
                    cursor += 4;
                    if (isBone)
                    {
                        writer.Write(references.Animation(Int(cursor)));
                        cursor += 4;
                    }
                    CopyTo(next);
                    continue;
                }
                if (id >= Original.Count || Original[id].PositionOffset != cursor + 12L)
                {
                    cursor += Int(cursor);
                    continue;
                }
                var old = Original[id];
                var mesh = id == replace ? candidate! : Meshes[id];
                var delta = Offset(Meshes[id++]);
                int record = cursor, limit = record + Int(record);
                int target = (int)output.Position;
                if (ReferenceEquals(old, mesh) && delta == default) { CopyTo(limit); continue; }
                CopyTo(record + 8);
                cursor += 4;
                writer.Write(mesh.Positions.Length);
                foreach (var p in mesh.Positions.Span)
                    for (int axis = 0; axis < 3; axis++)
                        writer.Write(delta[axis] == 0 ? p[axis] : p[axis] + delta[axis]);
                cursor += old.Positions.Length * 12;
                void Material()
                {
                    CopyTo(record + old.MaterialOffset);
                    writer.Write(mesh.MaterialId);
                    cursor += 4;
                }
                void UV()
                {
                    foreach (var point in mesh.UV.Span) { writer.Write(point.X); writer.Write(point.Y); }
                }
                if (mesh.Rows is not { } rows)
                {
                    Material();
                    if (!mesh.UV.Equals(old.UV))
                    {
                        CopyTo(record + old.UVOffset);
                        UV();
                        cursor += old.UV.Length * 8;
                    }
                    CopyTo(limit);
                    continue;
                }

                bool At(ReadOnlySpan<byte> tag) => cursor <= limit - 8 && _source.AsSpan(cursor, 4).SequenceEqual(tag);
                InvalidDataException Unsupported() => new("Unsupported vertex attributes. Geometry unchanged.");
                void Attribute(ReadOnlySpan<byte> tag, int stride, int units = 1)
                {
                    if (!At(tag)) throw Unsupported();
                    int count = Int(cursor + 4);
                    if (count == 0) { CopyTo(cursor + 8); return; }
                    if (count != old.Positions.Length * units || limit - cursor - 8 < old.Positions.Length * stride)
                        throw Unsupported();
                    if (output.Length + 8L + rows.Length * stride > MaxEditBytes)
                        throw new InvalidDataException("64 MiB editing limit reached.");
                    writer.Write(tag);
                    writer.Write(rows.Length * units);
                    cursor += 8;
                    foreach (int row in rows) writer.Write(_source, cursor + row * stride, stride);
                    cursor += old.Positions.Length * stride;
                }
                Attribute("NRMS"u8, 12);
                CopyTo(record + old.FaceOffset);
                foreach (int count in mesh.PrimitiveCounts) writer.Write(count);
                cursor += old.PrimitiveCounts.Length * 4;
                CopyTo(cursor + 4);
                writer.Write(mesh.Indices.Length);
                foreach (ushort v in mesh.Indices.Span) writer.Write(v);
                cursor += 4 + old.Indices.Length * 2;
                if (mesh.EditedGroups)
                {
                    WriteGroups(writer, mesh);
                    cursor = record + old.MaterialOffset;
                }
                else Attribute("GNDX"u8, 1);
                Material();
                CopyTo(record + old.AttributeOffset);
                if (At("TANG"u8)) Attribute("TANG"u8, 16);
                if (At("SKIN"u8))
                {
                    bool wide = _index.Version >= 1400;
                    if (!mesh.EditedSkin) Attribute("SKIN"u8, wide ? 16 : 8, 8);
                    else
                    {
                        cursor += 8 + old.Skin.Length * (wide ? 2 : 1);
                        writer.Write("SKIN"u8);
                        writer.Write(mesh.Skin.Length);
                        foreach (ushort value in mesh.Skin)
                            if (wide) writer.Write(value); else writer.Write(checked((byte)value));
                    }
                }
                if (At("UVAS"u8))
                {
                    int layers = Int(cursor + 4);
                    if ((uint)layers > 32) throw Unsupported();
                    CopyTo(cursor + 8);
                    if (layers > 0)
                    {
                        CopyTo(record + old.UVOffset - 4);
                        writer.Write(mesh.UV.Length);
                        cursor += 4 + old.UV.Length * 8;
                        UV();
                    }
                    for (int i = 1; i < layers; i++) Attribute("UVBS"u8, 8);
                }
                if (cursor != limit) throw Unsupported();
                Patch(target, (int)output.Position - target);
            }
            if (chunk.Tag == "GEOS" && chunk == chunks[^1])
                for (; id < Meshes.Count; id++)
                {
                    var added = id == replace ? candidate! : Meshes[id];
                    WriteGenerated(writer, added, Offset(Meshes[id]), _index.Version);
                    if (output.Length > MaxEditBytes) throw new InvalidDataException("64 MiB editing limit reached.");
                }
            Patch(start - 4, (int)output.Position - start);
        }
        CopyTo(_source.Length);
        if (_surfaces.Count>0 && lastMaterial.Tag==null) Extend(lastMaterial,"MTLS");
        if (_surfaces.Count>0 && lastTexture.Tag==null) Extend(lastTexture,"TEXS");
        return WriteRibbons(WriteParticles(WriteBindMatrices(RewriteRig(output.ToArray()))));
    }
}
