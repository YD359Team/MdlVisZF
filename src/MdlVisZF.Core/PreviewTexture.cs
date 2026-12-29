using BitMiracle.LibJpeg.Classic;
using System.Buffers.Binary;

namespace MdlVisZF.Core;

/// <summary>Largest supported mip, RGBA8. The preview uses binary alpha coverage.</summary>
public sealed partial class PreviewTexture
{
    public int Width { get; }
    public int Height { get; }
    public ReadOnlyMemory<byte> Pixels => _pixels;
    private readonly byte[] _pixels;

    private PreviewTexture(int width, int height)
    {
        Width = width;
        Height = height;
        _pixels = new byte[width * height * 4];
    }

    public static PreviewTexture Read(Stream stream, long maxDecodedBytes = 16777216, long preferredBytes = 16777216)
    {
        if (stream.Length is < 18 or > 33554432)
            throw new InvalidDataException("Invalid texture size (32 MiB limit).");
        byte[] bytes = new byte[(int)stream.Length];
        stream.ReadExactly(bytes);
        int Int(int offset) => BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(offset));
        if (PngDecoder.IsPng(bytes))
        {
            var (width,height,pixels)=PngDecoder.Decode(bytes,maxDecodedBytes);
            var png=new PreviewTexture(width,height);
            pixels.CopyTo(png._pixels,0);
            return png;
        }
        if (bytes[1]==0 && bytes[2] is 2 or 10) return ReadTga(bytes,maxDecodedBytes);
        if (bytes.Length<128) throw new InvalidDataException("Truncated texture.");
        bool blp = bytes.AsSpan(0, 4).SequenceEqual("BLP1"u8);
        if (!blp && (!bytes.AsSpan(0, 4).SequenceEqual("DDS "u8) || Int(4) != 124 || Int(76) != 32))
            throw new InvalidDataException("Expected BLP1, DDS, PNG or TGA.");
        int w = Int(blp ? 12 : 16), h = Int(blp ? 16 : 12);
        if (w is < 1 or > 4096 || h is < 1 or > 4096 || (blp && w * h > 4194304))
            throw new InvalidDataException("Texture exceeds preview limits (4096 per side, 4 MP).");
        if (blp && 4L * w * h > maxDecodedBytes) throw new InvalidDataException("Texture memory budget exceeded.");
        if (blp)
        {
            if (Int(4) == 0)
            {
                if (bytes.Length < 160) throw new InvalidDataException("Missing BLP JPEG header.");
                int shared = Int(156), start = Int(28), size = Int(92);
                if (shared < 0 || shared > bytes.Length - 160 || start < 160 + shared ||
                    size <= 0 || size > bytes.Length - start)
                    throw new InvalidDataException("Invalid BLP JPEG mip range.");
                // Join the shared header and mip in our private input buffer.
                Array.Copy(bytes, start, bytes, 160 + shared, size);
                using var jpeg = new MemoryStream(bytes, 160, shared + size, false);
                return DecodeJpeg(jpeg, w, h, Int(8) != 0);
            }
            int bits = Int(8);
            if (Int(4) != 1 || bits is not (0 or 1 or 4 or 8) || bytes.Length < 1180)
                throw new InvalidDataException("Only paletted BLP1 with 0/1/4/8 bit alpha is supported.");
            int offset = Int(28), length = Int(92), count = w * h;
            if (offset < 1180 || length < count + (count * bits + 7) / 8 || length > bytes.Length - offset)
                throw new InvalidDataException("Invalid BLP mip range.");
            var result = new PreviewTexture(w, h);
            for (int i = 0; i < count; i++)
            {
                int p = 156 + bytes[offset + i] * 4;
                int mask = (1 << bits) - 1;
                int alpha = bits == 0 ? 255 :
                    ((bytes[offset + count + i * bits / 8] >> (i * bits % 8)) & mask) * 255 / mask;
                result.Put(i, bytes[p + 2], bytes[p + 1], bytes[p], alpha);
            }
            return result;
        }

        bool dx10 = Int(84) == 0x30315844;
        if (dx10 && bytes.Length < 148) throw new InvalidDataException("Short DDS DX10 header.");
        int dxgi = dx10 ? Int(128) : -1;
        if (dxgi is 27 or 28 or 29 or 87 or 88 or 90 or 91 or 92 or 93 ||
            (!dx10 && Int(84) == 0 && (Int(80) & 0x40) != 0))
        {
            int pixelBytes = dx10 ? 4 : Int(88) / 8;
            bool bgra = dx10 ? dxgi >= 87 : Int(92) == 0xff0000;
            bool alpha = dx10 ? dxgi is not (88 or 92 or 93) : (Int(80) & 1) != 0;
            if (!dx10 && (Int(88) is not (24 or 32) || Int(96) != 0xff00 ||
                Int(92) != (bgra ? 0xff0000 : 0xff) || Int(100) != (bgra ? 0xff : 0xff0000) ||
                (alpha && (pixelBytes != 4 || Int(104) != unchecked((int)0xff000000)))))
                throw new InvalidDataException("Unsupported DDS RGB masks.");
            int start = dx10 ? 148 : 128;
            int pitch = (Int(8) & 8) != 0 ? Int(20) : w * pixelBytes;
            if (pitch < w * pixelBytes || (long)pitch * h > bytes.Length - start)
                throw new InvalidDataException("Truncated DDS RGB rows.");
            if (4L*w*h > Math.Min(maxDecodedBytes, 16777216))
                throw new InvalidDataException("DDS RGB exceeds preview budget.");
            var raw = new PreviewTexture(w, h);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = start + pitch*y + pixelBytes*x;
                raw.Put(y*w+x, bytes[i+(bgra ? 2 : 0)], bytes[i+1], bytes[i+(bgra ? 0 : 2)],
                    alpha ? bytes[i+3] : 255);
            }
            return raw;
        }
        int format = dx10 ? Int(128) switch
        {
            70 or 71 or 72 => 1,
            73 or 74 or 75 => 3,
            76 or 77 or 78 => 5,
            97 or 98 or 99 => 7,
            _ => throw new InvalidDataException($"Unsupported DDS DXGI {Int(128)}.")
        } : Int(84) switch
        {
            0x31545844 => 1, 0x33545844 => 3, 0x35545844 => 5,
            _ => throw new InvalidDataException($"Unsupported DDS FourCC {Int(84):X8}.")
        };
        int stride = format == 1 ? 8 : 16;
        int pos = dx10 ? 148 : 128;
        int mipCount = Math.Clamp(Int(28), 1, 13);
        int mipBytes;
        for (int level = 0; ; level++)
        {
            mipBytes = ((w + 3) / 4) * ((h + 3) / 4) * stride;
            if (mipBytes > bytes.Length - pos) throw new InvalidDataException("Truncated DDS mip.");
            // Prefer a smaller stored mip on models with many diffuse maps.
            // A file with just one level can still use the remaining hard budget.
            if (w*h <= 4194304 && 4L*w*h <= maxDecodedBytes &&
                (4L*w*h <= preferredBytes || level+1 >= mipCount)) break;
            if (level+1 >= mipCount) throw new InvalidDataException("No DDS mip fits the preview budget.");
            pos += mipBytes;
            w = Math.Max(1, w / 2);
            h = Math.Max(1, h / 2);
        }
        var image = new PreviewTexture(w, h);
        if (format == 7)
        {
            try
            {
                var decoder = new BCnEncoder.Decoder.BcDecoder();
                decoder.Options.IsParallel = false;
                using var input = new MemoryStream(bytes, pos, mipBytes, false);
                var rgba = decoder.DecodeRaw(input, w, h, BCnEncoder.Shared.CompressionFormat.Bc7);
                for (int i = 0; i < w*h; i++) image.Put(i, rgba[i].r, rgba[i].g, rgba[i].b, rgba[i].a);
                return image;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                throw new InvalidDataException("Invalid BC7 mip.", ex);
            }
        }
        for (int y = 0; y < h; y += 4)
            for (int x = 0; x < w; x += 4, pos += stride)
                image.Block(bytes.AsSpan(pos, stride), x, y, format);
        return image;
    }

    private static PreviewTexture DecodeJpeg(Stream jpeg, int w, int h, bool alpha)
    {
        try
        {
            var decoder = new jpeg_decompress_struct();
            decoder.jpeg_stdio_src(jpeg);
            decoder.jpeg_read_header(true);
            if (decoder.Image_width != w || decoder.Image_height != h || decoder.Num_components != 4 ||
                decoder.jpeg_has_multiple_scans())
                throw new InvalidDataException("Expected single-scan BGRA JPEG matching the BLP dimensions.");
            // BLP stores raw BGRA components. Identical spaces suppress color conversion.
            decoder.Jpeg_color_space = decoder.Out_color_space = J_COLOR_SPACE.JCS_CMYK;
            if (!decoder.jpeg_start_decompress() || decoder.Output_components != 4)
                throw new InvalidDataException("Invalid BLP JPEG components.");
            var result = new PreviewTexture(w, h);
            byte[] row = new byte[w * 4];
            byte[][] rows = [row];
            for (int y = 0; y < h; y++)
            {
                if (decoder.jpeg_read_scanlines(rows, 1) != 1)
                    throw new InvalidDataException("Incomplete BLP JPEG row.");
                for (int x = 0; x < w; x++)
                    result.Put(y * w + x, row[4*x+2], row[4*x+1], row[4*x], alpha ? row[4*x+3] : 255);
            }
            decoder.jpeg_finish_decompress();
            return result;
        }
        catch (Exception ex) when (ex is not (InvalidDataException or OutOfMemoryException))
        {
            throw new InvalidDataException("Invalid BLP JPEG.", ex);
        }
    }

    private void Put(int index, int r, int g, int b, int a)
    {
        int p = index * 4;
        _pixels[p] = (byte)r;
        _pixels[p + 1] = (byte)g;
        _pixels[p + 2] = (byte)b;
        _pixels[p + 3] = (byte)a;
    }

    private void Block(ReadOnlySpan<byte> data, int x, int y, int format)
    {
        var color = data[^8..];
        int a = BinaryPrimitives.ReadUInt16LittleEndian(color);
        int b = BinaryPrimitives.ReadUInt16LittleEndian(color[2..]);
        uint codes = BinaryPrimitives.ReadUInt32LittleEndian(color[4..]);
        ulong alpha = BinaryPrimitives.ReadUInt64LittleEndian(data);
        bool punch = format == 1 && a <= b;
        for (int i = 0; i < 16; i++)
        {
            int u = x + i % 4, v = y + i / 4;
            if (u >= Width || v >= Height) continue;
            int code = (int)(codes >> (2 * i)) & 3;
            int Mix(int shift, int mask)
            {
                int first = ((a >> shift) & mask) * 255 / mask;
                int last = ((b >> shift) & mask) * 255 / mask;
                return code switch
                {
                    0 => first, 1 => last, _ when punch => (first + last) / 2,
                    2 => (2 * first + last) / 3, _ => (first + 2 * last) / 3
                };
            }
            int opacity = punch && code == 3 ? 0 : 255;
            if (format == 3) opacity = (int)(alpha >> (4 * i) & 15) * 17;
            if (format == 5)
            {
                int k = (int)(alpha >> (16 + 3 * i)) & 7;
                int steps = data[0] > data[1] ? 7 : 5;
                opacity = k < 2 ? data[k] : k > steps ? (k - 6) * 255 :
                    ((steps + 1 - k) * data[0] + (k - 1) * data[1]) / steps;
            }
            Put(v * Width + u, Mix(11, 31), Mix(5, 63), Mix(0, 31), opacity);
        }
    }
}
